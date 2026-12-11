using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Animation;

/// Instanced skinning for CROWDS: the companion to an instanced mesh that makes its instances
/// animate from a few shared poses.
///
/// Each frame the manager samples each of its clips at PoseCount evenly spaced phases, each
/// clip on its own clock, into one POSE POOL: a block of PoseCount palettes per clip, in list
/// order. It hands the pool to the target sets, where an instance's clip picks the block and
/// the set's pose policy the phase inside it (PoseSelection.SelectPose). So a crowd of
/// thousands costs clips by PoseCount palette computes.
///
/// Authored like SkeletalAnimationComponent: the skeleton and clips are resource references
/// (or direct objects from runtime code), the targets entity references, by stable id so a
/// prefab spawn remaps them. Empty targets feed the owner. The pools are the manager's.
[SerializableComponent("instanced_skinning", 1, 1)]
[Reflect]
[DisplayName("Instanced Skinning")]
[Category("Animation")]
[Description("Animates an instanced mesh crowd from a small shared pool of poses, each instance on one of its clips.")]
public struct InstancedSkinningComponent : ISerializable, IComponentResources
{
    /// Shared across the crowd.
    public Ref<Skeleton> Skeleton = new Ref<Skeleton>(Guid.Empty);

    /// The clips the instances play; an instance's clip is its index here.
    [Description("The clips the instances play; an instance's clip is its index here")]
    public List<Ref<AnimationClip>>? Clips = null;

    /// Phases sampled per clip. More is a smoother spread and more compute.
    [Description("Phases sampled per clip: more is a smoother spread, and costs more")]
    public uint PoseCount = 32;

    public float Speed = 1.0f;

    /// The instanced meshes to feed, which is one set per skinned mesh of a multi part
    /// character. Empty means the owner.
    [Description("The instanced meshes it animates (none: its own)")]
    public List<EntityRef>? Targets = null;

    // ---- the manager's own per frame state, not authored ----

    /// Clips by pose count by bone count skinning matrices, recomputed each frame.
    ///
    /// ARRAYS, where the Beef held lists and handed the render set their `Ptr` (decision 33):
    /// the set borrows them as `ReadOnlyMemory`, and the manager ping pongs the two references
    /// so last frame's pool becomes this frame's previous with nothing copied.
    public Float4x4[]? PosePool = null;

    /// LAST frame's palettes, for the per bone motion vectors. Ping ponged rather than
    /// recomputed.
    public Float4x4[]? PrevPosePool = null;

    /// Bone count scratch, for the sampling.
    public BoneTransform[]? Scratch = null;

    /// Each clip's clock, wrapped to its duration.
    [Hidden]
    public List<float>? Times = null;

    [Hidden]
    public uint BoneCount = 0;

    public InstancedSkinningComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        Skeleton.Bind(manager);
        if (Clips == null)
        {
            return;
        }

        for (int i = 0; i < Clips.Count; i++)
        {
            Ref<AnimationClip> reference = Clips[i];
            reference.Bind(manager);
            Clips[i] = reference;
        }
    }

    /// The references and the tunables persist. The pools and the clocks are runtime only.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Clips ??= [];
        Targets ??= [];
        SerializeValue(ar, "skeleton", ref Skeleton.Id);

        ar.Key("clips");
        uint count = (uint)Clips.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read)
        {
            Clips.Clear();
            Clips.EnsureCapacity((int)count);
            for (uint i = 0; i < count; i++)
            {
                Ref<AnimationClip> reference = new Ref<AnimationClip>(Guid.Empty);
                SerializeValue(ar, ref reference.Id);
                Clips.Add(reference);
            }
        }
        else
        {
            for (int i = 0; i < Clips.Count; i++)
            {
                Guid id = Clips[i].Id;
                SerializeValue(ar, ref id);
            }
        }

        ar.EndArray();

        SerializeValue(ar, "poseCount", ref PoseCount);
        SerializeValue(ar, "speed", ref Speed);
        AnimationFeed.SerializeTargets(ar, Targets, "targets");
    }
}
