using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Engine.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// Ticks every skeletal animation in the animation phase, before extraction: advance each
/// player and evaluate its pose, recording which meshes it poses; drawing asks for a mesh's
/// palette (ISkinningPaletteSource) and reads it from the player as it is then.
///
/// Time is SIMULATION GATED. Animation is gameplay side state and must not advance in a scene
/// that is not simulating: watching things animate in an editor's edit mode is wrong. A consumer
/// that wants live animation in a context that looks paused enables simulation on its OWN preview
/// scene; scenes simulate by default, so a player and a headless test are unaffected. The pose
/// is not: in a scene standing still the manager still feeds its meshes the player's standing
/// pose (the rig's rest pose before any clip), since a skinned mesh fed nothing draws its raw
/// vertices, which an FBX file keeps lying in its authoring tool's axes.
public class SkeletalAnimationComponentManager
    : ResourceBindingComponentManager<SkeletalAnimationComponent>, ISkinningPaletteSource
{
    /// Which of its animators posed each mesh at the last update.
    private readonly PosedMeshes m_posed = new PosedMeshes();

    /// The one-shots that ended since the last DrainEnded.
    private readonly List<OneShotEnded> m_ended = [];

    /// The clip events passed since the last DrainEvents.
    private readonly List<ClipEventFired> m_events = [];

    public override ISkinningPaletteSource AsSkinningPaletteSource => this;

    /// Changes when a mesh its animators pose starts or stops being posed.
    public ulong PosedVersion => m_posed.Version;

    // ---- the control surface ----
    //
    // The player is the manager's and is built on the first tick that has a skeleton, so a
    // call before then, from a start hook say, is a no-op; from an update it is live.

    /// Plays the bound clip from the start. AutoPlay covers the first start; this is the
    /// manual re-trigger.
    public void Play(EntityHandle entity)
    {
        ref readonly SkeletalAnimationComponent component = ref Get(entity);
        if (Unsafe.IsNullRef(in component) || (component.Player == null))
        {
            return;
        }

        AnimationClip? clip = component.Clip.Get;
        if (clip != null)
        {
            component.Player.Play(clip);
        }
    }

    public void Stop(EntityHandle entity) => Player(entity)?.Stop();

    public void Pause(EntityHandle entity) => Player(entity)?.Pause();

    public void Resume(EntityHandle entity) => Player(entity)?.Resume();

    public bool IsPlaying(EntityHandle entity)
    {
        AnimationPlayer? player = Player(entity);
        return (player != null) && (player.State == PlaybackState.Playing);
    }

    /// The clip clock, in seconds. Nought without a player.
    public float Time(EntityHandle entity) => Player(entity)?.CurrentTime ?? 0.0f;

    public void SetTime(EntityHandle entity, float seconds) =>
        Player(entity)?.SetCurrentTime(seconds);

    /// Swaps the clip to the resource with this id, bound through the manager the scene was
    /// resolved with. The next tick picks it up, and AutoPlay plays it, easing from the pose
    /// shown now into the new clip over `blendSeconds` (0: at once).
    public void SetClip(EntityHandle entity, Guid id, float blendSeconds = 0.0f)
    {
        ref SkeletalAnimationComponent component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return;
        }

        component.ClipFade = Max(0.0f, blendSeconds);
        component.Clip.SetId(id);
        component.Clip.Rebind(Resources);
    }

    // ---- one-shots: a clip once over the entity's clip, blended in and out ----

    /// Asks for `clip` to play over the entity's clip once its clip has loaded. One already
    /// playing gives way.
    public void PlayOneShot(EntityHandle entity, Guid clip, OneShotSettings settings)
    {
        ref SkeletalAnimationComponent component = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref component))
        {
            OneShots.Request(ref component.OneShot, Resources, clip, settings);
        }
    }

    /// Blends the entity's one-shot out over `blendOut` seconds; it then reports its end.
    public void StopOneShot(EntityHandle entity, float blendOut)
    {
        ref SkeletalAnimationComponent component = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref component))
        {
            OneShots.Stop(ref component.OneShot, component.Player?.Overlay, blendOut);
        }
    }

    /// From the request until the one-shot has blended out.
    public bool IsPlayingOneShot(EntityHandle entity)
    {
        ref readonly SkeletalAnimationComponent component = ref Get(entity);
        return !Unsafe.IsNullRef(in component)
            && OneShots.IsPlaying(component.OneShot, component.Player?.Overlay);
    }

    /// The clip events passed since the last call, added to `outEvents`.
    public void DrainEvents(List<ClipEventFired> outEvents)
    {
        ArgumentNullException.ThrowIfNull(outEvents);

        outEvents.AddRange(m_events);
        m_events.Clear();
    }

    /// The one-shots that ended since the last call, added to `outEnded` (the animation
    /// subsystem tells its listeners).
    public void DrainEnded(List<OneShotEnded> outEnded)
    {
        ArgumentNullException.ThrowIfNull(outEnded);

        outEnded.AddRange(m_ended);
        m_ended.Clear();
    }

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null))
        {
            return;
        }

        MeshComponentManager? meshes = Scene.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        using (ProfileScope("Animation.Skeletal"))
        {
            // Recorded again below: an animator gone, or a mesh it stopped naming, drops out.
            m_posed.Begin();
            ForEachEdit((ref SkeletalAnimationComponent component, EntityHandle owner) =>
                Tick(meshes, ref component, owner, deltaTime));
            m_posed.End();
        }
    }

    /// The palette of the animator that posed `mesh` at its last update, read from its player
    /// as it is now; false once the animator is gone (its player with it): the mesh draws
    /// static.
    public bool SkinningPaletteOf(EntityHandle mesh, out SkinningPalette outPalette)
    {
        outPalette = default;
        EntityHandle animator = m_posed.AnimatorOf(mesh);
        if (!animator.IsAssigned)
        {
            return false;
        }

        ref readonly SkeletalAnimationComponent component = ref Get(animator);
        if (Unsafe.IsNullRef(in component) || (component.Player == null))
        {
            return false;
        }

        // The player's own arrays, borrowed: the Beef took their pointers.
        outPalette.Current = component.Player.EvaluatedSkinningMemory;
        outPalette.Previous = component.Player.PrevSkinningMemory;
        return true;
    }

    protected override void OnComponentCreated(ref SkeletalAnimationComponent component,
        EntityHandle entity) =>
        component.MeshEntities = [];

    /// The base sweeps the components through here on teardown; mid teardown the scene's other
    /// systems may be gone, so a driven character is released only while the scene is still
    /// there (Scene is cleared by then).
    protected override void OnComponentDestroyed(ref SkeletalAnimationComponent component,
        EntityHandle entity)
    {
        // A character this animator was walking stops with it.
        if (Scene != null)
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
        }

        component.Player = null;
        component.MeshEntities = null;
        component.PlayerSkeleton = null;
        component.PlayerClip = null;
        ResourceHold.Drop(ref component.PlayerSkeletonHold);
        ResourceHold.Drop(ref component.PlayerClipHold);
        ResourceHold.Drop(ref component.PreviousClipHold);
        ResourceHold.Drop(ref component.OneShot.PlayingHold);
    }

    private AnimationPlayer? Player(EntityHandle entity)
    {
        ref readonly SkeletalAnimationComponent component = ref Get(entity);
        return !Unsafe.IsNullRef(in component) ? component.Player : null;
    }

    private void Tick(MeshComponentManager meshes, ref SkeletalAnimationComponent component,
        EntityHandle owner, float deltaTime)
    {
        // Recorded first, so a frozen animator's meshes keep its last pose.
        m_posed.RecordAll(Scene!, meshes, owner, component.MeshEntities,
            (component.Player != null) && !component.Player.EvaluatedSkinningMatrices.IsEmpty);

        // Frozen: time does not advance.
        if (!Scene!.IsEffectivelyActive(owner))
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
            return;
        }

        Skeleton? skeleton = component.Skeleton.Get;
        if (skeleton == null)
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
            return;
        }

        // (Re)build the player when the skeleton OBJECT changed: the first tick, an editor
        // pick, or a hot reload swapping the product behind the reference.
        if ((component.Player == null) || !ReferenceEquals(component.PlayerSkeleton, skeleton))
        {
            component.Player = new AnimationPlayer(skeleton);

            // Its clip events, for the animation subsystem to tell its listeners.
            component.Player.SetEventHandler(
                (name, time) => m_events.Add(new ClipEventFired(owner, name)));
            component.PlayerSkeleton = skeleton;
            ResourceHold.Replace(ref component.PlayerSkeletonHold, component.Skeleton.Handle);

            // The new player has no clip, so the block below plays one; the old player's clips
            // went with it.
            component.PlayerClip = null;
            ResourceHold.Drop(ref component.PlayerClipHold);
            ResourceHold.Drop(ref component.PreviousClipHold);
        }

        // The CLIP changes independently of the skeleton: an editor's picks land one at a
        // time, and a hot reload swaps the product mid play. Automatic playback starts the new
        // clip; anyone driving the player by hand keeps doing so. Not while the scene stands
        // still: the clip starts when the simulation does.
        AnimationClip? clip = component.Clip.Get;
        if (!Scene.SimulationEnabled)
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
        }
        else if (!ReferenceEquals(clip, component.PlayerClip))
        {
            component.PlayerClip = clip;
            if (component.AutoPlay && (clip != null))
            {
                // A clip changed mid play eases in when asked (SetClip's blend); the first clip,
                // and the start time, start at once.
                component.Player.CrossFadeTo(clip, component.ClipFade);

                // What the player samples now, and the clip it fades from.
                ResourceHold.Drop(ref component.PreviousClipHold);
                component.PreviousClipHold = component.PlayerClipHold;
                component.PlayerClipHold = null;
                ResourceHold.Replace(ref component.PlayerClipHold, component.Clip.Handle);
                if ((component.StartTime != 0.0f) && (component.ClipFade <= 0.0f))
                {
                    component.Player.SetCurrentTime(component.StartTime);
                }
            }

            component.ClipFade = 0.0f;
        }

        component.Player.Speed = component.Speed;
        if (Scene.SimulationEnabled)
        {
            OneShots.Start(ref component.OneShot, component.Player.Overlay);
            component.Player.Update(deltaTime);
            OneShots.Ended(ref component.OneShot, component.Player.ConsumeOneShotEnded(), owner,
                m_ended);
            RootMotionApply.Apply(Scene, owner, component.MeshEntities,
                component.RootMotionTarget, component.RootMotion, ref component.RootMotionState,
                component.Player.ConsumeRootMotion(), deltaTime);
        }

        // The pose is evaluated here, once a frame, whether or not anything draws it: its
        // modifiers (foot IK's ground probes) step with the frame, not with a reader.
        _ = component.Player.GetSkinningMatrices();
    }
}
