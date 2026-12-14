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

/// Skeletal animation on an entity: a player over a shared skeleton plays a clip and produces
/// the per bone skinning matrices every frame.
///
/// The resource references serialize as ids and resolve through the manager's proxies, which
/// is the editor picker and the scene round trip; runtime code sets the object directly
/// instead. The manager rebuilds the player when the skeleton object changes, so a pick or a
/// hot reload is picked up rather than played against a dead skeleton.
///
/// The feed targets are named by STABLE ids rather than handles, so they serialize and a
/// prefab spawn remaps them: ONE animator can drive every skinned mesh node of a multi part
/// character. An empty list feeds the component's own entity.
///
/// The player and the lists are MADE AND CLEARED BY THE MANAGER, through the pool's lifecycle
/// hooks, as every other component's are.
[SerializableComponent("skeletal_animation", 2, 1)]
[Reflect]
[DisplayName("Skeletal Animation")]
[Category("Animation")]
[Description("Plays one animation clip on a skeleton and poses the entity's skinned meshes with it.")]
public struct SkeletalAnimationComponent : ISerializable, IComponentResources
{
    public Ref<Skeleton> Skeleton = new Ref<Skeleton>(Guid.Empty);

    public Ref<AnimationClip> Clip = new Ref<AnimationClip>(Guid.Empty);

    /// Created lazily by the manager, on the first tick that has a skeleton.
    [Hidden]
    public AnimationPlayer? Player = null;

    /// The skeleton the player was built for, BORROWED, and compared by reference.
    [Hidden]
    public Skeleton? PlayerSkeleton = null;

    /// The clip last handed to the player, BORROWED.
    [Hidden]
    public AnimationClip? PlayerClip = null;

    /// Keep what the player samples loaded, whatever the references name meanwhile: its
    /// skeleton, the clip it was last handed, and the one before (a crossfade still samples it).
    [Hidden]
    public ResourceHold? PlayerSkeletonHold = null;

    [Hidden]
    public ResourceHold? PlayerClipHold = null;

    [Hidden]
    public ResourceHold? PreviousClipHold = null;

    /// The entities whose mesh receives the matrices. Empty means the owner.
    [DisplayName("Mesh Entities")]
    public List<EntityRef>? MeshEntities = null;

    public float Speed = 1.0f;

    /// The initial clock, which is what desynchronises a herd. Applied on the first tick.
    public float StartTime = 0.0f;

    /// Play the bound clip on the first tick.
    public bool AutoPlay = true;

    /// What the animator does with its clips' root motion: Ignore by default.
    [DisplayName("Root Motion")]
    public RootMotionMode RootMotion = RootMotionMode.Ignore;

    /// What Entity mode moves: a gameplay root holding the model; empty is this entity.
    [DisplayName("Root Motion Target")]
    public EntityRef RootMotionTarget = default;

    /// The last tick's root motion, runtime only.
    [Hidden]
    public RootMotionRuntime RootMotionState = new RootMotionRuntime();

    /// A one-shot over the clip, runtime only.
    [Hidden]
    public OneShotRuntime OneShot = new OneShotRuntime();

    /// The next clip change eases over this many seconds (the facade's SetClip with a blend),
    /// runtime only.
    [Hidden]
    public float ClipFade = 0.0f;

    public SkeletalAnimationComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        Skeleton.Bind(manager);
        Clip.Bind(manager);
    }

    /// The references and the tunables persist. The player and the per frame feed state are
    /// runtime only.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        MeshEntities ??= [];
        SerializeValue(ar, "skeleton", ref Skeleton.Id);
        SerializeValue(ar, "clip", ref Clip.Id);
        SerializeValue(ar, "speed", ref Speed);
        SerializeValue(ar, "startTime", ref StartTime);
        SerializeValue(ar, "autoPlay", ref AutoPlay);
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
