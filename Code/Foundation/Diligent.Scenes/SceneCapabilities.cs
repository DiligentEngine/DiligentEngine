using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Resource;

namespace Diligent.Scenes;

/// The scene's fixed, solid surfaces as one system knows them: the world space triangles of what
/// it owns that does not move and that things stand on or are blocked by (physics: its static,
/// solid bodies; terrain: its surface). Navigation bakes from every system that has some, so what
/// moves (agents, dynamic bodies, characters) never becomes level geometry.
public interface IStaticGeometrySource
{
    /// Appends the triangles touching bounds, three positions each, counter clockwise seen from
    /// outside; a triangle reaching past bounds comes whole. detail is the finest spacing worth
    /// producing: a sampled surface need not be finer.
    void CollectStaticGeometry(Scene scene, AABB bounds, float detail, List<Float3> outTriangles);
}

/// A system whose components play and then end (particles: an effect that runs out; audio: a sound
/// that is not looping), so a transient entity can tell when everything under it has finished.
public interface IScenePlayback
{
    /// Whether entity has a component of this system that is playing, or that is set to play and
    /// has not started yet (its content still loading). False when it has none, or it has ended.
    bool IsPlaying(EntityHandle entity);
}

/// What a ray found on a solid surface, in world space.
public struct SceneRayHit
{
    public float Distance;
    public Float3 Position;
    public Float3 Normal;

    public SceneRayHit() => Normal = new Float3(0, 1, 0);
}

/// A system that can answer a ray against the scene's solid surfaces (physics: its bodies,
/// triggers never). Lets a system that does not depend on the one owning the surfaces ask what is
/// there: foot IK finds the ground under a foot through it.
public interface ISceneRayQuery
{
    /// The closest solid hit along unit direction from origin within maxDistance, among the
    /// collision groups in groupMask (bit g is group g). False on a miss.
    bool CastRay(Float3 origin, Float3 direction, float maxDistance, uint groupMask,
        out SceneRayHit outHit);
}

/// A system that moves characters (physics: its character controllers), for a system that does
/// not depend on it: an animator walking its character by the clip's root motion.
public interface ISceneCharacterMotion
{
    /// Whether entity has a character this system moves.
    bool HasCharacter(EntityHandle entity);

    /// Its walking velocity (world, m/s; the horizontal part) until the next call: it keeps
    /// colliding and sliding, and gravity and jumps stay its own. Zero stops it.
    void MoveCharacter(EntityHandle entity, Float3 velocity);
}

/// An upright capsule of static content, in world space: from Foot up Height (the whole capsule,
/// foot to the top of its cap; the cylinder between the caps is Height - 2 Radius, at least 0),
/// Radius round, in physics collision group Group. A tree's trunk.
public struct StaticCapsule
{
    public Float3 Foot;
    public float Radius;
    public float Height;
    public byte Group;
}

/// A system whose static content should be solid without an entity per piece (vegetation: a
/// forest's trunks): physics asks it for capsules when it builds its bodies, so neither domain
/// links the other.
public interface IStaticColliderSource
{
    /// Appends the capsules this system's static content stands on the world as. False when its
    /// content is not ready yet (a resource still resolving): nothing is appended, and physics
    /// asks again later.
    bool CollectStaticCapsules(Scene scene, List<StaticCapsule> outCapsules);
}

/// A skinned mesh's bone matrices this frame: BORROWED from whatever poses it, valid until that
/// system's next update. Previous is the frame before's (empty: reuse Current).
///
/// The Beef carried raw `Float4x4*` pointers and a separate BoneCount. ReadOnlyMemory carries its
/// own length, so the count is gone rather than kept beside a pointer it could disagree with, and
/// Memory rather than Span because this is an `out` a caller holds past the call.
public struct SkinningPalette
{
    public ReadOnlyMemory<Float4x4> Current;
    public ReadOnlyMemory<Float4x4> Previous;

    public readonly int BoneCount => Current.Length;
}

/// A system that poses skinned meshes (the animators), asked for a mesh's palette when it is drawn
/// rather than writing the palette into the mesh: a mesh whose animator goes, or stops naming it,
/// then draws static instead of reading the animator's freed matrices.
/// Scene.FindSkinningPalette asks every one.
public interface ISkinningPaletteSource
{
    /// A value that changes whenever the meshes this system poses change (one starts or stops
    /// being posed), so whatever keeps which meshes are skinned knows when to ask again.
    ulong PosedVersion { get; }

    /// The palette mesh is posed with now; false when this system does not pose it.
    bool SkinningPaletteOf(EntityHandle mesh, out SkinningPalette outPalette);
}

/// What a ray found on an entity's drawn surface (world space): the entity, where, and the corner
/// of the triangle it met nearest the hit (a vertex to snap to).
public struct SceneSurfaceHit
{
    public EntityHandle Entity;
    public float Distance;
    public Float3 Position;
    public Float3 Normal;
    public Float3 Vertex;

    public SceneSurfaceHit()
    {
        Entity = EntityHandle.Invalid;
        Normal = new Float3(0.0f, 1.0f, 0.0f);
    }
}

/// A system that can answer a ray against what it draws (render: its meshes' triangles), for one
/// that wants the visible surface rather than the solid one: the editor snapping a dragged entity
/// onto a vertex. Neither names the other's components; Scene.RaycastSurface asks every system
/// that answers.
public interface ISceneSurfaceQuery
{
    /// The closest hit along unit direction from origin within maxDistance, on the entities accept
    /// takes (null takes all). False on a miss.
    bool RaycastSurface(Scene scene, Float3 origin, Float3 direction, float maxDistance,
        Func<EntityHandle, bool>? accept, out SceneSurfaceHit outHit);
}

/// Networked state a component manager supplies itself, for what its reflection does not describe
/// (a script behaviour's properties, declared by the script). Replication sends the bytes it writes
/// for a networked entity, compares them with what each peer last had, and hands them back on
/// every peer; the bytes are the manager's own format. Replication lives above the scene and the
/// scene does not depend on it: a manager keeps its own networked state.
public interface IReplicatedStateSource
{
    /// Writes entity's networked state into outState (cleared first); false when it has none, and
    /// nothing is sent.
    bool WriteReplicatedState(EntityHandle entity, List<byte> outState);

    /// Applies state a peer wrote for entity.
    void ReadReplicatedState(EntityHandle entity, ReadOnlySpan<byte> state);
}

/// A system that knows how much of the world an entity takes up (render: its meshes; physics: its
/// colliders), for one that only wants the space: the editor framing a selection. Neither side
/// names the other's components; Scene.EntityWorldBounds merges every answer.
public interface ISceneEntityBounds
{
    /// The world space box this system's components on entity fill. False when it has nothing on
    /// the entity to measure, or what it has is not loaded yet.
    bool EntityBounds(Scene scene, EntityHandle entity, out AABB outBounds);
}

/// A component that holds RESOURCE REFERENCES, and knows how to bind them.
///
/// Loading a scene deliberately leaves a reference unbound: binding needs a manager over the
/// database the scene came from, which the loader has no business knowing about. The post load
/// pass walks the scene and calls this.
///
/// An interface rather than a free function found by lookup: a component with references says so,
/// and a component with none pays nothing.
public interface IComponentResources
{
    /// Binds every reference this component holds. IDEMPOTENT: re binding something already bound
    /// is a cache hit, and the pass runs whenever a manager arrives.
    void ResolveResources(ResourceManager manager);
}

/// Something that reacts to ONE stage of a scene's lifecycle.
///
/// Registered against a stage on a SceneRegistry. Order breaks ties within a stage, lower first:
/// the data driven replacement for the injection flow this supersedes.
public interface ISceneObserver
{
    int Order => 0;

    void OnComposing(Scene scene)
    {
    }

    void OnSystemsReady(Scene scene)
    {
    }

    void OnDestroying(Scene scene)
    {
    }
}

/// One observer's registration against one stage.
public struct SceneObserverEntry
{
    public ISceneObserver Observer;
    public SceneLifecycleStage Stage;

    public SceneObserverEntry(ISceneObserver observer, SceneLifecycleStage stage)
    {
        Observer = observer;
        Stage = stage;
    }
}
