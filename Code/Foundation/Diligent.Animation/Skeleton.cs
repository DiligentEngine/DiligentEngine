using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Animation;

/// The skeletal hierarchy: the bones, and the matrices a pose turns into.
///
/// Everything is evaluated PARENTS BEFORE CHILDREN, off an order built once, so a world pose reads
/// its parent's answer rather than recomputing the chain above it for every bone.
public sealed class Skeleton
{
    private readonly List<Bone> m_bones = [];
    private readonly List<int> m_rootBones = [];
    private readonly List<int> m_hierarchicalOrder = [];

    /// A bone's index by name.
    ///
    /// The Beef made the map OWN copies of its keys, because "a bone renamed after the map was
    /// built would leave a key hashed under the name it no longer has, and every lookup of it
    /// would miss". A C# string is IMMUTABLE, so renaming a bone gives its Name a different string
    /// and leaves this key holding the old one: the map goes stale rather than broken, which is
    /// exactly what the copies bought, for nothing. The key copying and its teardown are gone.
    private readonly Dictionary<string, int> m_nameMap = new Dictionary<string, int>(
        StringComparer.Ordinal);

    /// Reused across skinning calls, which is the hot path: a scene's worth of skeletons
    /// evaluating every frame must not allocate to do it.
    private readonly List<Float4x4> m_worldScratch = [];

    public Skeleton()
    {
    }

    /// A skeleton of default bones with sequential indices, which the loader then fills.
    public Skeleton(int boneCount) => Resize(boneCount);

    public int BoneCount => m_bones.Count;

    public IReadOnlyList<Bone> Bones => m_bones;

    public ReadOnlySpan<int> RootBones => CollectionsMarshal.AsSpan(m_rootBones);

    /// The Beef handed out its own String, which a caller could fill in place. A C# string cannot
    /// be written through, so the loader assigns it.
    public string Name { get; set; } = string.Empty;

    /// Bones in an order that puts every parent before its children (empty until
    /// BuildChildIndices); a partial rebuild walks it.
    public ReadOnlySpan<int> HierarchicalOrder => CollectionsMarshal.AsSpan(m_hierarchicalOrder);

    /// Repopulates THIS instance rather than answering a new one, so a hot reload keeps every
    /// reference to the skeleton valid.
    public void ClearForReload(int boneCount)
    {
        m_bones.Clear();
        m_rootBones.Clear();
        m_hierarchicalOrder.Clear();
        m_nameMap.Clear();
        Name = string.Empty;
        Resize(boneCount);
    }

    /// A bone's index by name, or minus one. Needs BuildNameMap first.
    public int FindBone(string name) =>
        m_nameMap.TryGetValue(name, out int index) ? index : -1;

    public Bone? GetBone(int index) => InBounds(index) ? m_bones[index] : null;

    /// Builds the name lookup. After every bone and its name is set.
    ///
    /// Renaming a bone afterwards leaves the map merely stale rather than broken: the old name
    /// still resolves until the map is rebuilt, which is what a rename is expected to do.
    public void BuildNameMap()
    {
        m_nameMap.Clear();
        foreach (Bone bone in m_bones)
        {
            if (bone.Name.Length != 0)
            {
                m_nameMap[bone.Name] = bone.Index;
            }
        }
    }

    /// Caches which bones are roots. After the parents are set.
    public void FindRootBones()
    {
        m_rootBones.Clear();
        foreach (Bone bone in m_bones)
        {
            if (bone.ParentIndex < 0)
            {
                m_rootBones.Add(bone.Index);
            }
        }
    }

    /// Builds each bone's child list and the evaluation order. After the parents are set, and
    /// after the roots are found, or the order has nowhere to start.
    public void BuildChildIndices()
    {
        foreach (Bone bone in m_bones)
        {
            bone.Children.Clear();
        }

        foreach (Bone bone in m_bones)
        {
            if ((bone.ParentIndex >= 0) && InBounds(bone.ParentIndex))
            {
                m_bones[bone.ParentIndex].Children.Add(bone.Index);
            }
        }

        BuildHierarchicalOrder();
    }

    /// The inverse of each bone's world BIND pose. After the local bind poses and the parents are
    /// set.
    public void ComputeInverseBindPoses()
    {
        int count = m_bones.Count;
        EnsureScratch(count);

        // An empty pose means the bind pose, which is exactly what is being inverted.
        Span<Float4x4> scratch = CollectionsMarshal.AsSpan(m_worldScratch);
        ComputeWorldPoses(default, scratch);
        for (int i = 0; i < count; i++)
        {
            m_bones[i].InverseBindPose = Core.Math.Inverse(scratch[i]);
        }
    }

    /// World space matrices from local transforms, parents first. An EMPTY set of local poses is
    /// the bind pose.
    public void ComputeWorldPoses(ReadOnlySpan<BoneTransform> localPoses,
        Span<Float4x4> outWorldPoses)
    {
        if (m_hierarchicalOrder.Count != 0)
        {
            foreach (int boneIndex in m_hierarchicalOrder)
            {
                ComputeBoneWorldPose(boneIndex, localPoses, outWorldPoses);
            }

            return;
        }

        // No order built yet, so index order it is: correct only when the parents happen to come
        // first, which is how most exporters write them anyway.
        for (int i = 0; i < BoneCount; i++)
        {
            ComputeBoneWorldPose(i, localPoses, outWorldPoses);
        }
    }

    /// The skinning matrices: the inverse bind pose then the world pose.
    ///
    /// In that order because the convention is row vector, so a vertex reads left to right: vertex
    /// times inverse bind takes it into bone space, and times world puts it back.
    public void ComputeSkinningMatrices(ReadOnlySpan<BoneTransform> localPoses,
        Span<Float4x4> outSkinningMatrices)
    {
        int count = m_bones.Count;
        EnsureScratch(count);

        Span<Float4x4> scratch = CollectionsMarshal.AsSpan(m_worldScratch);
        ComputeWorldPoses(localPoses, scratch);

        for (int i = 0; i < count; i++)
        {
            if (i < outSkinningMatrices.Length)
            {
                outSkinningMatrices[i] = m_bones[i].InverseBindPose * scratch[i];
            }
        }
    }

    /// One bone's model space matrix from its local transform and its parent's matrix, already in
    /// outWorldPoses (a root takes its root correction instead). The step ComputeWorldPoses
    /// repeats; public so a partial rebuild uses the same formula.
    public void ComputeBoneWorldPose(int boneIndex, ReadOnlySpan<BoneTransform> localPoses,
        Span<Float4x4> outWorldPoses)
    {
        if (!InBounds(boneIndex) || (boneIndex >= outWorldPoses.Length))
        {
            return;
        }

        Bone bone = m_bones[boneIndex];

        // A pose shorter than the skeleton leaves the rest at their bind pose rather than at
        // nothing, so a partial pose is still a skeleton.
        BoneTransform local = (boneIndex < localPoses.Length)
            ? localPoses[boneIndex]
            : bone.LocalBindPose;
        Float4x4 localMatrix = local.ToMatrix();

        outWorldPoses[boneIndex] =
            ((bone.ParentIndex >= 0) && InBounds(bone.ParentIndex)
                && (bone.ParentIndex < outWorldPoses.Length))
                ? localMatrix * outWorldPoses[bone.ParentIndex]
                : localMatrix * bone.RootCorrection;
    }

    private void Resize(int boneCount)
    {
        int count = int.Max(boneCount, 0);
        for (int i = 0; i < count; i++)
        {
            m_bones.Add(new Bone { Index = i });
        }
    }

    private bool InBounds(int index) => (index >= 0) && (index < m_bones.Count);

    /// Grows the reused scratch to the bone count without reallocating when it already fits.
    private void EnsureScratch(int count)
    {
        while (m_worldScratch.Count < count)
        {
            m_worldScratch.Add(default);
        }

        if (m_worldScratch.Count > count)
        {
            m_worldScratch.RemoveRange(count, m_worldScratch.Count - count);
        }
    }

    /// Breadth first from the roots, so a parent always precedes its children.
    ///
    /// A bone no root reaches is APPENDED rather than dropped: a broken hierarchy still poses every
    /// bone it has, in whatever order is left.
    private void BuildHierarchicalOrder()
    {
        m_hierarchicalOrder.Clear();

        List<int> queue = [.. m_rootBones];

        int head = 0;
        while (head < queue.Count)
        {
            int boneIndex = queue[head++];
            m_hierarchicalOrder.Add(boneIndex);
            if (InBounds(boneIndex))
            {
                queue.AddRange(m_bones[boneIndex].Children);
            }
        }

        if (m_hierarchicalOrder.Count >= m_bones.Count)
        {
            return;
        }

        bool[] ordered = new bool[m_bones.Count];
        foreach (int index in m_hierarchicalOrder)
        {
            if (InBounds(index))
            {
                ordered[index] = true;
            }
        }

        for (int i = 0; i < m_bones.Count; i++)
        {
            if (!ordered[i])
            {
                m_hierarchicalOrder.Add(i);
            }
        }
    }
}
