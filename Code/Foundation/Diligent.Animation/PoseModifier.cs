using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Animation;

/// The model space (skeleton space) matrices of a pose: built in full once per evaluation, then
/// rebuilt from a changed bone downward as the modifiers change it, so N chains do not cost N full
/// rebuilds.
public sealed class ModelPoseCache
{
    private readonly List<Float4x4> m_model = [];

    /// Which bones a partial rebuild has reached, kept to spare an allocation per rebuild.
    private bool[] m_touched = [];

    public Span<Float4x4> Model => CollectionsMarshal.AsSpan(m_model);

    /// Full builds so far: each evaluation with modifiers builds once.
    public uint FullBuilds { get; private set; }

    /// Every bone's model space matrix from the local pose.
    public void Build(Skeleton skeleton, ReadOnlySpan<BoneTransform> localPoses)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        Resize(skeleton.BoneCount);
        skeleton.ComputeWorldPoses(localPoses, CollectionsMarshal.AsSpan(m_model));
        FullBuilds++;
    }

    /// bone and everything below it, after its local transform changed. Bones above it and beside
    /// it keep their matrices.
    public void RebuildFrom(Skeleton skeleton, ReadOnlySpan<BoneTransform> localPoses, int bone)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        int count = skeleton.BoneCount;
        if ((bone < 0) || (bone >= count) || (m_model.Count != count))
        {
            return;
        }

        if (m_touched.Length < count)
        {
            m_touched = new bool[count];
        }
        else
        {
            Array.Clear(m_touched, 0, count);
        }

        m_touched[bone] = true;
        Span<Float4x4> model = CollectionsMarshal.AsSpan(m_model);
        foreach (int index in skeleton.HierarchicalOrder)
        {
            int parent = skeleton.GetBone(index)!.ParentIndex;
            bool below = (parent >= 0) && (parent < count) && m_touched[parent];
            if ((index == bone) || below)
            {
                m_touched[index] = true;
                skeleton.ComputeBoneWorldPose(index, localPoses, model);
            }
        }
    }

    public Float4x4 At(int bone) => m_model[bone];

    private void Resize(int count)
    {
        while (m_model.Count < count)
        {
            m_model.Add(default);
        }

        if (m_model.Count > count)
        {
            m_model.RemoveRange(count, m_model.Count - count);
        }
    }
}

/// A change to a pose between its sampling and its palette (inverse kinematics is the first).
/// localPoses is the pose to change, parent relative; model holds its model space matrices,
/// current on entry, and the modifier keeps it current (RebuildFrom the highest bone it changed)
/// for the next one.
public interface IPoseModifier
{
    void Apply(Skeleton skeleton, Span<BoneTransform> localPoses, ModelPoseCache model);
}

/// A player's modifiers, BORROWED (whoever adds one removes it before it goes), run lowest order
/// first; equal orders keep the order they were added in.
public sealed class PoseModifierStack
{
    private readonly List<Entry> m_entries = [];

    public bool IsEmpty => m_entries.Count == 0;

    public int Count => m_entries.Count;

    public ModelPoseCache Model { get; } = new ModelPoseCache();

    public void Add(IPoseModifier modifier, int order = 0)
    {
        if ((modifier == null) || Contains(modifier))
        {
            return;
        }

        int at = m_entries.Count;
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (m_entries[i].Order > order)
            {
                at = i;
                break;
            }
        }

        m_entries.Insert(at, new Entry(modifier, order));
    }

    public void Remove(IPoseModifier modifier)
    {
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (ReferenceEquals(m_entries[i].Modifier, modifier))
            {
                m_entries.RemoveAt(i);
                return;
            }
        }
    }

    public bool Contains(IPoseModifier modifier)
    {
        foreach (Entry entry in m_entries)
        {
            if (ReferenceEquals(entry.Modifier, modifier))
            {
                return true;
            }
        }

        return false;
    }

    /// Every modifier over localPoses, in order, the model space pose built once first.
    public void Apply(Skeleton skeleton, Span<BoneTransform> localPoses)
    {
        if (m_entries.Count == 0)
        {
            return;
        }

        Model.Build(skeleton, localPoses);
        foreach (Entry entry in m_entries)
        {
            entry.Modifier.Apply(skeleton, localPoses, Model);
        }
    }

    private readonly struct Entry
    {
        public Entry(IPoseModifier modifier, int order)
        {
            Modifier = modifier;
            Order = order;
        }

        public IPoseModifier Modifier { get; }

        public int Order { get; }
    }
}
