using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// Instantiating a prefab payload into a scene.
///
/// The members get FRESH guids, or preassigned ones when a load is restoring an instance
/// that already existed, and the instance records the map from the template's source ids
/// to them, plus a baseline of everything as it stood at spawn. That baseline is what
/// makes an override derivable later, so it has to be captured here and nowhere else.
///
/// The private helpers take the concrete Serializer rather than the Beef's ISerializer: the
/// reader hands one out, nothing else calls them, and the analyzer is right that an interface
/// nobody needs here is an interface dispatch per field.
public static class PrefabSpawn
{
    /// Spawns <paramref name="payload"/> under <paramref name="parent"/>, returning the
    /// instance's root.
    ///
    /// <paramref name="preassigned"/> maps a source id to the live guid it must take, which is
    /// how a load restores an instance whose members are already named by the rest of the save. A
    /// source with no entry, or one whose guid is taken, gets a fresh id.
    ///
    /// <paramref name="resolver"/> reaches the payloads of the prefabs this one NESTS. Without
    /// one the nested records are skipped and only the outer subtree spawns, which is the right
    /// answer for a caller that has no database rather than a reason to fail.
    ///
    /// <paramref name="sceneDeltas"/> are the scene's own records for those nested instances,
    /// layered over the owner's customisation of them. <paramref name="spawnNested"/> false stops
    /// the walk at this level, which is how a nested spawn avoids recursing into itself.
    ///
    /// <paramref name="instanceId"/> is the instance's id when <paramref name="preassigned"/> does
    /// not hold its root's (a scene record written without its members): the root takes it and
    /// each member the id its source id names within it, the same on every load.
    public static EntityHandle Spawn(Scene scene, IStream payload, Guid prefabId,
        EntityHandle parent = default, Dictionary<Guid, Guid>? preassigned = null,
        ScenePrefabs.PayloadResolver? resolver = null,
        List<PendingPrefabInstance>? sceneDeltas = null, bool spawnNested = true,
        Guid instanceId = default)
    {
        ArgumentNullException.ThrowIfNull(scene);

        SceneStreamReader reader = new SceneStreamReader();
        if (!reader.Open(payload).TryGetValue(out Serializer? ar))
        {
            return EntityHandle.Invalid;
        }

        bool text = reader.Encoding == SceneStreamEncoding.Text;

        if (SceneStreamFormat.ReadHeader(ar).IsError)
        {
            return EntityHandle.Invalid;
        }

        string name = string.Empty;
        Serialize(ar, "name", ref name);

        PrefabInstanceState state = new PrefabInstanceState { PrefabId = prefabId };

        Dictionary<Guid, Guid> liveBySource = [];
        List<Guid> sourceParents = [];

        EntityHandle firstRoot =
            ReadEntities(ar, scene, state, liveBySource, sourceParents, preassigned, instanceId);
        if (!ar.IsPayloadOk || !firstRoot.IsAssigned)
        {
            return EntityHandle.Invalid;
        }

        if (!Relink(scene, state, sourceParents, liveBySource, firstRoot, parent))
        {
            return EntityHandle.Invalid;
        }

        ReadComponents(ar, scene, state, liveBySource, text);
        if (!ar.IsPayloadOk)
        {
            return EntityHandle.Invalid;
        }

        Guid rootGuid = scene.GetEntityId(firstRoot);
        state.RootEntityId = rootGuid;
        state.ReferencedPrefabIds.Add(prefabId);
        scene.AddPrefabInstance(state);

        if (spawnNested)
        {
            SpawnNested(ar, scene, firstRoot, rootGuid, liveBySource, text, resolver, sceneDeltas,
                state);
        }

        return firstRoot;
    }

    /// The payload's trailing section: an empty settings block, the mode tag, then the
    /// records for the instances this prefab CONTAINS.
    ///
    /// Anything else is not the current payload shape. The outer subtree is already live by
    /// then, so the nested instances are skipped loudly rather than the whole spawn failing.
    private static void SpawnNested(Serializer ar, Scene scene, EntityHandle firstRoot,
        Guid rootGuid, Dictionary<Guid, Guid> liveBySource, bool text,
        ScenePrefabs.PayloadResolver? resolver, List<PendingPrefabInstance>? sceneDeltas,
        PrefabInstanceState ownerState)
    {
        uint settingsCount = 0;
        ar.Key("systemSettings");
        ar.BeginArray(ref settingsCount);
        ar.EndArray();

        byte sectionMode = 0;
        SerializeValue(ar, "prefabMode", ref sectionMode);

        if (!ar.IsPayloadOk || (settingsCount != 0)
            || (sectionMode != SceneStreamFormat.PrefabWireReferenced))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"PrefabSpawn: the payload's nested section is not in the current format, nested instances skipped. Re-save the prefab.");
            return;
        }

        List<PendingPrefabInstance> records = [];

        uint recordCount = 0;
        ar.Key("prefabInstances");
        ar.BeginArray(ref recordCount);
        for (uint i = 0; (i < recordCount) && ar.IsPayloadOk; i++)
        {
            PendingPrefabInstance record = new PendingPrefabInstance();
            PrefabRecordSerializer.Read(ar, scene, record, text);
            records.Add(record);
        }

        ar.EndArray();
        if (!ar.IsPayloadOk || (records.Count == 0))
        {
            return;
        }

        // The owner's namespace to live guids: this payload's own entities first, then each
        // spawned record's members as they arrive. Records are written in registration
        // order, so a parent is always mapped before whatever names it.
        Dictionary<Guid, Guid> ownerNamespace = new Dictionary<Guid, Guid>(liveBySource);

        List<(Guid Entity, Guid NextSibling)> order = [];

        foreach (PendingPrefabInstance record in records)
        {
            // The owner RECORDS which prefabs its payload consumed, so editing one of them
            // rebuilds this instance and the nested one comes back from the new template.
            // Without it an edit to an inner prefab would reach a top level instance of it
            // and silently miss every nested one.
            if (!ownerState.ReferencedPrefabIds.Contains(record.PrefabId))
            {
                ownerState.ReferencedPrefabIds.Add(record.PrefabId);
            }

            EntityHandle childRoot = SpawnOneNested(scene, firstRoot, rootGuid, record,
                ownerNamespace, resolver, sceneDeltas);
            if (!childRoot.IsAssigned)
            {
                continue;
            }

            order.Add((scene.GetEntityId(childRoot), record.NextSiblingId));
        }

        ScenePrefabs.RestoreSiblingOrder(scene, order);
    }

    private static EntityHandle SpawnOneNested(Scene scene, EntityHandle firstRoot, Guid rootGuid,
        PendingPrefabInstance record, Dictionary<Guid, Guid> ownerNamespace,
        ScenePrefabs.PayloadResolver? resolver, List<PendingPrefabInstance>? sceneDeltas)
    {
        IStream? childPayload = resolver?.Invoke(record.PrefabId);
        if (childPayload == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"PrefabSpawn: a nested record was skipped, its payload did not resolve");
            return EntityHandle.Invalid;
        }

        try
        {
            // The SCENE's own record for this nested instance, matched on the identity it has in
            // the owner's namespace.
            PendingPrefabInstance? sceneRecord = null;
            if (sceneDeltas != null)
            {
                foreach (PendingPrefabInstance candidate in sceneDeltas)
                {
                    if ((candidate != null) && (candidate.NestedRootSourceId == record.RootLiveId))
                    {
                        sceneRecord = candidate;
                        break;
                    }
                }
            }

            Dictionary<Guid, Guid> childPreassigned = [];
            if (sceneRecord != null)
            {
                for (int i = 0;
                    (i < sceneRecord.SourceIds.Count) && (i < sceneRecord.LiveIds.Count); i++)
                {
                    childPreassigned[sceneRecord.SourceIds[i]] = sceneRecord.LiveIds[i];
                }
            }

            EntityHandle recordParent = firstRoot;
            if (ownerNamespace.TryGetValue(record.ParentEntityId, out Guid liveParent))
            {
                EntityHandle resolved = scene.FindEntity(liveParent);
                if (resolved.IsAssigned)
                {
                    recordParent = resolved;
                }
            }

            // Not nested itself: this walk goes one level at a time, through the records, so a
            // prefab that names itself cannot spin.
            // Its id within its owner, so a nested instance's members hold their ids as the
            // owner's do.
            EntityHandle child = Spawn(scene, childPayload, record.PrefabId, recordParent,
                childPreassigned, null, null, false, GuidGeneration.FromName(rootGuid, record.RootLiveId));
            if (!child.IsAssigned)
            {
                return EntityHandle.Invalid;
            }

            Guid childRootGuid = scene.GetEntityId(child);
            PrefabInstanceState? childState = scene.FindPrefabInstanceByRoot(childRootGuid);
            if (childState == null)
            {
                return EntityHandle.Invalid;
            }

            childState.OwnerRootEntityId = rootGuid;
            childState.NestedRootSourceId = record.RootLiveId;

            foreach (Guid member in childState.LiveIds)
            {
                ownerNamespace[member] = member;
            }

            // The owner's customisation goes on FIRST and then becomes the baseline, so a scene
            // save records only what the scene changed and an edit to the owner template still
            // reaches this instance.
            scene.SetLocalTransform(child, record.RootTransform);
            PrefabDeltas.Apply(scene, childState, record);
            PrefabNesting.RecaptureBaselines(scene, childState);

            if (sceneRecord != null)
            {
                // A placement the scene never moved takes the owner template's, so moving a
                // nested part in the outer prefab reaches every placement of it.
                if (sceneRecord.ApplyPlacement)
                {
                    if (sceneRecord.ParentEntityId != Guid.Empty)
                    {
                        EntityHandle sceneParent = scene.FindEntity(sceneRecord.ParentEntityId);
                        if (sceneParent.IsAssigned)
                        {
                            scene.SetParent(child, sceneParent);
                        }
                    }

                    scene.SetLocalTransform(child, sceneRecord.RootTransform);
                }

                PrefabDeltas.Apply(scene, childState, sceneRecord);
            }

            return child;
        }
        finally
        {
            // Where the Beef deleted the stream the resolver handed it. A payload stream may be
            // holding a prefab open (PrefabPayloads counts the open chain to refuse a prefab that
            // nests itself), and this is what tells it the spawn has finished.
            (childPayload as IDisposable)?.Dispose();
        }
    }

    private static EntityHandle ReadEntities(Serializer ar, Scene scene,
        PrefabInstanceState state, Dictionary<Guid, Guid> liveBySource, List<Guid> sourceParents,
        Dictionary<Guid, Guid>? preassigned, Guid instanceId)
    {
        uint entityCount = 0;
        ar.Key("entities");
        ar.BeginArray(ref entityCount);

        List<EntityRecord> records = new List<EntityRecord>((int)entityCount);
        for (uint i = 0; i < entityCount; i++)
        {
            EntityRecord record = new EntityRecord { Name = string.Empty, Transform = new Transform() };
            SerializeValue(ar, "id", ref record.SourceId);
            Serialize(ar, "name", ref record.Name);
            SerializeValue(ar, "active", ref record.Active);
            SerializeValue(ar, "parent", ref record.SourceParent);
            SceneStreamFormat.SerializeTransform(ar, ref record.Transform);
            records.Add(record);
        }

        ar.EndArray();

        // The instance's own id: the root's saved one, else the one the caller names. A member with
        // no saved id takes the id its source id names within it, so the same instance gives its
        // members the same ids on every load, saved or not. With neither, the spawn is a new
        // instance and every id is fresh.
        Guid instance = Guid.Empty;
        foreach (EntityRecord record in records)
        {
            if (record.SourceParent == Guid.Empty)
            {
                instance = ((preassigned != null) && preassigned.TryGetValue(record.SourceId, out Guid saved))
                    ? saved
                    : instanceId;
                break;
            }
        }

        EntityHandle firstRoot = EntityHandle.Invalid;
        foreach (EntityRecord record in records)
        {
            bool isRoot = (record.SourceParent == Guid.Empty) && !firstRoot.IsAssigned;
            Guid wanted = Guid.Empty;
            if ((preassigned != null) && preassigned.TryGetValue(record.SourceId, out Guid saved))
            {
                wanted = saved;
            }
            else if (instance != Guid.Empty)
            {
                wanted = isRoot ? instance : GuidGeneration.FromName(instance, record.SourceId);
            }

            // A fresh id otherwise, or when the wanted one is taken: the template's own guid
            // belongs to the template, and two instances sharing it would be one entity as far as
            // every map is concerned.
            EntityHandle live = ((wanted != Guid.Empty) && !scene.FindEntity(wanted).IsAssigned)
                ? scene.CreateEntity(wanted, record.Name)
                : scene.CreateEntity(record.Name);

            scene.SetActive(live, record.Active != 0);
            scene.SetLocalTransform(live, record.Transform);

            Guid liveId = scene.GetEntityId(live);
            liveBySource[record.SourceId] = liveId;
            state.SourceIds.Add(record.SourceId);
            state.LiveIds.Add(liveId);
            state.BaselineTransforms.Add(record.Transform);
            sourceParents.Add(record.SourceParent);

            if (isRoot)
            {
                firstRoot = live;
            }
        }

        return firstRoot;
    }

    private struct EntityRecord
    {
        public Guid SourceId;
        public string Name;
        public byte Active;
        public Guid SourceParent;
        public Transform Transform;
    }

    /// Payload internal parents route through the map; the instance ROOT goes under the
    /// requested parent.
    ///
    /// A prefab is SINGLE rooted, and capture, apply and revert all walk one root's
    /// subtree. A payload carrying more than one is not the current format and is REFUSED
    /// rather than normalised: quietly parenting the extras under the first invents a
    /// hierarchy nobody authored, and the deltas keyed on it would then describe a shape
    /// the template never had.
    private static bool Relink(Scene scene, PrefabInstanceState state, List<Guid> sourceParents,
        Dictionary<Guid, Guid> liveBySource, EntityHandle firstRoot, EntityHandle parent)
    {
        for (int i = 0; i < state.SourceIds.Count; i++)
        {
            EntityHandle child = scene.FindEntity(state.LiveIds[i]);
            if (!child.IsAssigned)
            {
                continue;
            }

            if (sourceParents[i] == Guid.Empty)
            {
                if (child != firstRoot)
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"PrefabSpawn: the payload has more than one root, which is not the current single root format. Re-save the prefab.");
                    return false;
                }

                if (parent.IsAssigned)
                {
                    scene.SetParent(child, parent);
                }

                continue;
            }

            if (liveBySource.TryGetValue(sourceParents[i], out Guid liveParent))
            {
                EntityHandle resolved = scene.FindEntity(liveParent);
                if (resolved.IsAssigned)
                {
                    scene.SetParent(child, resolved);
                }
            }
        }

        return true;
    }

    private static void ReadComponents(Serializer ar, Scene scene, PrefabInstanceState state,
        Dictionary<Guid, Guid> liveBySource, bool text)
    {
        uint componentCount = 0;
        ar.Key("components");
        ar.BeginArray(ref componentCount);

        for (uint i = 0; i < componentCount; i++)
        {
            if (text)
            {
                ar.BeginObject();
            }

            Guid sourceOwner = default;
            string typeId = string.Empty;
            SerializeValue(ar, "owner", ref sourceOwner);
            Serialize(ar, "type", ref typeId);

            EntityHandle owner = EntityHandle.Invalid;
            if (liveBySource.TryGetValue(sourceOwner, out Guid liveId))
            {
                owner = scene.FindEntity(liveId);
            }

            ComponentManagerBase? manager = scene.FindManagerBySerializationId(typeId);

            if (text)
            {
                if (owner.IsAssigned && (manager != null))
                {
                    ar.Key("data");
                    ar.BeginObject();
                    manager.ReadComponent(ar, owner);
                    ar.EndObject();
                    CaptureBaseline(state, manager, owner, sourceOwner, liveBySource);
                }
                else
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"PrefabSpawn: a component record of type '{typeId}' was skipped, having no owner or no manager");
                }

                ar.EndObject();
                continue;
            }

            List<byte> blob = [];
            SceneSerializer.SerializeBlob(ar, "data", blob);

            if (!owner.IsAssigned || (manager == null))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"PrefabSpawn: a component record of type '{typeId}' was skipped, having no owner or no manager");
                continue;
            }

            SceneStreamFormat.ComponentFromBlob(manager, owner, blob);
            CaptureBaseline(state, manager, owner, sourceOwner, liveBySource);
        }

        ar.EndArray();
    }

    /// Remaps the component's own entity references, then records what it now holds.
    ///
    /// In that order, so the baseline reflects the REMAPPED value. Capturing first would
    /// make the remap itself read as an override on every instance, and every save would
    /// then write a difference that spawning had introduced.
    ///
    /// The baseline is RE-SERIALIZED from the live component rather than kept as the
    /// payload's bytes: a data version bump changes the bytes for identical state, and the
    /// difference would show up as a phantom override on every instance ever placed.
    private static void CaptureBaseline(PrefabInstanceState state,
        ComponentManagerBase manager, EntityHandle owner, Guid sourceOwner,
        Dictionary<Guid, Guid> liveBySource)
    {
        PrefabEntityRefs.Remap(manager, owner, liveBySource);

        PrefabComponentBaseline baseline = new PrefabComponentBaseline
        {
            SourceEntity = sourceOwner,
            TypeId = manager.SerializationTypeId,
        };
        SceneStreamFormat.ComponentToBlob(manager, owner, baseline.Blob);
        state.ComponentBaselines.Add(baseline);
    }
}
