using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;

namespace Diligent.Scenes.Resource;

/// Putting an instance back to its template, and carrying a template edit out to every
/// instance of it.
///
/// Both work the same way, because they are the same operation with different inputs: tear
/// the instance down, spawn it again from the template, and put back exactly as much as
/// should survive. A revert puts back nothing but the placement; a rebuild puts back the
/// overrides too.
///
/// Neither touches an instance's guids. The members are respawned under their SAVED ids, so
/// anything elsewhere in the scene that named one still resolves afterwards.
public static class PrefabRebuild
{
    /// A plain entity a user parented under an instance member.
    ///
    /// It is not part of the template and must survive the rebuild, but destroying a member
    /// destroys its whole subtree. So it is detached first, keeping its place in the world,
    /// and re-attached after.
    private readonly record struct RescuedChild(Guid Child, Guid ParentLiveId);

    /// Drops every override on one instance: it becomes its template again, where it is.
    ///
    /// Its placement and its position among its siblings are kept, because those are
    /// properties of where the instance was PUT rather than of what it was changed into.
    [RequiresUnreferencedCode("Respawning remaps a component's entity references by "
        + "reflection; see PrefabEntityRefs.")]
    public static bool Revert(Scene scene, Guid rootEntityId, ReadOnlySpan<byte> payload,
        ScenePrefabs.PayloadResolver? resolver = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        PrefabInstanceState? state = scene.FindPrefabInstanceByRoot(rootEntityId);
        if (state == null)
        {
            return false;
        }

        EntityHandle root = scene.FindEntity(rootEntityId);
        if (!root.IsAssigned)
        {
            return false;
        }

        Guid prefabId = state.PrefabId;
        EntityHandle parentHandle = scene.GetParent(root);
        Guid parentId = parentHandle.IsAssigned ? scene.GetEntityId(parentHandle) : Guid.Empty;
        Transform placement = scene.GetLocalTransform(root);
        EntityHandle nextSibling = scene.GetNextSibling(root);
        Guid nextSiblingId =
            nextSibling.IsAssigned ? scene.GetEntityId(nextSibling) : Guid.Empty;

        Dictionary<Guid, Guid> preassigned = [];
        for (int i = 0; i < state.SourceIds.Count; i++)
        {
            preassigned[state.SourceIds[i]] = state.LiveIds[i];
        }

        // A contained instance reverts WITH its owner: it keeps its member guids, so
        // cross references stay valid, but none of its deltas, and the owner template's
        // placement wins. Reverting is asking for the template back, all the way down.
        List<PendingPrefabInstance> subs = [];
        StripContained(scene, root, subs, false);

        List<RescuedChild> rescued = [];
        DetachUserChildren(scene, state.LiveIds, rescued);
        TearDown(scene, state.LiveIds, rootEntityId);

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        _ = stream.Write(payload);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        EntityHandle parent = (parentId != Guid.Empty)
            ? scene.FindEntity(parentId)
            : EntityHandle.Invalid;
        EntityHandle spawned =
            PrefabSpawn.Spawn(scene, stream, prefabId, parent, preassigned, resolver, subs);
        if (!spawned.IsAssigned)
        {
            return false;
        }

        scene.SetLocalTransform(spawned, placement);
        ReattachUserChildren(scene, rescued, spawned);

        List<(Guid Entity, Guid NextSibling)> order =
            [(scene.GetEntityId(spawned), nextSiblingId)];
        ScenePrefabs.RestoreSiblingOrder(scene, order);
        return true;
    }

    /// Carries an edited template out to every instance of it, returning how many rebuilt.
    ///
    /// Each instance's overrides are captured BEFORE anything is destroyed, so a failure
    /// part way through cannot leave one stripped of what the user changed.
    [RequiresUnreferencedCode("Respawning remaps a component's entity references by "
        + "reflection; see PrefabEntityRefs.")]
    public static uint Rebuild(Scene scene, Guid prefabId, ReadOnlySpan<byte> payload,
        ScenePrefabs.PayloadResolver? resolver = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        // The snapshot phase. Nothing is torn down until every affected instance has been
        // described, because a teardown destroys the state the description comes from.
        List<PendingPrefabInstance> deltas = [];
        List<List<RescuedChild>> rescuedPerInstance = [];
        List<List<PendingPrefabInstance>> subsPerInstance = [];
        List<Guid> roots = [];

        scene.ForEachPrefabInstance(state =>
        {
            // A nested instance rebuilds with its owner rather than on its own.
            if (state.OwnerRootEntityId != Guid.Empty)
            {
                return;
            }

            bool affected = state.PrefabId == prefabId;
            if (!affected)
            {
                foreach (Guid referenced in state.ReferencedPrefabIds)
                {
                    if (referenced == prefabId)
                    {
                        affected = true;
                        break;
                    }
                }
            }

            if (!affected)
            {
                return;
            }

            if (!scene.FindEntity(state.RootEntityId).IsAssigned)
            {
                return;
            }

            roots.Add(state.RootEntityId);
            deltas.Add(PrefabDeltas.Compute(scene, state));

            // A contained instance rebuilds with its owner, keeping its guids and its own
            // deltas so nothing anybody changed about it is lost to the outer edit.
            List<PendingPrefabInstance> subs = [];
            StripContained(scene, scene.FindEntity(state.RootEntityId), subs, true);
            subsPerInstance.Add(subs);

            List<RescuedChild> rescued = [];
            DetachUserChildren(scene, state.LiveIds, rescued);
            rescuedPerInstance.Add(rescued);
        });

        uint rebuilt = 0;
        List<(Guid Entity, Guid NextSibling)> order = [];

        for (int i = 0; i < deltas.Count; i++)
        {
            PendingPrefabInstance delta = deltas[i];
            TearDown(scene, delta.LiveIds, roots[i]);

            // The changed bytes when this IS the edited prefab, otherwise its own template
            // through the resolver: an instance can be affected by referencing it.
            Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
            if (delta.PrefabId == prefabId)
            {
                _ = stream.Write(payload);
            }
            else
            {
                IStream? own = resolver?.Invoke(delta.PrefabId);
                if (own == null)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"PrefabRebuild: an instance referencing the changed prefab could not rebuild, its own template did not resolve");
                    continue;
                }

                try
                {
                    byte[] bytes = new byte[own.Size()];
                    if (bytes.Length != 0)
                    {
                        _ = own.Read(bytes);
                    }

                    _ = stream.Write(bytes);
                }
                finally
                {
                    (own as IDisposable)?.Dispose();
                }
            }

            _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

            Dictionary<Guid, Guid> preassigned = [];
            for (int m = 0; (m < delta.SourceIds.Count) && (m < delta.LiveIds.Count); m++)
            {
                preassigned[delta.SourceIds[m]] = delta.LiveIds[m];
            }

            EntityHandle parent = (delta.ParentEntityId != Guid.Empty)
                ? scene.FindEntity(delta.ParentEntityId)
                : EntityHandle.Invalid;

            EntityHandle root = PrefabSpawn.Spawn(scene, stream, delta.PrefabId, parent,
                preassigned, resolver, subsPerInstance[i]);
            if (!root.IsAssigned)
            {
                continue;
            }

            order.Add((scene.GetEntityId(root), delta.NextSiblingId));
            scene.SetLocalTransform(root, delta.RootTransform);

            // The overrides go back on: a template edit changes what the user did NOT
            // customise, and leaves what they did.
            PrefabInstanceState? state =
                scene.FindPrefabInstanceByRoot(scene.GetEntityId(root));
            PrefabDeltas.Apply(scene, state, delta);

            ReattachUserChildren(scene, rescuedPerInstance[i], root);
            rebuilt++;
        }

        ScenePrefabs.RestoreSiblingOrder(scene, order);
        return rebuilt;
    }

    /// Detaches the plain entities parented under an instance's members, keeping each where
    /// it is in the world so re-attaching does not move it.
    private static void DetachUserChildren(Scene scene, List<Guid> memberIds,
        List<RescuedChild> outRescued)
    {
        HashSet<Guid> members = [];
        foreach (Guid live in memberIds)
        {
            _ = members.Add(live);
        }

        foreach (Guid live in memberIds)
        {
            EntityHandle member = scene.FindEntity(live);
            if (!member.IsAssigned)
            {
                continue;
            }

            List<EntityHandle> children = [];
            EntityHandle child = scene.GetFirstChild(member);
            while (child.IsAssigned)
            {
                children.Add(child);
                child = scene.GetNextSibling(child);
            }

            foreach (EntityHandle candidate in children)
            {
                Guid childId = scene.GetEntityId(candidate);
                if (members.Contains(childId))
                {
                    continue; // a member of the instance, which the respawn brings back
                }

                outRescued.Add(new RescuedChild(childId, live));
                scene.SetParent(candidate, EntityHandle.Invalid, true);
            }
        }
    }

    /// Re-attaches them. The member guid survived the respawn, so a plain lookup finds the
    /// new parent. A member the template no longer HAS falls back to the instance root, so
    /// the child stays with the instance rather than being orphaned at the scene root.
    private static void ReattachUserChildren(Scene scene, List<RescuedChild> rescued,
        EntityHandle root)
    {
        foreach (RescuedChild rescue in rescued)
        {
            EntityHandle child = scene.FindEntity(rescue.Child);
            if (!child.IsAssigned)
            {
                continue;
            }

            EntityHandle member = scene.FindEntity(rescue.ParentLiveId);
            scene.SetParent(child, member.IsAssigned ? member : root, true);
        }
    }

    private static void TearDown(Scene scene, List<Guid> memberIds, Guid rootEntityId)
    {
        foreach (Guid live in memberIds)
        {
            EntityHandle entity = scene.FindEntity(live);
            if (entity.IsAssigned)
            {
                scene.DestroyEntity(entity);
            }
        }

        scene.RemovePrefabInstance(rootEntityId);
    }

    /// Takes the instances contained in <paramref name="root"/>'s subtree out of the scene,
    /// describing each so the respawn can put it back.
    ///
    /// <paramref name="keepDeltas"/> says whether what somebody changed about a contained
    /// instance survives. A rebuild keeps it, because an edit to the outer template should not
    /// discard work on the inner one. A revert drops it, because reverting is asking for the
    /// template back all the way down; the member guids are still kept, so cross references
    /// stay valid.
    private static void StripContained(Scene scene, EntityHandle root,
        List<PendingPrefabInstance> outSubs, bool keepDeltas)
    {
        if (!root.IsAssigned)
        {
            return;
        }

        List<PrefabInstanceState> contained = [];
        HashSet<Guid> members = [];
        PrefabNesting.CollectContained(scene, root, contained, members);

        List<Guid> subRoots = [];
        foreach (PrefabInstanceState nested in contained)
        {
            PendingPrefabInstance record;
            if (keepDeltas)
            {
                record = PrefabDeltas.Compute(scene, nested);
            }
            else
            {
                record = new PendingPrefabInstance
                {
                    PrefabId = nested.PrefabId,

                    // The owner template's placement wins, since the scene is asking for the
                    // template back rather than for where this one happened to sit.
                    ApplyPlacement = false,
                };
                record.SourceIds.AddRange(nested.SourceIds);
                record.LiveIds.AddRange(nested.LiveIds);
            }

            record.RootLiveId = nested.RootEntityId;
            record.NestedRootSourceId = (nested.NestedRootSourceId != Guid.Empty)
                ? nested.NestedRootSourceId
                : nested.RootEntityId;
            outSubs.Add(record);
            subRoots.Add(nested.RootEntityId);

            foreach (Guid live in nested.LiveIds)
            {
                EntityHandle entity = scene.FindEntity(live);
                if (entity.IsAssigned)
                {
                    scene.DestroyEntity(entity);
                }
            }
        }

        foreach (Guid subRoot in subRoots)
        {
            scene.RemovePrefabInstance(subRoot);
        }
    }
}
