using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Animation;

/// The animator an IK component drives, as found this frame.
public struct IkAnimatorLink
{
    public EntityHandle Entity = EntityHandle.Invalid;

    /// Null until the animator builds its player. BORROWED.
    public PoseModifierStack? Stack = null;

    /// BORROWED.
    public Skeleton? Skeleton = null;

    /// Whose world is the skeleton's model space: the first mesh entity, else the animator.
    public EntityHandle ModelEntity = EntityHandle.Invalid;

    public IkAnimatorLink()
    {
    }
}

/// How an IK component's animator was found.
public enum IkLookup : byte
{
    None,
    Found,

    /// Nothing at or above, several below.
    Ambiguous,
}

/// The animator an IK component names, as authoring sees it: component data, no player.
public struct IkAuthoringAnimator
{
    /// BORROWED; null until the skeleton resource has loaded.
    public Skeleton? Skeleton = null;

    public EntityHandle ModelEntity = EntityHandle.Invalid;

    public IkAuthoringAnimator()
    {
    }
}

/// The values every IK component carries that its manager's shared step reads.
public struct IkCommon
{
    public IkRuntime? Runtime;
    public bool Active;
    public float Weight;
    public float FadeSeconds;
    public int Order;
    public bool DebugDraw;

    /// On, but held off for now: an aim released past its limits (none other is).
    public bool HeldOff;
}

/// Inverse kinematics on scene entities: finding the animator, taking a modifier off it, drawing
/// a solve, and a caller's view of an entity's components.
public static class IkScene
{
    /// The animator on `entity` itself, if any (a graph before a single clip, as they tick).
    public static bool AnimatorOn(Scene scene, EntityHandle entity, out IkAnimatorLink outLink)
    {
        ArgumentNullException.ThrowIfNull(scene);

        outLink = new IkAnimatorLink();
        AnimationGraphComponentManager? graphs =
            scene.GetSystem<AnimationGraphComponentManager>();
        if (graphs != null)
        {
            ref readonly AnimationGraphComponent graph = ref graphs.Get(entity);
            if (!Unsafe.IsNullRef(in graph))
            {
                outLink.Entity = entity;
                outLink.Stack = graph.Player?.Modifiers;
                outLink.Skeleton = graph.PlayerSkeleton;
                outLink.ModelEntity = ModelEntity(scene, graph.MeshEntities, entity);
                return true;
            }
        }

        SkeletalAnimationComponentManager? clips =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        if (clips != null)
        {
            ref readonly SkeletalAnimationComponent clip = ref clips.Get(entity);
            if (!Unsafe.IsNullRef(in clip))
            {
                outLink.Entity = entity;
                outLink.Stack = clip.Player?.Modifiers;
                outLink.Skeleton = clip.PlayerSkeleton;
                outLink.ModelEntity = ModelEntity(scene, clip.MeshEntities, entity);
                return true;
            }
        }

        return false;
    }

    /// The animator an IK component on `from` drives: the nearest at or above it (a component
    /// under the model, or on it), else the ONE below it (a component on a gameplay root whose
    /// model is a child, the importer's prefab). Several below is ambiguous: reordering children
    /// must never retarget the IK silently.
    public static IkLookup FindAnimator(Scene scene, EntityHandle from, out IkAnimatorLink outLink)
    {
        ArgumentNullException.ThrowIfNull(scene);

        IkAnimatorLink link = new IkAnimatorLink();

        // Recorded only on a match: AnimatorOn clears its answer on a miss, and the walk below
        // visits misses after the match it keeps.
        IkLookup lookup = FindFrom(scene, from, e =>
        {
            if (!AnimatorOn(scene, e, out IkAnimatorLink on))
            {
                return false;
            }

            link = on;
            return true;
        });
        outLink = (lookup == IkLookup.Found) ? link : new IkAnimatorLink();
        return lookup;
    }

    /// What authoring needs of an IK component's animator, from the component data alone (an
    /// edit scene has no players): its skeleton once the resource has loaded (null before), and
    /// the entity whose world is the skeleton's model space. The same rule as FindAnimator.
    public static IkLookup FindAuthoringAnimator(Scene scene, EntityHandle from,
        out IkAuthoringAnimator outAnimator)
    {
        ArgumentNullException.ThrowIfNull(scene);

        IkAuthoringAnimator found = new IkAuthoringAnimator();
        AnimationGraphComponentManager? graphs =
            scene.GetSystem<AnimationGraphComponentManager>();
        SkeletalAnimationComponentManager? clips =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        IkLookup lookup = FindFrom(scene, from, e =>
        {
            if (graphs != null)
            {
                ref readonly AnimationGraphComponent graph = ref graphs.Get(e);
                if (!Unsafe.IsNullRef(in graph))
                {
                    found.Skeleton = graph.Skeleton.Get;
                    found.ModelEntity = ModelEntity(scene, graph.MeshEntities, e);
                    return true;
                }
            }

            if (clips != null)
            {
                ref readonly SkeletalAnimationComponent clip = ref clips.Get(e);
                if (!Unsafe.IsNullRef(in clip))
                {
                    found.Skeleton = clip.Skeleton.Get;
                    found.ModelEntity = ModelEntity(scene, clip.MeshEntities, e);
                    return true;
                }
            }

            return false;
        });
        outAnimator = (lookup == IkLookup.Found) ? found : new IkAuthoringAnimator();
        return lookup;
    }

    /// A bone's bind pose position in the world, through the model entity: where the editor's
    /// gizmos draw a chain before any animation. False for a name not in the skeleton.
    public static bool BindBoneWorld(Scene scene, IkAuthoringAnimator animator, string bone,
        out Float3 outWorld)
    {
        ArgumentNullException.ThrowIfNull(scene);

        outWorld = new Float3(0, 0, 0);
        if (animator.Skeleton == null)
        {
            return false;
        }

        int index = animator.Skeleton.FindBone(bone);
        Bone? b = (index >= 0) ? animator.Skeleton.GetBone(index) : null;
        if (b == null)
        {
            return false;
        }

        outWorld = TransformPoint(InverseKinematics.Position(Inverse(b.InverseBindPose)),
            scene.ComposeWorldMatrix(animator.ModelEntity));
        return true;
    }

    /// Takes a component's modifier off its animator's player, if both are still there: looked
    /// up afresh, since the player may have been rebuilt or gone.
    public static void Detach(Scene scene, IkRuntime? runtime)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if ((runtime == null) || !scene.IsValid(runtime.Animator))
        {
            return;
        }

        if (AnimatorOn(scene, runtime.Animator, out IkAnimatorLink link) && (link.Stack != null))
        {
            link.Stack.Remove(runtime.Modifier);
        }
    }

    /// The world point a component reaches for: its target entity, else the caller's point,
    /// else its own entity. False when a named target entity is gone.
    public static bool TargetWorld(Scene scene, EntityRef target, IkRuntime runtime,
        EntityHandle owner, out Float4x4 outWorld)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(runtime);

        if (!target.IsNil)
        {
            EntityHandle e = scene.FindEntity(target.Id);
            if (!scene.IsValid(e))
            {
                outWorld = Float4x4.Identity();
                return false;
            }

            outWorld = scene.ComposeWorldMatrix(e);
            return true;
        }

        if (runtime.HasTargetPoint)
        {
            outWorld = Float4x4.Translation(runtime.TargetPoint);
            return true;
        }

        outWorld = scene.ComposeWorldMatrix(owner);
        return true;
    }

    /// Draws a component's last solve: the chain, its target (green reached, orange not), its
    /// pole.
    public static void Draw(DebugDraw draw, IkRuntime? runtime)
    {
        ArgumentNullException.ThrowIfNull(draw);

        IkModifier? m = runtime?.Modifier;
        if ((m == null) || !m.Solved || (runtime!.Status != IkStatus.Solving))
        {
            return;
        }

        Color chain = new Color(0.3f, 0.7f, 1.0f, 1.0f);
        Color reached = new Color(0.2f, 0.9f, 0.3f, 1.0f);
        Color missed = new Color(1.0f, 0.55f, 0.1f, 1.0f);
        for (int i = 0; (i + 1) < m.DrawnCount; i++)
        {
            if ((m.DrawnStride == 0) || (((i + 1) % m.DrawnStride) != 0))
            {
                draw.DrawLine(m.ChainWorld[i], m.ChainWorld[i + 1], chain, true);
            }
        }

        for (int i = 0; i < m.DrawnCount; i++)
        {
            draw.DrawWireSphere(m.ChainWorld[i], 0.02f, chain, 8, true);
        }

        if (m.Kind == IkKind.Foot)
        {
            // Each leg's ground: green where a planted foot found it, orange where none was
            // found.
            for (int i = 0; (i < m.FootLegs.Count) && (i < InverseKinematics.MaxFootIkLegs); i++)
            {
                Float3 foot = m.ChainWorld[(i * 3) + 2];
                if (m.FootHitWorld[i])
                {
                    draw.DrawLine(foot, m.FootGroundWorld[i], reached, true);
                    draw.DrawWireSphere(m.FootGroundWorld[i], 0.04f, reached, 10, true);
                }
                else
                {
                    draw.DrawWireSphere(foot, 0.04f, missed, 10, true);
                }
            }

            return;
        }

        draw.DrawWireSphere(runtime.TargetWorld, 0.05f,
            m.Result.Reached ? reached : missed, 12, true);
        if (runtime.HasPoleWorld && (m.DrawnCount > 1))
        {
            draw.DrawLine(m.ChainWorld[1], runtime.PoleWorld,
                new Color(0.8f, 0.4f, 1.0f, 1.0f), true);
        }
    }

    /// The world point the entity's IK components reach for while they name no target entity.
    public static void SetTarget(Scene scene, EntityHandle entity, Float3 worldPosition) =>
        ForEachRuntime(scene, entity, runtime =>
        {
            runtime.HasTargetPoint = true;
            runtime.TargetPoint = worldPosition;
        });

    /// Whether every IK component on the entity reached its target on the last solve.
    public static bool Reached(Scene scene, EntityHandle entity)
    {
        bool any = false;
        bool all = true;
        ForEachRuntime(scene, entity, runtime =>
        {
            any = true;
            all = all && (runtime.Status == IkStatus.Solving) && runtime.Modifier.Solved
                && runtime.Modifier.Result.Reached;
        });
        return any && all;
    }

    /// The largest miss: metres for a two bone chain, radians for an aim.
    public static float Error(Scene scene, EntityHandle entity)
    {
        float worst = 0.0f;
        ForEachRuntime(scene, entity, runtime =>
        {
            if (runtime.Modifier.Solved)
            {
                worst = Max(worst, runtime.Modifier.Result.Error);
            }
        });
        return worst;
    }

    private static EntityHandle ModelEntity(Scene scene, List<EntityRef>? meshes,
        EntityHandle animator)
    {
        if (meshes != null)
        {
            foreach (EntityRef mesh in meshes)
            {
                EntityHandle e = scene.FindEntity(mesh.Id);
                if (scene.IsValid(e))
                {
                    return e;
                }
            }
        }

        return animator;
    }

    /// The animator walk both lookups share: `isAnimator` answers for one entity, recording what
    /// it found. The nearest at or above `from`, else the ONE below it, depth first.
    private static IkLookup FindFrom(Scene scene, EntityHandle from,
        Func<EntityHandle, bool> isAnimator)
    {
        EntityHandle e = from;
        for (int depth = 0; scene.IsValid(e) && (depth < 1024); depth++)
        {
            if (isAnimator(e))
            {
                return IkLookup.Found;
            }

            e = scene.GetParent(e);
        }

        // Every entity below `from`, depth first; the first match is kept, a second is
        // ambiguous.
        bool found = false;
        e = scene.IsValid(from) ? scene.GetFirstChild(from) : EntityHandle.Invalid;
        for (int visited = 0; scene.IsValid(e) && (visited < 65536); visited++)
        {
            if (isAnimator(e))
            {
                // The second match overwrote the first's record; it is not answered anyway.
                if (found)
                {
                    return IkLookup.Ambiguous;
                }

                found = true;
            }

            if (scene.IsValid(scene.GetFirstChild(e)))
            {
                e = scene.GetFirstChild(e);
                continue;
            }

            while (scene.IsValid(e) && (e != from) && !scene.IsValid(scene.GetNextSibling(e)))
            {
                e = scene.GetParent(e);
            }

            if (!scene.IsValid(e) || (e == from))
            {
                break;
            }

            e = scene.GetNextSibling(e);
        }

        return found ? IkLookup.Found : IkLookup.None;
    }

    /// The IK components on an entity, as the facade calls see them.
    private static void ForEachRuntime(Scene scene, EntityHandle entity,
        Action<IkRuntime> visit)
    {
        if (scene == null)
        {
            return;
        }

        TwoBoneIkComponentManager? twoBone = scene.GetSystem<TwoBoneIkComponentManager>();
        if (twoBone != null)
        {
            ref TwoBoneIkComponent c = ref twoBone.Edit(entity);
            if (!Unsafe.IsNullRef(ref c) && (c.Runtime != null))
            {
                visit(c.Runtime);
            }
        }

        AimIkComponentManager? aim = scene.GetSystem<AimIkComponentManager>();
        if (aim != null)
        {
            ref AimIkComponent c = ref aim.Edit(entity);
            if (!Unsafe.IsNullRef(ref c) && (c.Runtime != null))
            {
                visit(c.Runtime);
            }
        }

        FootIkComponentManager? feet = scene.GetSystem<FootIkComponentManager>();
        if (feet != null)
        {
            ref FootIkComponent c = ref feet.Edit(entity);
            if (!Unsafe.IsNullRef(ref c) && (c.Runtime != null))
            {
                visit(c.Runtime);
            }
        }
    }
}

/// The work every IK manager shares: the animator, the chain, the fade, the stack. A derived
/// manager supplies its components' common values, Resolve (bone names to indices; a failure
/// names what failed) and Fill (the frame's targets in model space, and its seconds).
///
/// Before the animation graph (-1) and single clip (0) managers, whose players run the solve.
public abstract class IkComponentManagerBase<T> : SerializableComponentManager<T>
    where T : struct, ISerializable
{
    public override bool IsSimulationOnly => true;

    public override int UpdateOrder => -2;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostUpdate) || (Scene == null))
        {
            return;
        }

        using (ProfileScope("Animation.Ik"))
        {
            ForEachEdit((ref T component, EntityHandle owner) =>
                Step(ref component, owner, deltaTime));
        }
    }

    /// Draws every component asking for it (DebugDraw) into `draw`.
    public void DrawDebug(DebugDraw draw)
    {
        ForEach((in T component, EntityHandle owner) =>
        {
            IkCommon common = Common(in component);
            if (common.DebugDraw)
            {
                IkScene.Draw(draw, common.Runtime);
            }
        });
    }

    protected abstract IkCommon Common(in T component);

    /// The chain's bones by name; `failed` says what did not resolve when the answer is not
    /// Solving. A STRING OUT rather than the Beef's appended String, which the caller owned.
    protected abstract IkStatus Resolve(ref T component, Skeleton skeleton, out string failed);

    protected abstract bool Fill(ref T component, EntityHandle owner, Float4x4 worldToModel,
        float deltaTime);

    protected void Detach(IkRuntime? runtime)
    {
        if (Scene != null)
        {
            IkScene.Detach(Scene, runtime);
        }
    }

    private void Disable(IkRuntime runtime, EntityHandle owner, IkStatus status, string detail)
    {
        Detach(runtime);
        runtime.Status = status;
        runtime.Weight = 0.0f;
        if (runtime.Logged != status)
        {
            runtime.Logged = status;
            GlobalLogger.Log(LogLevel.Warning,
                $"Animation: inverse kinematics on '{Scene!.GetEntityName(owner)}' is off: {detail}");
        }
    }

    private void Step(ref T component, EntityHandle owner, float deltaTime)
    {
        IkCommon common = Common(in component);
        IkRuntime? runtime = common.Runtime;
        if (runtime == null)
        {
            return;
        }

        if (!Scene!.IsEffectivelyActive(owner))
        {
            Detach(runtime);
            runtime.Weight = 0.0f;
            return;
        }

        IkLookup lookup = IkScene.FindAnimator(Scene, owner, out IkAnimatorLink link);
        if (lookup == IkLookup.Ambiguous)
        {
            Disable(runtime, owner, IkStatus.NoAnimator,
                "nothing animated at or above it and several below: put it on or under one model");
            return;
        }

        if (lookup != IkLookup.Found)
        {
            Disable(runtime, owner, IkStatus.NoAnimator,
                "no animation graph or skeletal animation at, above or below it");
            return;
        }

        if (link.Entity != runtime.Animator)
        {
            Detach(runtime);
            runtime.Animator = link.Entity;
            runtime.ResolvedFor = null;
        }

        if ((link.Stack == null) || (link.Skeleton == null))
        {
            // The animator builds its player on its first tick.
            runtime.Status = IkStatus.Waiting;
            return;
        }

        if (!ReferenceEquals(runtime.ResolvedFor, link.Skeleton))
        {
            IkStatus resolved = Resolve(ref component, link.Skeleton, out string failed);
            if (resolved != IkStatus.Solving)
            {
                runtime.ResolvedFor = null;
                Disable(runtime, owner, resolved, failed);
                return;
            }

            runtime.ResolvedFor = link.Skeleton;
        }

        runtime.Status = IkStatus.Solving;
        runtime.Logged = IkStatus.Solving;

        // The weight eases toward its goal at full scale per FadeSeconds. A component held off
        // (an aim released past its limits) eases out but keeps solving at weight nought, so its
        // solve still says when the target comes back.
        bool heldOff = common.Active && common.HeldOff;
        float goal = (common.Active && !heldOff) ? Clamp(common.Weight, 0.0f, 1.0f) : 0.0f;
        float step = (common.FadeSeconds > 0.0f) ? (deltaTime / common.FadeSeconds) : 1.0f;
        runtime.Weight = (runtime.Weight < goal)
            ? Min(goal, runtime.Weight + step)
            : Max(goal, runtime.Weight - step);
        if ((runtime.Weight <= 0.0f) && !heldOff)
        {
            Detach(runtime);
            return;
        }

        // Composed fresh: the cached world matrices update only after PostUpdate.
        Float4x4 modelToWorld = Scene.ComposeWorldMatrix(link.ModelEntity);
        Float4x4 worldToModel = Inverse(modelToWorld);
        runtime.Modifier.ModelToWorld = modelToWorld;
        runtime.Modifier.WorldToModel = worldToModel;
        if (!Fill(ref component, owner, worldToModel, deltaTime))
        {
            // The target entity is gone: nothing to reach this frame.
            Detach(runtime);
            return;
        }

        if (runtime.Order != common.Order)
        {
            link.Stack.Remove(runtime.Modifier);
            runtime.Order = common.Order;
        }

        // A no operation while it is there.
        link.Stack.Add(runtime.Modifier, runtime.Order);
    }
}

public class TwoBoneIkComponentManager : IkComponentManagerBase<TwoBoneIkComponent>
{
    protected override void OnComponentCreated(ref TwoBoneIkComponent component,
        EntityHandle entity)
    {
        component.StartBone = string.Empty;
        component.MidBone = string.Empty;
        component.EndBone = string.Empty;
        component.Runtime = new IkRuntime();
    }

    protected override void OnComponentDestroyed(ref TwoBoneIkComponent component,
        EntityHandle entity)
    {
        Detach(component.Runtime);
        component.Runtime = null;
    }

    protected override IkCommon Common(in TwoBoneIkComponent c) => new IkCommon
    {
        Runtime = c.Runtime,
        Active = c.Active,
        Weight = c.Weight,
        FadeSeconds = c.FadeSeconds,
        Order = c.Order,
        DebugDraw = c.DebugDraw,
    };

    protected override IkStatus Resolve(ref TwoBoneIkComponent c, Skeleton skeleton,
        out string failed)
    {
        failed = string.Empty;
        string[] names = [c.StartBone, c.MidBone, c.EndBone];
        Span<int> bones = [-1, -1, -1];
        for (int i = 0; i < 3; i++)
        {
            bones[i] = skeleton.FindBone(names[i]);
            if (bones[i] < 0)
            {
                failed = $"no bone named '{names[i]}' in its animator's skeleton";
                return IkStatus.UnknownBone;
            }
        }

        // The end may be detached (an IK target bone off the root): not below the mid, and then
        // neither carried by the start nor above it.
        bool endBelowMid = InverseKinematics.IsBelow(skeleton, bones[2], bones[1]);
        if (!InverseKinematics.IsBelow(skeleton, bones[1], bones[0])
            || (!endBelowMid && ((bones[2] == bones[0]) || (bones[2] == bones[1])
                || InverseKinematics.IsBelow(skeleton, bones[2], bones[0])
                || InverseKinematics.IsBelow(skeleton, bones[0], bones[2]))))
        {
            failed = $"'{c.StartBone}', '{c.MidBone}', '{c.EndBone}' are not a chain (the mid "
                + "below the start, the end below the mid or apart from the chain)";
            return IkStatus.NotAChain;
        }

        IkModifier m = c.Runtime!.Modifier;
        m.Kind = IkKind.TwoBone;
        m.Chain = new TwoBoneIkChain(bones[0], bones[1], bones[2]);
        return IkStatus.Solving;
    }

    protected override bool Fill(ref TwoBoneIkComponent c, EntityHandle owner,
        Float4x4 worldToModel, float deltaTime)
    {
        IkRuntime runtime = c.Runtime!;
        if (!IkScene.TargetWorld(Scene!, c.Target, runtime, owner, out Float4x4 targetWorld))
        {
            return false;
        }

        ref TwoBoneIkSettings s = ref runtime.Modifier.TwoBone;
        runtime.TargetWorld = InverseKinematics.Position(targetWorld);
        s.Target = TransformPoint(runtime.TargetWorld, worldToModel);
        s.MatchRotation = c.MatchRotation;
        if (c.MatchRotation)
        {
            s.TargetRotation = InverseKinematics.RotationOf(targetWorld * worldToModel);
        }

        s.HasPole = false;
        runtime.HasPoleWorld = false;
        if (!c.Pole.IsNil)
        {
            EntityHandle pole = Scene!.FindEntity(c.Pole.Id);
            if (Scene.IsValid(pole))
            {
                runtime.PoleWorld =
                    InverseKinematics.Position(Scene.ComposeWorldMatrix(pole));
                runtime.HasPoleWorld = true;
                s.HasPole = true;
                s.Pole = TransformPoint(runtime.PoleWorld, worldToModel);
            }
        }

        s.HingeAxis = c.HingeAxis;
        s.Weight = runtime.Weight;
        return true;
    }
}

public class AimIkComponentManager : IkComponentManagerBase<AimIkComponent>
{
    protected override void OnComponentCreated(ref AimIkComponent component, EntityHandle entity)
    {
        component.Bones = [];
        component.Runtime = new IkRuntime();
    }

    protected override void OnComponentDestroyed(ref AimIkComponent component,
        EntityHandle entity)
    {
        Detach(component.Runtime);
        component.Runtime = null;
        component.Bones = null;
    }

    protected override IkCommon Common(in AimIkComponent c) => new IkCommon
    {
        Runtime = c.Runtime,
        Active = c.Active,
        Weight = c.Weight,
        FadeSeconds = c.FadeSeconds,
        Order = c.Order,
        DebugDraw = c.DebugDraw,
        HeldOff = HeldOff(in c),
    };

    protected override IkStatus Resolve(ref AimIkComponent c, Skeleton skeleton,
        out string failed)
    {
        failed = string.Empty;
        List<AimIkBone> bones = c.Bones ??= [];
        if ((bones.Count == 0) || (bones.Count > InverseKinematics.MaxAimBones))
        {
            failed = $"an aim takes 1 to {InverseKinematics.MaxAimBones} bones, it lists "
                + $"{bones.Count}";
            return IkStatus.NotAChain;
        }

        IkModifier m = c.Runtime!.Modifier;
        m.Kind = IkKind.Aim;
        m.AimBones.Clear();
        m.AimShares.Clear();
        for (int i = 0; i < bones.Count; i++)
        {
            int bone = skeleton.FindBone(bones[i].Bone);
            if (bone < 0)
            {
                failed = $"no bone named '{bones[i].Bone}' in its animator's skeleton";
                return IkStatus.UnknownBone;
            }

            if ((i > 0) && !InverseKinematics.IsBelow(skeleton, bone, m.AimBones[i - 1]))
            {
                failed = $"'{bones[i].Bone}' is not below '{bones[i - 1].Bone}'";
                return IkStatus.NotAChain;
            }

            m.AimBones.Add(bone);
            m.AimShares.Add(bones[i].Share);
        }

        return IkStatus.Solving;
    }

    protected override bool Fill(ref AimIkComponent c, EntityHandle owner,
        Float4x4 worldToModel, float deltaTime)
    {
        IkRuntime runtime = c.Runtime!;
        if (!IkScene.TargetWorld(Scene!, c.Target, runtime, owner, out Float4x4 targetWorld))
        {
            return false;
        }

        IkModifier m = runtime.Modifier;
        List<AimIkBone> bones = c.Bones ??= [];

        // The shares follow the component's: an inspector edit needs no re-resolve.
        for (int i = 0; (i < m.AimShares.Count) && (i < bones.Count); i++)
        {
            m.AimShares[i] = bones[i].Share;
        }

        ref AimIkSettings s = ref m.Aim;
        runtime.TargetWorld = InverseKinematics.Position(targetWorld);
        s.Target = TransformPoint(runtime.TargetWorld, worldToModel);
        s.AimAxis = c.AimAxis;
        s.UpAxis = c.UpAxis;
        s.MaxTurn = c.MaxTurn * DegToRad;
        s.MaxTilt = c.MaxTilt * DegToRad;
        s.Weight = runtime.Weight;
        s.HasUp = false;
        m.AimUpIsPoint = false;
        runtime.HasPoleWorld = false;
        if (!c.Up.IsNil)
        {
            EntityHandle up = Scene!.FindEntity(c.Up.Id);
            if (Scene.IsValid(up))
            {
                runtime.PoleWorld = InverseKinematics.Position(Scene.ComposeWorldMatrix(up));
                runtime.HasPoleWorld = true;
                s.HasUp = true;
                m.AimUpIsPoint = true;
                m.AimUpPoint = TransformPoint(runtime.PoleWorld, worldToModel);
            }
        }

        return true;
    }

    /// Released past its limits: its last solve found the target beyond them.
    private static bool HeldOff(in AimIkComponent c)
    {
        IkModifier? m = c.Runtime?.Modifier;
        return (c.BeyondLimits == AimBeyondLimits.Release) && (m != null) && m.Solved
            && m.Result.Valid && m.Result.BeyondLimits;
    }
}

public class FootIkComponentManager : IkComponentManagerBase<FootIkComponent>
{
    protected override void OnComponentCreated(ref FootIkComponent component,
        EntityHandle entity)
    {
        component.Legs = [];
        component.PelvisBone = string.Empty;
        component.Runtime = new IkRuntime();
    }

    protected override void OnComponentDestroyed(ref FootIkComponent component,
        EntityHandle entity)
    {
        Detach(component.Runtime);
        component.Runtime = null;
        component.Legs = null;
    }

    protected override IkCommon Common(in FootIkComponent c) => new IkCommon
    {
        Runtime = c.Runtime,
        Active = c.Active,
        Weight = c.Weight,
        FadeSeconds = c.FadeSeconds,
        Order = c.Order,
        DebugDraw = c.DebugDraw,
    };

    protected override IkStatus Resolve(ref FootIkComponent c, Skeleton skeleton,
        out string failed)
    {
        failed = string.Empty;
        List<FootIkLegBones> legs = c.Legs ??= [];
        if ((legs.Count == 0) || (legs.Count > InverseKinematics.MaxFootIkLegs))
        {
            failed = $"foot IK takes 1 to {InverseKinematics.MaxFootIkLegs} legs, it lists "
                + $"{legs.Count}";
            return IkStatus.NotAChain;
        }

        IkModifier m = c.Runtime!.Modifier;
        m.Kind = IkKind.Foot;
        m.FootLegs.Clear();
        foreach (FootIkLegBones leg in legs)
        {
            string[] names = [leg.StartBone, leg.MidBone, leg.EndBone];
            Span<int> bones = [-1, -1, -1];
            for (int i = 0; i < 3; i++)
            {
                bones[i] = skeleton.FindBone(names[i]);
                if (bones[i] < 0)
                {
                    failed = $"no bone named '{names[i]}' in its animator's skeleton";
                    return IkStatus.UnknownBone;
                }
            }

            // The foot may be detached (an IK target bone off the root): not below the shin, and
            // then not carried by the thigh either.
            bool footBelowShin = InverseKinematics.IsBelow(skeleton, bones[2], bones[1]);
            if (!InverseKinematics.IsBelow(skeleton, bones[1], bones[0])
                || (!footBelowShin && InverseKinematics.IsBelow(skeleton, bones[2], bones[0]))
                || InverseKinematics.IsBelow(skeleton, bones[0], bones[2]))
            {
                failed = $"'{leg.StartBone}', '{leg.MidBone}', '{leg.EndBone}' are not a leg "
                    + "(the shin below the thigh, the foot below the shin or apart from the leg)";
                return IkStatus.NotAChain;
            }

            m.FootLegs.Add(new FootIkLeg(new TwoBoneIkChain(bones[0], bones[1], bones[2]),
                leg.HingeAxis));
        }

        m.FootPelvis = -1;
        if (c.PelvisBone.Length != 0)
        {
            m.FootPelvis = skeleton.FindBone(c.PelvisBone);
            if (m.FootPelvis < 0)
            {
                failed = $"no bone named '{c.PelvisBone}' in its animator's skeleton";
                return IkStatus.UnknownBone;
            }
        }

        // A new chain starts from its goals.
        m.FootState = new FootIkState();
        return IkStatus.Solving;
    }

    protected override bool Fill(ref FootIkComponent c, EntityHandle owner,
        Float4x4 worldToModel, float deltaTime)
    {
        IkModifier m = c.Runtime!.Modifier;
        List<FootIkLegBones> legs = c.Legs ??= [];
        for (int i = 0; (i < m.FootLegs.Count) && (i < legs.Count); i++)
        {
            // Read, modify, WRITE BACK: the Beef edited the element by reference.
            FootIkLeg leg = m.FootLegs[i];
            leg.HingeAxis = legs[i].HingeAxis;
            m.FootLegs[i] = leg;
        }

        ref FootIkSettings s = ref m.Foot;
        s.PelvisDropMax = c.PelvisDropMax;
        s.MaxTilt = c.MaxTilt * DegToRad;
        s.LiftHeight = c.LiftHeight;
        s.GroundHeight = c.GroundHeight;
        s.RaiseRate = c.RaiseRate;
        s.LowerRate = c.LowerRate;
        s.Weight = c.Runtime.Weight;
        m.FootRayUp = Max(c.RayUp, 0.0f);
        m.FootRayDown = Max(c.RayDown, 0.0f);
        m.FootGroupMask = c.GroupMask;
        m.FootStep = deltaTime;
        m.FootNewFrame = true;

        // The first system that answers rays; none, and every foot has no ground.
        m.Rays = null;
        foreach (SceneSystem system in Scene!.Systems)
        {
            m.Rays = system.AsRayQuery;
            if (m.Rays != null)
            {
                break;
            }
        }

        return true;
    }
}
