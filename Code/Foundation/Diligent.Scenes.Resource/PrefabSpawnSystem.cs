using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Resource;

namespace Diligent.Scenes.Resource;

/// Spawns prefabs into its scene at runtime, by id or by reference: what a script's Spawn
/// reaches.
///
/// The scene knows nothing of content, so this is where the resource manager meets it. The
/// host that owns the manager wires a scene's system once it is composed; a scene with no
/// source spawns nothing and says so with an unassigned handle.
///
/// A prefab spawns from its loaded form (PrefabResource), bound through the manager: the
/// file is read once, when the prefab first loads, and a change to it reaches a spawn only
/// through a reload of that prefab (the editor reloads it when it is saved or changed on
/// disk, and evicts it when it is deleted). Two spawns of one prefab may therefore differ
/// across a reload.
///
/// One recipe for every runtime spawn, the network's included: open the loaded prefab's
/// payload, spawn it with the prefabs it nests resolved through the manager, place the root,
/// bind the subtree. The instance is recorded on the scene like any other, so a saved scene
/// restores it.
public class PrefabSpawnSystem : SceneSystem
{
    /// BORROWED: the scene outlives its systems.
    private Scene? m_scene;

    /// BORROWED from the host.
    private ResourceManager? m_resources;

    public bool HasSource => m_resources != null;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    /// The manager the prefabs load through and their subtrees' resources bind through; null
    /// spawns nothing. It needs the prefab factory (PrefabFactory) and a database holding the
    /// prefabs.
    public void SetSource(ResourceManager? resources) => m_resources = resources;

    /// Spawns the prefab unrotated, which is the common call.
    ///
    /// The Beef defaulted its rotation parameter to the identity quaternion; a C# optional
    /// parameter takes a compile time constant and a struct is not one, so the default is an
    /// overload rather than a parameter. The same split is on the reference taking Spawn below.
    [RequiresUnreferencedCode("A spawned component's entity references are remapped by "
        + "reflection; see PrefabEntityRefs.")]
    public EntityHandle Spawn(Guid prefab, Float3 position, EntityHandle parent = default) =>
        Spawn(prefab, position, Quaternion.Identity, parent);

    /// Spawns the prefab under <paramref name="parent"/>, its root placed at
    /// <paramref name="position"/> and <paramref name="rotation"/> in the parent's space. A
    /// prefab not loaded yet is loaded now, synchronously, so the spawn is never a frame late. An
    /// unassigned handle when the prefab is unknown, deleted, its payload unreadable, or there is
    /// no source.
    [RequiresUnreferencedCode("A spawned component's entity references are remapped by "
        + "reflection; see PrefabEntityRefs.")]
    public EntityHandle Spawn(Guid prefab, Float3 position, Quaternion rotation,
        EntityHandle parent = default) =>
        Place(SpawnInto(m_scene, m_resources, prefab, parent), position, rotation);

    /// The same unrotated.
    [RequiresUnreferencedCode("A spawned component's entity references are remapped by "
        + "reflection; see PrefabEntityRefs.")]
    public EntityHandle Spawn(Ref<PrefabResource> prefab, Float3 position,
        EntityHandle parent = default) =>
        Spawn(prefab, position, Quaternion.Identity, parent);

    /// Spawns the prefab a reference names, as Spawn by id does: from the prefab it is bound to,
    /// or, when it is not bound yet (or its load is still in flight), bound through the manager
    /// at once.
    [RequiresUnreferencedCode("A spawned component's entity references are remapped by "
        + "reflection; see PrefabEntityRefs.")]
    public EntityHandle Spawn(Ref<PrefabResource> prefab, Float3 position, Quaternion rotation,
        EntityHandle parent = default)
    {
        if ((m_scene == null) || (m_resources == null))
        {
            return EntityHandle.Invalid;
        }

        PrefabPayloads payloads = new PrefabPayloads(m_resources);
        PrefabResource? loaded = prefab.Get ?? payloads.Load(prefab.Id);
        return Place(SpawnInto(m_scene, m_resources, payloads, loaded, parent), position,
            rotation);
    }

    /// The recipe by id, as a function of what it needs, so a host without a scene system (the
    /// replicated spawn resolver) runs the same one. The prefab is bound through the manager
    /// when it is not yet, synchronously: a replicated spawn must produce its entity in the
    /// frame its message arrives, or the replication that follows names nothing. A prefab that
    /// does not load (unknown, deleted, evicted) is refused with the manager's warning.
    [RequiresUnreferencedCode("A spawned component's entity references are remapped by "
        + "reflection; see PrefabEntityRefs.")]
    public static EntityHandle SpawnInto(Scene? scene, ResourceManager? resources, Guid prefab,
        EntityHandle parent = default)
    {
        if ((scene == null) || (resources == null) || (prefab == Guid.Empty))
        {
            return EntityHandle.Invalid;
        }

        PrefabPayloads payloads = new PrefabPayloads(resources);
        return SpawnInto(scene, resources, payloads, payloads.Load(prefab), parent);
    }

    /// The recipe: <paramref name="prefab"/>'s payload spawned under <paramref name="parent"/>,
    /// the prefabs it nests resolved through <paramref name="payloads"/> (scoped to this spawn,
    /// so one nesting itself is refused), then the subtree's resources bound. Unassigned when
    /// <paramref name="prefab"/> is null or its payload unreadable.
    [RequiresUnreferencedCode("A spawned component's entity references are remapped by "
        + "reflection; see PrefabEntityRefs.")]
    public static EntityHandle SpawnInto(Scene? scene, ResourceManager? resources,
        PrefabPayloads? payloads, PrefabResource? prefab, EntityHandle parent = default)
    {
        if ((scene == null) || (resources == null) || (payloads == null) || (prefab == null))
        {
            return EntityHandle.Invalid;
        }

        // THE CALLER DISPOSES the stream; it stays open, for the nesting check, while it spawns.
        IStream? payload = payloads.Open(prefab);
        if (payload == null)
        {
            return EntityHandle.Invalid;
        }

        EntityHandle root;
        try
        {
            root = PrefabSpawn.Spawn(scene, payload, prefab.Id, parent, null, payloads.Resolver);
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }

        // The subtree names its resources by id and nothing has bound them yet.
        if (root.IsAssigned)
        {
            SceneResolve.ResolveEntityResources(scene, root, resources);
        }

        return root;
    }

    /// The spawned root at its place; unassigned stays unassigned.
    private EntityHandle Place(EntityHandle root, Float3 position, Quaternion rotation)
    {
        if (!root.IsAssigned || (m_scene == null))
        {
            return EntityHandle.Invalid;
        }

        Transform transform = m_scene.GetLocalTransform(root);
        transform.Position = position;
        transform.Rotation = rotation;
        m_scene.SetLocalTransform(root, transform);
        return root;
    }
}
