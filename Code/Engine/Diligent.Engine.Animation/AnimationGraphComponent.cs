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

/// State machine driven skeletal animation: a graph player over a shared skeleton and graph
/// evaluates transitions, blend trees and layer blending each frame, and produces the per bone
/// skinning matrices.
///
/// The richer counterpart to SkeletalAnimationComponent, which plays one clip. Transitions
/// are driven through the player's parameters. The feed contract is the same: the named
/// entities receive the matrices, and an empty list feeds the owner.
[SerializableComponent("animation_graph", 2, 1)]
[Reflect]
[DisplayName("Animation Graph")]
[Category("Animation")]
[Description("Animates a skeleton through an animation graph's states and blends, posing its skinned meshes.")]
public struct AnimationGraphComponent : ISerializable, IComponentResources
{
    public Ref<Skeleton> Skeleton = new Ref<Skeleton>(Guid.Empty);

    public Ref<AnimationGraph> Graph = new Ref<AnimationGraph>(Guid.Empty);

    /// Created lazily by the manager.
    [Hidden]
    public AnimationGraphPlayer? Player = null;

    /// What the player was built for, BORROWED and compared by reference.
    [Hidden]
    public Skeleton? PlayerSkeleton = null;

    [Hidden]
    public AnimationGraph? PlayerGraph = null;

    /// Keep PlayerSkeleton and PlayerGraph loaded while the player reads them, whatever the
    /// references name meanwhile.
    [Hidden]
    public ResourceHold? PlayerSkeletonHold = null;

    [Hidden]
    public ResourceHold? PlayerGraphHold = null;

    /// The feed targets, by stable id. Empty means the owner.
    [DisplayName("Mesh Entities")]
    public List<EntityRef>? MeshEntities = null;

    /// Whether to evaluate at all this frame.
    public bool Active = true;

    /// What the animator does with its clips' root motion: Ignore by default.
    [DisplayName("Root Motion")]
    public RootMotionMode RootMotion = RootMotionMode.Ignore;

    /// What Entity mode moves: a gameplay root holding the model; empty is this entity.
    [DisplayName("Root Motion Target")]
    public EntityRef RootMotionTarget = default;

    /// The last tick's root motion, runtime only.
    [Hidden]
    public RootMotionRuntime RootMotionState = new RootMotionRuntime();

    /// A one-shot over the graph's pose, runtime only.
    [Hidden]
    public OneShotRuntime OneShot = new OneShotRuntime();

    public AnimationGraphComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        Skeleton.Bind(manager);
        Graph.Bind(manager);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        MeshEntities ??= [];
        SerializeValue(ar, "skeleton", ref Skeleton.Id);
        SerializeValue(ar, "graph", ref Graph.Id);
        SerializeValue(ar, "active", ref Active);
        AnimationFeed.SerializeTargets(ar, MeshEntities);

        // Data version 2: root motion; a version 1 record reads as Ignore.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 2))
        {
            byte mode = (byte)RootMotion;
            SerializeValue(ar, "rootMotion", ref mode);
            RootMotion = (RootMotionMode)mode;
            SerializeValue(ar, "rootMotionTarget", ref RootMotionTarget.Id);
        }
    }
}
