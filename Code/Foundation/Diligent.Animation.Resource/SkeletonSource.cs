using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Animation.Resource;

/// Which property a cooked track drives. The VALUE is the wire, so a new kind is appended.
public enum TrackKind : byte
{
    Position = 0,
    Rotation = 1,
    Scale = 2,
}

/// The cooked WIRE for a skeleton: PER BONE PARALLEL ARRAYS, so the serializer never nests.
[Serialized]
public sealed partial class SkeletonSource
{
    public string Name = string.Empty;

    public List<string> BoneName = [];
    public List<int> ParentIndex = [];
    public List<Float3> Translation = [];
    public List<Quaternion> Rotation = [];
    public List<Float3> Scale = [];
    public List<Float4x4> InverseBindPose = [];

    /// Captures a runtime skeleton, which is the cooking half.
    public static void FromSkeleton(Skeleton skeleton, SkeletonSource outSource)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = skeleton.Name;
        outSource.BoneName.Clear();
        outSource.ParentIndex.Clear();
        outSource.Translation.Clear();
        outSource.Rotation.Clear();
        outSource.Scale.Clear();
        outSource.InverseBindPose.Clear();

        foreach (Bone bone in skeleton.Bones)
        {
            outSource.BoneName.Add(bone.Name);
            outSource.ParentIndex.Add(bone.ParentIndex);
            outSource.Translation.Add(bone.LocalBindPose.Position);
            outSource.Rotation.Add(bone.LocalBindPose.Rotation);
            outSource.Scale.Add(bone.LocalBindPose.Scale);
            outSource.InverseBindPose.Add(bone.InverseBindPose);
        }
    }

    /// Rebuilds a skeleton IN PLACE, so a hot reload keeps every reference to it valid.
    ///
    /// The parent array is what says how many bones there are: it is the one field every bone must
    /// have, and a name or a transform missing from a short array falls back rather than
    /// truncating the skeleton.
    public void FillSkeleton(Skeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        int count = ParentIndex.Count;
        skeleton.ClearForReload(count);
        skeleton.Name = Name;

        for (int i = 0; i < count; i++)
        {
            Bone? bone = skeleton.GetBone(i);
            if (bone == null)
            {
                continue;
            }

            bone.Index = i;
            bone.ParentIndex = ParentIndex[i];
            if (i < BoneName.Count)
            {
                bone.Name = BoneName[i];
            }

            bone.LocalBindPose = new BoneTransform(
                (i < Translation.Count) ? Translation[i] : new Float3(0, 0, 0),
                (i < Rotation.Count) ? Rotation[i] : Quaternion.Identity,
                (i < Scale.Count) ? Scale[i] : new Float3(1, 1, 1));

            if (i < InverseBindPose.Count)
            {
                bone.InverseBindPose = InverseBindPose[i];
            }
        }

        // The lookups and the hierarchy are DERIVED rather than stored: they are a function of the
        // parents, and a stored copy would be a second thing to keep in agreement.
        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
    }
}
