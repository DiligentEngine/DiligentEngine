using System;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Scenes;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// Ticks every crowd in the animation phase, before extraction: advance each clip's clock,
/// sample each clip at its phases into its block of the pose pool, and hand the pool to the
/// target sets.
public class InstancedSkinningComponentManager
    : ResourceBindingComponentManager<InstancedSkinningComponent>
{
    /// Simulation gated, for the reason the clip manager gives.
    public override bool IsSimulationOnly => true;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null))
        {
            return;
        }

        InstancedMeshComponentManager? sets =
            Scene.GetSystem<InstancedMeshComponentManager>();
        if (sets == null)
        {
            return;
        }

        using (ProfileScope("Animation.InstancedSkinning"))
        {
            ForEachEdit((ref InstancedSkinningComponent component, EntityHandle owner) =>
                Tick(sets, ref component, owner, deltaTime));
        }
    }

    protected override void OnComponentCreated(ref InstancedSkinningComponent component,
        EntityHandle entity)
    {
        component.Clips = [];
        component.Targets = [];
        component.PosePool = [];
        component.PrevPosePool = [];
        component.Scratch = [];
        component.Times = [];
    }

    /// The Beef deleted each list here, since nothing else would; a C# list or array goes when
    /// nothing names it, so the hook drops the references.
    protected override void OnComponentDestroyed(ref InstancedSkinningComponent component,
        EntityHandle entity)
    {
        component.Clips = null;
        component.Targets = null;
        component.PosePool = null;
        component.PrevPosePool = null;
        component.Scratch = null;
        component.Times = null;
    }

    /// An array of exactly `count` entries, the one given when it already is: the pools change
    /// size only when the crowd's clips, phases or skeleton do.
    private static T[] Exactly<T>(T[]? array, int count) =>
        ((array != null) && (array.Length == count)) ? array : new T[count];

    private void Tick(InstancedMeshComponentManager sets,
        ref InstancedSkinningComponent component, EntityHandle owner, float deltaTime)
    {
        // Frozen.
        if (!Scene!.IsEffectivelyActive(owner))
        {
            return;
        }

        Skeleton? skeleton = component.Skeleton.Get;
        uint clipCount = (uint)(component.Clips?.Count ?? 0);
        if ((skeleton == null) || (clipCount == 0) || (component.PoseCount == 0))
        {
            return;
        }

        uint boneCount = (uint)skeleton.BoneCount;
        if (boneCount == 0)
        {
            return;
        }

        component.BoneCount = boneCount;
        uint poses = clipCount * component.PoseCount;
        int poolSize = (int)poses * (int)boneCount;

        // Ping pong: last frame's pool becomes this frame's PREVIOUS, which is what the per
        // bone motion vectors read. Nothing is resampled for it.
        (component.PosePool, component.PrevPosePool) =
            (component.PrevPosePool, component.PosePool);

        component.PosePool = Exactly(component.PosePool, poolSize);
        component.Scratch = Exactly(component.Scratch, (int)boneCount);
        while (component.Times!.Count < (int)clipCount)
        {
            component.Times.Add(0.0f);
        }

        if (component.Times.Count > (int)clipCount)
        {
            component.Times.RemoveRange((int)clipCount, component.Times.Count - (int)clipCount);
        }

        // Each clip on its own clock, sampled at evenly spaced phases into its block, so the
        // instances on a clip cycle through it together rather than each keeping a clock.
        Span<BoneTransform> scratch = component.Scratch;
        Span<Float4x4> pool = component.PosePool;
        for (uint k = 0; k < clipCount; k++)
        {
            AnimationClip? clip = component.Clips![(int)k].Get;
            float duration = ((clip != null) && (clip.Duration > 0.0f)) ? clip.Duration : 1.0f;
            float time = component.Times[(int)k] + (deltaTime * component.Speed);
            while (time >= duration)
            {
                time -= duration;
            }

            while (time < 0.0f)
            {
                time += duration;
            }

            component.Times[(int)k] = time;

            for (uint index = 0; index < component.PoseCount; index++)
            {
                // The block's slice, where the Beef added to the list's pointer.
                Span<Float4x4> palette = pool.Slice(
                    (int)(((k * component.PoseCount) + index) * boneCount), (int)boneCount);
                if (clip == null)
                {
                    // A clip not loaded (yet): its block holds the bind pose.
                    for (int bone = 0; bone < (int)boneCount; bone++)
                    {
                        palette[bone] = Float4x4.Identity();
                    }

                    continue;
                }

                float phase = time + ((index / (float)component.PoseCount) * duration);
                while (phase >= duration)
                {
                    phase -= duration;
                }

                AnimationSampler.SampleClip(clip, skeleton, phase, scratch);
                skeleton.ComputeSkinningMatrices(scratch, palette);
            }
        }

        // The first frame, or a change of the pool's size: there is no previous pool, so it
        // becomes the current one and the motion reads as zero rather than as a jump from
        // nothing.
        if ((component.PrevPosePool?.Length ?? -1) != poolSize)
        {
            component.PrevPosePool = new Float4x4[poolSize];
            component.PosePool.AsSpan().CopyTo(component.PrevPosePool);
        }

        if ((component.Targets == null) || (component.Targets.Count == 0))
        {
            Feed(sets, owner, ref component, poses);
            return;
        }

        // By id, to a live handle each frame, so a target created or respawned later is fed.
        foreach (EntityRef target in component.Targets)
        {
            Feed(sets, Scene.FindEntity(target.Id), ref component, poses);
        }
    }

    /// BORROWED for the frame: the component keeps the storage alive.
    private void Feed(InstancedMeshComponentManager sets, EntityHandle entity,
        ref InstancedSkinningComponent component, uint poses)
    {
        // A target id that names no entity (deleted, or not spawned yet) feeds nothing.
        if (!Scene!.IsValid(entity))
        {
            return;
        }

        ref InstancedMeshComponent set = ref sets.Edit(entity);
        if (Unsafe.IsNullRef(ref set))
        {
            return;
        }

        set.PosePool = component.PosePool;
        set.PrevPosePool = component.PrevPosePool;
        set.PoseCount = poses;

        // A block per clip: the instance's clip picks it.
        set.PosesPerClip = component.PoseCount;
        set.BoneCount = component.BoneCount;
    }
}
