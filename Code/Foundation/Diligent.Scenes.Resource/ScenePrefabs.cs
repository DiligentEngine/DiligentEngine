using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Resource;

namespace Diligent.Scenes.Resource;

/// Respawning the prefab instances a load parked.
///
/// The scene serializer cannot do this itself: resolving a prefab means reaching a content
/// database, and a serializer that knew about one could not be used to transcode a stream
/// with nothing mounted. So a load parks descriptors and this pass, given a resolver,
/// turns them back into live instances.
public static class ScenePrefabs
{
    /// Hands back the payload for a prefab, or null when it cannot be reached. The CALLER
    /// owns what comes back; this pass disposes each stream once it has spawned from it,
    /// where the Beef deleted it.
    public delegate IStream? PayloadResolver(Guid prefabId);

    /// Respawns every parked descriptor from the prefabs <paramref name="resources"/> has
    /// loaded, binding each one the first time it is placed: a level placing one prefab fifty
    /// times reads it once, and a prefab edited and reloaded places as it now is. What a running
    /// game's scene loads use; the editor's authoring reads its sources instead.
    [RequiresUnreferencedCode("Respawning applies an instance's overrides, which remaps entity "
        + "references by reflection; see PrefabEntityRefs.")]
    public static void ResolveScenePrefabs(Scene scene, ResourceManager resources) =>
        ResolveScenePrefabs(scene, new PrefabPayloads(resources).Resolver);

    /// Respawns every parked descriptor, applying its deltas.
    [RequiresUnreferencedCode("Respawning applies an instance's overrides, which remaps entity "
        + "references by reflection; see PrefabEntityRefs.")]
    public static void ResolveScenePrefabs(Scene scene, PayloadResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(scene);

        List<PendingPrefabInstance> pending = [];
        scene.TakePendingPrefabInstances(pending);

        List<(Guid Entity, Guid NextSibling)> order = [];

        foreach (PendingPrefabInstance descriptor in pending)
        {
            // A NESTED record does not spawn on its own: its owner's spawn consumes it, so
            // that the owner's customisation is applied first and becomes its baseline.
            if (descriptor.OwnerRootEntityId != Guid.Empty)
            {
                continue;
            }

            // This instance's own nested records, handed to the spawn so the owner's
            // customisation and the scene's are layered in the right order.
            List<PendingPrefabInstance> sceneDeltas = [];
            foreach (PendingPrefabInstance candidate in pending)
            {
                if ((candidate.OwnerRootEntityId != Guid.Empty)
                    && (candidate.OwnerRootEntityId == descriptor.RootLiveId))
                {
                    sceneDeltas.Add(candidate);
                }
            }

            EntityHandle root = Respawn(scene, descriptor, resolver, sceneDeltas);
            if (!root.IsAssigned)
            {
                continue;
            }

            order.Add((scene.GetEntityId(root), descriptor.NextSiblingId));
        }

        RestoreSiblingOrder(scene, order);
        SpawnOrphanedNested(scene, pending, resolver);
    }

    /// A nested record whose OWNER never came back.
    ///
    /// Its owner's record may have vanished, or its owner's template may no longer contain
    /// it. Either way the entities would otherwise be silently lost, so it spawns standalone
    /// and becomes a plain top level instance: a demoted instance is recoverable, a deleted
    /// one is not.
    [RequiresUnreferencedCode("Respawning applies an instance's overrides, which remaps entity "
        + "references by reflection; see PrefabEntityRefs.")]
    private static void SpawnOrphanedNested(Scene scene, List<PendingPrefabInstance> pending,
        PayloadResolver? resolver)
    {
        List<(Guid Entity, Guid NextSibling)> order = [];

        foreach (PendingPrefabInstance descriptor in pending)
        {
            if (descriptor.OwnerRootEntityId == Guid.Empty)
            {
                continue;
            }

            // Its owner's spawn already consumed it.
            if (scene.FindEntity(descriptor.RootLiveId).IsAssigned)
            {
                continue;
            }

            EntityHandle root = Respawn(scene, descriptor, resolver, null);
            if (!root.IsAssigned)
            {
                continue;
            }

            GlobalLogger.Log(LogLevel.Warning,
                $"ScenePrefabs: a nested instance's owner did not come back, so it was spawned standalone");
            order.Add((scene.GetEntityId(root), descriptor.NextSiblingId));
        }

        RestoreSiblingOrder(scene, order);
    }

    [RequiresUnreferencedCode("Respawning applies an instance's overrides, which remaps entity "
        + "references by reflection; see PrefabEntityRefs.")]
    private static EntityHandle Respawn(Scene scene, PendingPrefabInstance descriptor,
        PayloadResolver? resolver, List<PendingPrefabInstance>? sceneDeltas)
    {
        IStream? payload = resolver?.Invoke(descriptor.PrefabId);
        if (payload == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"ScenePrefabs: an instance was skipped, the payload for its prefab did not resolve");
            return EntityHandle.Invalid;
        }

        try
        {
            // The SAVED member guids are handed back to the spawn, so an instance keeps its
            // identity across a load: everything else in the scene that named one of its
            // members still resolves.
            Dictionary<Guid, Guid> preassigned = [];
            for (int i = 0;
                (i < descriptor.SourceIds.Count) && (i < descriptor.LiveIds.Count); i++)
            {
                preassigned[descriptor.SourceIds[i]] = descriptor.LiveIds[i];
            }

            EntityHandle parent = (descriptor.ParentEntityId != Guid.Empty)
                ? scene.FindEntity(descriptor.ParentEntityId)
                : EntityHandle.Invalid;

            EntityHandle root = PrefabSpawn.Spawn(scene, payload, descriptor.PrefabId, parent,
                preassigned, resolver, sceneDeltas);
            if (!root.IsAssigned)
            {
                return EntityHandle.Invalid;
            }

            scene.SetLocalTransform(root, descriptor.RootTransform);

            PrefabInstanceState? state =
                scene.FindPrefabInstanceByRoot(scene.GetEntityId(root));
            PrefabDeltas.Apply(scene, state, descriptor);
            return root;
        }
        finally
        {
            // Where the Beef deleted the stream: a payload stream may be holding its prefab
            // open, and this is what says the spawn has finished with it.
            (payload as IDisposable)?.Dispose();
        }
    }

    /// Puts the respawned instances back where they were in their parents' lists.
    ///
    /// A spawn APPENDS, so an instance that was not last comes back at the end. Each fix
    /// moves an entity immediately before the sibling that followed it at capture. A target
    /// that is itself still moving settles over several passes, since a chain has to anchor
    /// on something that does not move; a parent mismatch is skipped, because restoring an
    /// ORDER must never reparent.
    public static void RestoreSiblingOrder(Scene scene,
        List<(Guid Entity, Guid NextSibling)> fixes)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(fixes);

        for (int pass = 0; pass <= fixes.Count; pass++)
        {
            bool changed = false;
            foreach ((Guid entityId, Guid nextSiblingId) in fixes)
            {
                if (nextSiblingId == Guid.Empty)
                {
                    continue;
                }

                EntityHandle entity = scene.FindEntity(entityId);
                EntityHandle sibling = scene.FindEntity(nextSiblingId);
                if (!entity.IsAssigned || !sibling.IsAssigned)
                {
                    continue;
                }

                if (scene.GetParent(entity) != scene.GetParent(sibling))
                {
                    continue;
                }

                if (scene.GetNextSibling(entity) == sibling)
                {
                    continue;
                }

                scene.MoveBefore(entity, sibling);
                changed = true;
            }

            if (!changed)
            {
                break;
            }
        }
    }
}
