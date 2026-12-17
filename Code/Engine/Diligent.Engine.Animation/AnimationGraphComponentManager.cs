using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Engine.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// Ticks every graph animation in the animation phase, exactly as the clip manager does but
/// evaluating a graph player.
///
/// It runs at a LOWER update order than the clip manager, so a graph backed entity is driven
/// by its graph. An entity is expected to carry one or the other: both pose the same mesh, and
/// drawing takes the palette of the first to answer, this one. Time is simulation gated and
/// the pose is not, as in the clip manager (see its comment).
public class AnimationGraphComponentManager
    : ResourceBindingComponentManager<AnimationGraphComponent>, ISkinningPaletteSource
{
    /// Which of its animators posed each mesh at the last update.
    private readonly PosedMeshes m_posed = new PosedMeshes();

    /// The one-shots that ended since the last DrainEnded.
    private readonly List<OneShotEnded> m_ended = [];

    /// The clip events passed since the last DrainEvents.
    private readonly List<ClipEventFired> m_events = [];

    /// Before the clip manager, which sits at nought.
    public override int UpdateOrder => -1;

    public override ISkinningPaletteSource AsSkinningPaletteSource => this;

    /// Changes when a mesh its animators pose starts or stops being posed.
    public ulong PosedVersion => m_posed.Version;

    // ---- the parameters ----
    //
    // The player is built on the first tick that has a skeleton and a graph; before then
    // these are no-ops. An unknown name is a no-op in the player.

    public void SetFloat(EntityHandle entity, string name, float value) =>
        Player(entity)?.SetFloat(name, value);

    public void SetInt(EntityHandle entity, string name, int value) =>
        Player(entity)?.SetInt(name, value);

    public void SetBool(EntityHandle entity, string name, bool value) =>
        Player(entity)?.SetBool(name, value);

    /// Fires a trigger; the graph consumes it on the transition that reads it.
    public void SetTrigger(EntityHandle entity, string name) =>
        Player(entity)?.SetTrigger(name);

    // ---- one-shots: a clip once over whatever state the graph is in, blended in and out ----

    /// Asks for `clip` to play over the entity's graph once its clip has loaded. One already
    /// playing gives way.
    public void PlayOneShot(EntityHandle entity, Guid clip, OneShotSettings settings)
    {
        ref AnimationGraphComponent component = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref component))
        {
            OneShots.Request(ref component.OneShot, Resources, clip, settings);
        }
    }

    /// Blends the entity's one-shot out over `blendOut` seconds; it then reports its end.
    public void StopOneShot(EntityHandle entity, float blendOut)
    {
        ref AnimationGraphComponent component = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref component))
        {
            OneShots.Stop(ref component.OneShot, component.Player?.Overlay, blendOut);
        }
    }

    /// From the request until the one-shot has blended out.
    public bool IsPlayingOneShot(EntityHandle entity)
    {
        ref readonly AnimationGraphComponent component = ref Get(entity);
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

        using (ProfileScope("Animation.Graph"))
        {
            // Recorded again below: an animator gone, or a mesh it stopped naming, drops out.
            m_posed.Begin();
            ForEachEdit((ref AnimationGraphComponent component, EntityHandle owner) =>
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

        ref readonly AnimationGraphComponent component = ref Get(animator);
        if (Unsafe.IsNullRef(in component) || (component.Player == null))
        {
            return false;
        }

        outPalette.Current = component.Player.EvaluatedSkinningMemory;
        outPalette.Previous = component.Player.PrevSkinningMemory;
        return true;
    }

    protected override void OnComponentCreated(ref AnimationGraphComponent component,
        EntityHandle entity) =>
        component.MeshEntities = [];

    /// The base sweeps the components through here on teardown; mid teardown the scene's other
    /// systems may be gone, so a driven character is released only while the scene is still
    /// there.
    protected override void OnComponentDestroyed(ref AnimationGraphComponent component,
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
        component.PlayerGraph = null;
        ResourceHold.Drop(ref component.PlayerSkeletonHold);
        ResourceHold.Drop(ref component.PlayerGraphHold);
        ResourceHold.Drop(ref component.OneShot.PlayingHold);
    }

    private AnimationGraphPlayer? Player(EntityHandle entity)
    {
        ref readonly AnimationGraphComponent component = ref Get(entity);
        return !Unsafe.IsNullRef(in component) ? component.Player : null;
    }

    private void Tick(MeshComponentManager meshes, ref AnimationGraphComponent component,
        EntityHandle owner, float deltaTime)
    {
        // Recorded first, so a frozen animator's meshes keep its last pose.
        m_posed.RecordAll(Scene!, meshes, owner, component.MeshEntities,
            (component.Player != null) && !component.Player.EvaluatedSkinningMatrices.IsEmpty);

        // Frozen.
        if (!Scene!.IsEffectivelyActive(owner))
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
            return;
        }

        Skeleton? skeleton = component.Skeleton.Get;
        AnimationGraph? graph = component.Graph.Get;
        if ((skeleton == null) || (graph == null))
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
            return;
        }

        // (Re)build when EITHER object changed: the first tick, a pick, a reload.
        if ((component.Player == null) || !ReferenceEquals(component.PlayerSkeleton, skeleton)
            || !ReferenceEquals(component.PlayerGraph, graph))
        {
            component.Player = new AnimationGraphPlayer(graph, skeleton);

            // Its clip events, for the animation subsystem to tell its listeners.
            component.Player.SetEventHandler(
                (name, time) => m_events.Add(new ClipEventFired(owner, name)));
            component.PlayerSkeleton = skeleton;
            component.PlayerGraph = graph;
            ResourceHold.Replace(ref component.PlayerSkeletonHold, component.Skeleton.Handle);
            ResourceHold.Replace(ref component.PlayerGraphHold, component.Graph.Handle);
        }

        if (!component.Active)
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
            return;
        }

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
        else
        {
            RootMotionApply.Release(Scene, ref component.RootMotionState);
        }

        // The pose is evaluated here, once a frame, whether or not anything draws it: its
        // modifiers (foot IK's ground probes) step with the frame, not with a reader.
        _ = component.Player.GetSkinningMatrices();
    }
}
