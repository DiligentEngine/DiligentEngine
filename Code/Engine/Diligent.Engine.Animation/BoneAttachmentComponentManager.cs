using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// Moves every bone attachment to its bone, in PostUpdate after the animators whose palettes it
/// reads, through the animator's model entity (the first mesh entity, as IK uses it).
///
/// SIMULATION GATED: standing still, the animators hold the rest pose, which is where the bone's
/// node stands already; writing it there each frame would only fight the editor's own edits.
public class BoneAttachmentComponentManager
    : SerializableComponentManager<BoneAttachmentComponent>
{
    private readonly List<Pending> m_order = [];

    public override bool IsSimulationOnly => true;

    /// After the animation graph (-1) and single clip (0) managers, whose palettes it reads.
    public override int UpdateOrder => 1;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null))
        {
            return;
        }

        using (ProfileScope("Animation.BoneAttachment"))
        {
            // Shallowest first: an attachment under another composes its parent's world from the
            // transform this frame just set (a hand's, then a finger's). An insertion sort keeps
            // equal depths in pool order.
            m_order.Clear();

            // Each one's runtime lookup, rebuilt every frame: nothing else needs to hear it.
            ForEachUnmarked((ref BoneAttachmentComponent component, EntityHandle owner) =>
            {
                uint depth = 0;
                for (EntityHandle e = Scene!.GetParent(owner);
                    Scene.IsValid(e) && (depth < 1024);
                    e = Scene.GetParent(e))
                {
                    depth++;
                }

                m_order.Add(new Pending(owner, depth));
            });

            for (int i = 1; i < m_order.Count; i++)
            {
                Pending p = m_order[i];
                int j = i;
                for (; (j > 0) && (m_order[j - 1].Depth > p.Depth); j--)
                {
                    m_order[j] = m_order[j - 1];
                }

                m_order[j] = p;
            }

            foreach (Pending p in m_order)
            {
                Follow(p.Owner);
            }
        }
    }

    protected override void OnComponentCreated(ref BoneAttachmentComponent component,
        EntityHandle entity)
    {
        component.Bone = string.Empty;
        component.Runtime = new BoneAttachmentRuntime();
    }

    protected override void OnComponentDestroyed(ref BoneAttachmentComponent component,
        EntityHandle entity) =>
        component.Runtime = null;

    /// Where the named bone of the animator at, above or below `near` (as an attachment finds it)
    /// stands in the world now. False with no animator, before its first pose, or for a bone its
    /// skeleton does not have.
    public bool TryGetBoneWorld(EntityHandle near, string bone, out Float4x4 world)
    {
        world = Float4x4.Identity();
        if ((Scene == null)
            || (IkScene.FindAnimator(Scene, near, out IkAnimatorLink animator) != IkLookup.Found))
        {
            return false;
        }

        Span<Float4x4> palette = Palette(animator.Entity);
        if ((animator.Skeleton == null) || palette.IsEmpty)
        {
            return false;
        }

        int index = animator.Skeleton.FindBone(bone);
        if ((index < 0) || (index >= palette.Length))
        {
            return false;
        }

        Bone? found = animator.Skeleton.GetBone(index);
        Float4x4 bindModel = (found != null) ? Inverse(found.InverseBindPose) : Float4x4.Identity();
        world = bindModel * palette[index] * Scene.ComposeWorldMatrix(animator.ModelEntity);
        return true;
    }

    /// The palette of the animator on `animator` (a graph before a single clip, as they tick),
    /// empty until its player has posed.
    private Span<Float4x4> Palette(EntityHandle animator)
    {
        AnimationGraphComponentManager? graphs =
            Scene!.GetSystem<AnimationGraphComponentManager>();
        if (graphs != null)
        {
            ref readonly AnimationGraphComponent graph = ref graphs.Get(animator);
            if (!Unsafe.IsNullRef(in graph))
            {
                return (graph.Player != null) ? graph.Player.GetSkinningMatrices() : default;
            }
        }

        SkeletalAnimationComponentManager? clips =
            Scene.GetSystem<SkeletalAnimationComponentManager>();
        if (clips != null)
        {
            ref readonly SkeletalAnimationComponent clip = ref clips.Get(animator);
            if (!Unsafe.IsNullRef(in clip))
            {
                return (clip.Player != null) ? clip.Player.GetSkinningMatrices() : default;
            }
        }

        return default;
    }

    private void Off(BoneAttachmentRuntime runtime, EntityHandle owner,
        BoneAttachmentStatus status, string detail)
    {
        runtime.Status = status;
        if (runtime.Logged != status)
        {
            runtime.Logged = status;
            GlobalLogger.Log(LogLevel.Warning,
                $"Animation: bone attachment on '{Scene!.GetEntityName(owner)}' is off: {detail}");
        }
    }

    private void Follow(EntityHandle owner)
    {
        // The component again, by its entity: the Beef kept the pointer its ordering pass
        // collected, which a C# pool does not hand out beyond the walk.
        ref readonly BoneAttachmentComponent component = ref Get(owner);
        if (Unsafe.IsNullRef(in component))
        {
            return;
        }

        BoneAttachmentRuntime? runtime = component.Runtime;
        if (runtime == null)
        {
            return;
        }

        IkLookup found = IkScene.FindAnimator(Scene!, owner, out IkAnimatorLink animator);
        if (found != IkLookup.Found)
        {
            Off(runtime, owner, BoneAttachmentStatus.NoAnimator,
                (found == IkLookup.Ambiguous)
                    ? "several animators below it, none above"
                    : "no animator at, above or below it");
            return;
        }

        Span<Float4x4> palette = Palette(animator.Entity);
        if ((animator.Skeleton == null) || palette.IsEmpty)
        {
            // The player poses on its first tick.
            runtime.Status = BoneAttachmentStatus.Waiting;
            return;
        }

        if (!ReferenceEquals(runtime.ResolvedFor, animator.Skeleton))
        {
            runtime.ResolvedFor = animator.Skeleton;
            runtime.BoneIndex = animator.Skeleton.FindBone(component.Bone);
            Bone? bone = (runtime.BoneIndex >= 0)
                ? animator.Skeleton.GetBone(runtime.BoneIndex)
                : null;
            runtime.BindModel = (bone != null)
                ? Inverse(bone.InverseBindPose)
                : Float4x4.Identity();
        }

        if ((runtime.BoneIndex < 0) || (runtime.BoneIndex >= palette.Length))
        {
            Off(runtime, owner, BoneAttachmentStatus.UnknownBone,
                "its bone is not in the animator's skeleton");
            return;
        }

        runtime.Status = BoneAttachmentStatus.Following;
        runtime.Logged = BoneAttachmentStatus.Following;

        // The palette is the inverse bind times the bone's model pose (row vectors), so the bind
        // pose undoes it; the model entity's world (composed fresh: the cached world matrices
        // update after PostUpdate) takes it to the world, the parent's inverse to the local.
        Float4x4 boneModel = runtime.BindModel * palette[runtime.BoneIndex];
        Float4x4 world = boneModel * Scene!.ComposeWorldMatrix(animator.ModelEntity);
        EntityHandle parent = Scene.GetParent(owner);
        Float4x4 local = Scene.IsValid(parent)
            ? world * Inverse(Scene.ComposeWorldMatrix(parent))
            : world;
        Scene.SetLocalTransform(owner, Transform.FromMatrix(local));
    }

    /// One attachment to follow this frame, and how deep it sits.
    ///
    /// The ENTITY, where the Beef collected a `BoneAttachmentComponent*`: a C# pool hands out no
    /// pointer to keep, so the component is found again when its turn comes.
    private readonly struct Pending
    {
        public Pending(EntityHandle owner, uint depth)
        {
            Owner = owner;
            Depth = depth;
        }

        public EntityHandle Owner { get; }

        public uint Depth { get; }
    }
}
