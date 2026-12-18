using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// Whole scene serialization, in ONE bidirectional pass.
///
/// Read and write are the same function because a format described twice is a format that
/// drifts: the sections, their order and their keys are stated once, and the mode decides
/// which way the data moves.
///
/// Entities persist by GUID. Parent links and component owners are stored as guids and
/// relinked once every entity exists, so a stream carries no pool indices and nothing
/// depends on the order slots happened to be allocated in.
///
/// Components are serialized BY THEIR OWNING MANAGER, which is the only thing that knows
/// the concrete type, and routed back on load by a stable string id. A record whose
/// manager is absent is kept verbatim rather than dropped.
public static class SceneSerializer
{
    /// A count larger than this is a misparse rather than a record, and believing it would
    /// allocate whatever number happened to be in the stream.
    private const uint MaxRecordEntries = 1 << 20;

    /// Runs the whole stream.
    ///
    /// <paramref name="includeSettings"/> is false for a prefab payload: a prefab is a subtree
    /// template rather than a world, and spawning has to be able to walk PAST the section without
    /// applying anybody's settings to the target scene.
    public static void SerializeScene(ISerializer ar, Scene scene,
        ScenePrefabMode prefabMode = ScenePrefabMode.Referenced, bool includeSettings = true,
        SceneStreamEncoding encoding = SceneStreamEncoding.Binary)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(scene);

        bool writing = ar.Mode == SerializeMode.Write;
        bool text = encoding == SceneStreamEncoding.Text;

        if (writing)
        {
            SceneStreamFormat.WriteHeader(ar);
        }
        else if (SceneStreamFormat.ReadHeader(ar).IsError)
        {
            return;
        }

        // Referenced excludes an instance's members from the plain arrays: they respawn
        // from their prefab, and only the reference and the deltas persist.
        HashSet<Guid> prefabMembers = [];
        if (writing && (prefabMode == ScenePrefabMode.Referenced))
        {
            scene.ForEachPrefabInstance(state =>
            {
                foreach (Guid live in state.LiveIds)
                {
                    _ = prefabMembers.Add(live);
                }
            });
        }

        SerializeName(ar, scene, writing);
        SerializeEntities(ar, scene, writing, prefabMembers);
        SerializeComponents(ar, scene, writing, text, prefabMembers);
        SerializeSettings(ar, scene, writing, text, includeSettings);
        SerializePrefabSection(ar, scene, writing, text, prefabMode);
    }

    private static void SerializeName(ISerializer ar, Scene scene, bool writing)
    {
        string name = writing ? scene.Name : string.Empty;

        Serialize(ar, "name", ref name);

        if (!writing)
        {
            scene.SetName(name);
        }
    }

    /// Entities, written in TREE order: roots in list order, then depth first.
    ///
    /// Load recreates and relinks in FILE order, so sibling ORDER round trips. Pool order
    /// would shuffle siblings back to creation order, and the hierarchy is something a
    /// person arranges deliberately.
    private static void SerializeEntities(ISerializer ar, Scene scene, bool writing,
        HashSet<Guid> prefabMembers)
    {
        List<EntityHandle> handles = [];
        uint entityCount = 0;

        if (writing)
        {
            List<EntityHandle> stack = [];
            EntityHandle root = scene.FirstRoot;
            while (root.IsAssigned)
            {
                stack.Add(root);
                while (stack.Count != 0)
                {
                    EntityHandle entity = stack[^1];
                    stack.RemoveAt(stack.Count - 1);

                    // A prefab member persists as reference and deltas, never as a plain
                    // record. Its non member children, entities a user parented INTO an
                    // instance, still serialize: their saved parent guid stays valid
                    // because an instance respawns with its SAVED member guids.
                    if (!prefabMembers.Contains(scene.GetEntityId(entity)))
                    {
                        handles.Add(entity);
                    }

                    List<EntityHandle> children = [];
                    EntityHandle child = scene.GetFirstChild(entity);
                    while (child.IsAssigned)
                    {
                        children.Add(child);
                        child = scene.GetNextSibling(child);
                    }

                    // Reversed, so they pop in list order.
                    for (int i = children.Count - 1; i >= 0; i--)
                    {
                        stack.Add(children[i]);
                    }
                }

                root = scene.GetNextSibling(root);
            }

            entityCount = (uint)handles.Count;
        }

        ar.Key("entities");
        ar.BeginArray(ref entityCount);

        if (writing)
        {
            foreach (EntityHandle entity in handles)
            {
                Guid id = scene.GetEntityId(entity);
                string name = scene.GetEntityName(entity);
                byte active = scene.IsActive(entity) ? (byte)1 : (byte)0;
                EntityHandle parent = scene.GetParent(entity);

                // A link a load parked for a member not respawned yet is written as it was read.
                Guid parentId = parent.IsAssigned
                    ? scene.GetEntityId(parent)
                    : scene.PendingParent(id);
                Transform transform = scene.GetLocalTransform(entity);

                SerializeValue(ar, "id", ref id);
                Serialize(ar, "name", ref name);
                SerializeValue(ar, "active", ref active);
                SerializeValue(ar, "parent", ref parentId);
                SceneStreamFormat.SerializeTransform(ar, ref transform);
            }
        }
        else
        {
            List<Guid> ids = [];
            List<Guid> parents = [];

            for (uint i = 0; i < entityCount; i++)
            {
                Guid id = default;
                string name = string.Empty;
                byte active = 0;
                Guid parentId = default;
                Transform transform = new Transform();

                SerializeValue(ar, "id", ref id);
                Serialize(ar, "name", ref name);
                SerializeValue(ar, "active", ref active);
                SerializeValue(ar, "parent", ref parentId);
                SceneStreamFormat.SerializeTransform(ar, ref transform);

                // Corrupt save recovery: a DUPLICATE entity guid gets a fresh one, so every
                // entity stays uniquely addressable. Records addressed to the shared guid,
                // components and parent links, route to its first holder.
                EntityHandle handle;
                if (scene.FindEntity(id).IsAssigned)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"SceneSerializer: a duplicate entity guid in the save for '{name}', assigning a fresh one");
                    handle = scene.CreateEntity(name);

                    // Relink by the FRESH id, since that is what the entity now answers to.
                    ids.Add(scene.GetEntityId(handle));
                }
                else
                {
                    handle = scene.CreateEntity(id, name);
                    ids.Add(id);
                }

                scene.SetActive(handle, active != 0);
                scene.SetLocalTransform(handle, transform);
                parents.Add(parentId);
            }

            // Relink only now that every entity exists: a parent may appear after its child
            // in the file, and a forward reference has to resolve either way.
            for (int i = 0; i < ids.Count; i++)
            {
                if (parents[i] == Guid.Empty)
                {
                    continue;
                }

                EntityHandle child = scene.FindEntity(ids[i]);
                EntityHandle parent = scene.FindEntity(parents[i]);
                if (child.IsAssigned && parent.IsAssigned)
                {
                    scene.SetParent(child, parent);
                }
                else if (child.IsAssigned)
                {
                    // A member of an instance, which respawns after the entities: its
                    // resolve pass makes the link.
                    scene.AddPendingParent(ids[i], parents[i]);
                }
            }
        }

        ar.EndArray();
    }

    /// Component records: an owner guid, a stable type id, and the data.
    ///
    /// TEXT puts each record in its own object scope with the fields inline, which is
    /// diffable and lets a reader skip a record it does not understand by scope. BINARY
    /// length prefixes the payload, which is what lets a reader skip a type this build
    /// does not know instead of aborting the whole section.
    private static void SerializeComponents(ISerializer ar, Scene scene, bool writing, bool text,
        HashSet<Guid> prefabMembers)
    {
        List<ComponentManagerBase> managers = [];
        List<EntityHandle> owners = [];
        uint componentCount = 0;

        if (writing)
        {
            scene.ForEachManager(manager =>
            {
                if (!manager.IsSerializable)
                {
                    return;
                }

                foreach (EntityHandle owner in manager.OwnerHandles)
                {
                    if (prefabMembers.Contains(scene.GetEntityId(owner)))
                    {
                        continue;
                    }

                    managers.Add(manager);
                    owners.Add(owner);
                }
            });
            componentCount = (uint)managers.Count;

            // A record whose manager was absent at load writes back VERBATIM, so a save
            // never drops a plugin's components. A record captured in the OTHER encoding
            // cannot be re-encoded without understanding it, so those are dropped LOUDLY
            // rather than silently mangled.
            uint dropped = 0;
            foreach (UnresolvedComponent record in scene.UnresolvedComponents)
            {
                if (record.Text == text)
                {
                    componentCount++;
                }
                else
                {
                    dropped++;
                }
            }

            if (dropped > 0)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"SceneSerializer: dropping {dropped} unresolved component record(s) captured in the other encoding. Load their plugin and re save to convert them.");
            }
        }

        ar.Key("components");
        ar.BeginArray(ref componentCount);

        if (writing)
        {
            for (int i = 0; i < managers.Count; i++)
            {
                WriteComponentRecord(ar, scene, managers[i], owners[i], text);
            }

            foreach (UnresolvedComponent record in scene.UnresolvedComponents)
            {
                if (record.Text != text)
                {
                    continue;
                }

                Guid ownerId = record.Owner;
                string typeId = record.TypeId;
                if (text)
                {
                    ar.BeginObject();
                    SerializeValue(ar, "owner", ref ownerId);
                    Serialize(ar, "type", ref typeId);

                    // Re injects the captured element untouched.
                    _ = ar.RawRemainder(record.Payload);
                    ar.EndObject();
                }
                else
                {
                    SerializeValue(ar, "owner", ref ownerId);
                    Serialize(ar, "type", ref typeId);
                    SerializeBlob(ar, "data", record.Payload);
                }
            }
        }
        else
        {
            HashSet<string> warned = new HashSet<string>(StringComparer.Ordinal);

            for (uint i = 0; i < componentCount; i++)
            {
                ReadComponentRecord(ar, scene, text, warned);
            }
        }

        ar.EndArray();
    }

    /// Internal because PrefabCapture writes the same record into a prefab payload, and a second
    /// copy of the shape would be a second thing to keep in step. The Beef reached it through
    /// `[Friend]`, which is what this is.
    internal static void WriteComponentRecord(ISerializer ar, Scene scene,
        ComponentManagerBase manager, EntityHandle owner, bool text)
    {
        Guid ownerId = scene.GetEntityId(owner);
        string typeId = manager.SerializationTypeId;

        if (text)
        {
            ar.BeginObject();
            SerializeValue(ar, "owner", ref ownerId);
            Serialize(ar, "type", ref typeId);
            ar.Key("data");
            ar.BeginObject();
            manager.WriteComponent(ar, owner);
            ar.EndObject();
            ar.EndObject();
            return;
        }

        SerializeValue(ar, "owner", ref ownerId);
        Serialize(ar, "type", ref typeId);
        List<byte> blob = [];
        SceneStreamFormat.ComponentToBlob(manager, owner, blob);
        SerializeBlob(ar, "data", blob);
    }

    private static void ReadComponentRecord(ISerializer ar, Scene scene, bool text,
        HashSet<string> warned)
    {
        if (text)
        {
            ar.BeginObject();
        }

        Guid ownerId = default;
        string typeId = string.Empty;
        SerializeValue(ar, "owner", ref ownerId);
        Serialize(ar, "type", ref typeId);

        EntityHandle owner = scene.FindEntity(ownerId);
        ComponentManagerBase? manager = scene.FindManagerBySerializationId(typeId);

        if (text)
        {
            if ((manager != null) && owner.IsAssigned)
            {
                ar.Key("data");
                ar.BeginObject();
                manager.ReadComponent(ar, owner);
                ar.EndObject();
            }
            else if (manager == null)
            {
                KeepUnresolvedComponent(ar, scene, ownerId, typeId, true, warned);
            }

            ar.EndObject();
            return;
        }

        List<byte> blob = [];
        SerializeBlob(ar, "data", blob);

        if ((manager != null) && owner.IsAssigned)
        {
            SceneStreamFormat.ComponentFromBlob(manager, owner, blob);
        }
        else if (manager == null)
        {
            KeepUnresolvedComponentBlob(scene, ownerId, typeId, blob, warned);
        }
    }

    /// Keeps a text record's remaining element verbatim, so a save writes it back untouched
    /// and it becomes a real component the moment its manager arrives.
    private static void KeepUnresolvedComponent(ISerializer ar, Scene scene, Guid ownerId,
        string typeId, bool text, HashSet<string> warned)
    {
        UnresolvedComponent record = new UnresolvedComponent
        {
            Owner = ownerId,
            TypeId = typeId,
            Text = text,
        };

        if (ar.RawRemainder(record.Payload))
        {
            scene.AddUnresolvedComponent(record);
        }

        WarnOnce(warned, typeId);
    }

    private static void KeepUnresolvedComponentBlob(Scene scene, Guid ownerId, string typeId,
        List<byte> blob, HashSet<string> warned)
    {
        UnresolvedComponent record = new UnresolvedComponent
        {
            Owner = ownerId,
            TypeId = typeId,
            Text = false,
        };
        record.Payload.AddRange(blob);
        scene.AddUnresolvedComponent(record);

        WarnOnce(warned, typeId);
    }

    /// One warning per type, not per record: a scene with a thousand components of an
    /// absent type has one problem, not a thousand.
    ///
    /// The Beef took the message as a parameter. An interpolated message here is a HANDLER the
    /// logger fills at the call site, so the text has to be a literal where it is written; both
    /// callers wanted the same sentence anyway, so it lives here.
    private static void WarnOnce(HashSet<string> warned, string typeId)
    {
        if (!warned.Add(typeId))
        {
            return;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"SceneSerializer: component type '{typeId}' has no manager in this build, records kept unresolved and preserved on save");
    }

    /// A byte payload, count prefixed then written whole.
    internal static void SerializeBlob(ISerializer ar, ReadOnlySpan<char> key, List<byte> bytes)
    {
        ar.Key(key);
        uint count = (uint)bytes.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read)
        {
            // The Beef resized the list; BeginArray has already refused a count the stream
            // cannot hold, so this is the length that was written.
            CollectionsMarshal.SetCount(bytes, (int)count);
        }

        if (count > 0)
        {
            ar.Blob(CollectionsMarshal.AsSpan(bytes));
        }

        ar.EndArray();
    }

    /// A scene system's settings block: its stable id, then a versioned payload.
    ///
    /// Same skippability bargain as a component. TEXT gets it from the per record object
    /// scope with the payload inline; BINARY from a length prefixed blob, so a reader
    /// steps over a system this build does not have instead of losing the section.
    private static void SerializeSettings(ISerializer ar, Scene scene, bool writing, bool text,
        bool includeSettings)
    {
        List<SceneSystem> systems = [];
        uint settingsCount = 0;

        if (writing)
        {
            if (includeSettings)
            {
                foreach (SceneSystem system in scene.Systems)
                {
                    if (system.SettingsType != null)
                    {
                        systems.Add(system);
                    }
                }
            }

            settingsCount = (uint)systems.Count;

            uint dropped = 0;
            foreach (UnresolvedSettings record in scene.UnresolvedSettingsRecords)
            {
                if (record.Text == text)
                {
                    settingsCount++;
                }
                else
                {
                    dropped++;
                }
            }

            if (dropped > 0)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"SceneSerializer: dropping {dropped} unresolved settings record(s) captured in the other encoding.");
            }
        }

        ar.Key("systemSettings");
        ar.BeginArray(ref settingsCount);

        if (writing)
        {
            foreach (SceneSystem system in systems)
            {
                WriteSettingsRecord(ar, system, text);
            }

            foreach (UnresolvedSettings record in scene.UnresolvedSettingsRecords)
            {
                if (record.Text != text)
                {
                    continue;
                }

                string systemId = record.SystemId;
                if (text)
                {
                    ar.BeginObject();
                    Serialize(ar, "system", ref systemId);
                    _ = ar.RawRemainder(record.Payload);
                    ar.EndObject();
                }
                else
                {
                    Serialize(ar, "system", ref systemId);
                    SerializeBlob(ar, "data", record.Payload);
                }
            }
        }
        else
        {
            for (uint i = 0; i < settingsCount; i++)
            {
                ReadSettingsRecord(ar, scene, text);
            }
        }

        ar.EndArray();
    }

    private static void WriteSettingsRecord(ISerializer ar, SceneSystem system, bool text)
    {
        string id = system.SettingsId;

        if (text)
        {
            ar.BeginObject();
            Serialize(ar, "system", ref id);
            VersionedPayload.Begin(ar, TypeId.Of(id), system.SettingsDataVersion,
                system.SettingsMinReadDataVersion);
            ar.Key("settings");
            ar.BeginObject();
            system.SerializeSettings(ar);
            ar.EndObject();
            VersionedPayload.End(ar);
            ar.EndObject();
            return;
        }

        Serialize(ar, "system", ref id);

        // Into its own buffer first, so the record can be LENGTH PREFIXED: that length is
        // what lets a reader skip a system it does not have.
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer sub = new BinarySerializer(buffer, SerializeMode.Write);
        VersionedPayload.Begin(sub, TypeId.Of(id), system.SettingsDataVersion,
            system.SettingsMinReadDataVersion);
        sub.Key("settings");
        sub.BeginObject();
        system.SerializeSettings(sub);
        sub.EndObject();
        VersionedPayload.End(sub);

        List<byte> blob = [];
        blob.AddRange(buffer.Bytes);
        SerializeBlob(ar, "data", blob);
    }

    private static void ReadSettingsRecord(ISerializer ar, Scene scene, bool text)
    {
        if (text)
        {
            ar.BeginObject();
        }

        string id = string.Empty;
        Serialize(ar, "system", ref id);

        SceneSystem? target = null;
        foreach (SceneSystem system in scene.Systems)
        {
            if ((system.SettingsType != null)
                && string.Equals(system.SettingsId, id, StringComparison.Ordinal))
            {
                target = system;
                break;
            }
        }

        if (text)
        {
            if (target != null)
            {
                VersionedPayload.Begin(ar, TypeId.Of(id), target.SettingsDataVersion,
                    target.SettingsMinReadDataVersion);
                ar.Key("settings");
                ar.BeginObject();
                target.SerializeSettings(ar);
                ar.EndObject();
                VersionedPayload.End(ar);
            }
            else
            {
                UnresolvedSettings record = new UnresolvedSettings
                {
                    SystemId = id,
                    Text = true,
                };
                if (ar.RawRemainder(record.Payload))
                {
                    scene.AddUnresolvedSettings(record);
                }

                GlobalLogger.Log(LogLevel.Warning,
                    $"SceneSerializer: settings of system '{id}' kept unresolved, no such system in this build");
            }

            ar.EndObject();
            return;
        }

        List<byte> blob = [];
        SerializeBlob(ar, "data", blob);

        if (target == null)
        {
            UnresolvedSettings record = new UnresolvedSettings
            {
                SystemId = id,
                Text = false,
            };
            record.Payload.AddRange(blob);
            scene.AddUnresolvedSettings(record);

            GlobalLogger.Log(LogLevel.Warning,
                $"SceneSerializer: settings of system '{id}' kept unresolved, no such system in this build");
            return;
        }

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        _ = buffer.Write(CollectionsMarshal.AsSpan(blob));
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer sub = new BinarySerializer(buffer, SerializeMode.Read);
        VersionedPayload.Begin(sub, TypeId.Of(id), target.SettingsDataVersion,
            target.SettingsMinReadDataVersion);
        if (!sub.IsPayloadOk)
        {
            // A version this build cannot read is REFUSED, as the text path refuses it: reading
            // on would decode the old layout as the new and hand back a plausible guess.
            GlobalLogger.Log(LogLevel.Error,
                $"SceneSerializer: settings of system '{id}' were stored at a version this build cannot read");
            ar.FailPayload(ErrorCode.NotSupported);
            VersionedPayload.End(sub);
            return;
        }

        sub.Key("settings");
        sub.BeginObject();
        target.SerializeSettings(sub);
        sub.EndObject();
        VersionedPayload.End(sub);
    }

    /// The prefab section: the stream's tail, and the mode tag that says how to read it.
    private static void SerializePrefabSection(ISerializer ar, Scene scene, bool writing,
        bool text, ScenePrefabMode prefabMode)
    {
        byte sectionMode = (prefabMode == ScenePrefabMode.Referenced)
            ? SceneStreamFormat.PrefabWireReferenced
            : SceneStreamFormat.PrefabWireExpanded;
        SerializeValue(ar, "prefabMode", ref sectionMode);

        // Only the two current layouts are read. A retired tag is REFUSED rather than
        // guessed at: misreading this section turns array counts into garbage, and a
        // garbage count is an allocation of whatever number happened to be there.
        if (!writing && (sectionMode != SceneStreamFormat.PrefabWireReferenced)
            && (sectionMode != SceneStreamFormat.PrefabWireExpanded))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"SceneSerializer: the prefab section is tagged {sectionMode}, which is not a current layout. Re-save the scene.");
            ar.FailPayload(ErrorCode.NotSupported);
            return;
        }

        if (sectionMode == SceneStreamFormat.PrefabWireReferenced)
        {
            SerializeReferencedInstances(ar, scene, writing, text);
        }
        else
        {
            SerializeExpandedStates(ar, scene, writing);
        }
    }

    /// Reference plus deltas: which prefab, the member map, and the overrides DERIVED right
    /// here by comparing live state against the spawn time baselines.
    ///
    /// Reading parks each record as a pending descriptor. The serializer cannot resolve a
    /// prefab asset itself, having no database, so respawning is a separate pass with a
    /// resolver the caller supplies.
    ///
    /// The Beef kept the computed deltas and the parked descriptors in two lists because the
    /// first were its to free and the second belonged to the scene. Nothing here is freed by
    /// hand, so they are one list in write order: computed, then parked.
    private static void SerializeReferencedInstances(ISerializer ar, Scene scene, bool writing,
        bool text)
    {
        uint instanceCount = 0;
        List<PendingPrefabInstance> records = [];

        if (writing)
        {
            scene.ForEachPrefabInstance(state => records.Add(PrefabDeltas.Compute(scene, state)));

            // A descriptor that was parked and never respawned re-emits VERBATIM: a load
            // then save that never ran the resolve pass, which is what a transcode is, must
            // not quietly drop the section.
            scene.ForEachPendingPrefabInstance(records.Add);
            instanceCount = (uint)records.Count;
        }

        ar.Key("prefabInstances");
        ar.BeginArray(ref instanceCount);

        if (writing)
        {
            foreach (PendingPrefabInstance record in records)
            {
                PrefabRecordSerializer.Write(ar, scene, record, text);
            }
        }
        else
        {
            for (uint i = 0; i < instanceCount; i++)
            {
                PendingPrefabInstance pending = new PendingPrefabInstance();
                PrefabRecordSerializer.Read(ar, scene, pending, text);
                scene.AddPendingPrefabInstance(pending);
            }
        }

        ar.EndArray();
    }

    /// Expanded: the members serialized flat above like any other entity, and the instance
    /// STATE written beside them verbatim.
    ///
    /// What a snapshot uses. Restoring rebuilds the exact bookkeeping with no payload to
    /// resolve, which is what lets entering play in an editor be instant and exact.
    private static void SerializeExpandedStates(ISerializer ar, Scene scene, bool writing)
    {
        uint instanceCount = 0;
        List<PrefabInstanceState> states = [];

        if (writing)
        {
            scene.ForEachPrefabInstance(states.Add);
            instanceCount = (uint)states.Count;
        }

        ar.Key("prefabStates");
        ar.BeginArray(ref instanceCount);

        if (writing)
        {
            foreach (PrefabInstanceState state in states)
            {
                WriteInstanceState(ar, state);
            }
        }
        else
        {
            for (uint i = 0; i < instanceCount; i++)
            {
                PrefabInstanceState state = new PrefabInstanceState();
                if (!ReadInstanceState(ar, state))
                {
                    break;
                }

                scene.AddPrefabInstance(state);
            }
        }

        ar.EndArray();
    }

    private static void WriteInstanceState(ISerializer ar, PrefabInstanceState state)
    {
        Guid prefabId = state.PrefabId;
        Guid rootId = state.RootEntityId;
        Guid ownerRootId = state.OwnerRootEntityId;
        Guid nestedRootSourceId = state.NestedRootSourceId;
        SerializeValue(ar, "prefab", ref prefabId);
        SerializeValue(ar, "root", ref rootId);
        SerializeValue(ar, "owner", ref ownerRootId);
        SerializeValue(ar, "nestedSrcRoot", ref nestedRootSourceId);

        uint memberCount = (uint)state.SourceIds.Count;
        ar.Key("members");
        ar.BeginArray(ref memberCount);
        for (int i = 0; i < state.SourceIds.Count; i++)
        {
            Guid source = state.SourceIds[i];
            Guid live = state.LiveIds[i];
            Transform baseline = state.BaselineTransforms[i];
            SerializeValue(ar, "src", ref source);
            SerializeValue(ar, "live", ref live);
            SceneStreamFormat.SerializeTransform(ar, ref baseline);
        }

        ar.EndArray();

        uint baselineCount = (uint)state.ComponentBaselines.Count;
        ar.Key("baselines");
        ar.BeginArray(ref baselineCount);
        foreach (PrefabComponentBaseline baseline in state.ComponentBaselines)
        {
            Guid source = baseline.SourceEntity;
            string typeId = baseline.TypeId;
            SerializeValue(ar, "src", ref source);
            Serialize(ar, "type", ref typeId);
            SerializeBlob(ar, "blob", baseline.Blob);
        }

        ar.EndArray();
    }

    private static bool ReadInstanceState(ISerializer ar, PrefabInstanceState state)
    {
        Guid prefabId = default;
        Guid rootId = default;
        Guid ownerRootId = default;
        Guid nestedRootSourceId = default;
        SerializeValue(ar, "prefab", ref prefabId);
        SerializeValue(ar, "root", ref rootId);
        SerializeValue(ar, "owner", ref ownerRootId);
        SerializeValue(ar, "nestedSrcRoot", ref nestedRootSourceId);
        state.PrefabId = prefabId;
        state.RootEntityId = rootId;
        state.OwnerRootEntityId = ownerRootId;
        state.NestedRootSourceId = nestedRootSourceId;

        uint memberCount = 0;
        ar.Key("members");
        ar.BeginArray(ref memberCount);
        if (memberCount > MaxRecordEntries)
        {
            ar.FailPayload(ErrorCode.OutOfRange);
            ar.EndArray();
            return false;
        }

        for (uint i = 0; i < memberCount; i++)
        {
            Guid source = default;
            Guid live = default;
            Transform baseline = new Transform();
            SerializeValue(ar, "src", ref source);
            SerializeValue(ar, "live", ref live);
            SceneStreamFormat.SerializeTransform(ar, ref baseline);
            state.SourceIds.Add(source);
            state.LiveIds.Add(live);
            state.BaselineTransforms.Add(baseline);
        }

        ar.EndArray();

        uint baselineCount = 0;
        ar.Key("baselines");
        ar.BeginArray(ref baselineCount);
        if (baselineCount > MaxRecordEntries)
        {
            ar.FailPayload(ErrorCode.OutOfRange);
            ar.EndArray();
            return false;
        }

        for (uint i = 0; i < baselineCount; i++)
        {
            PrefabComponentBaseline baseline = new PrefabComponentBaseline();
            Guid source = default;
            string typeId = string.Empty;
            SerializeValue(ar, "src", ref source);
            Serialize(ar, "type", ref typeId);
            baseline.SourceEntity = source;
            baseline.TypeId = typeId;
            SerializeBlob(ar, "blob", baseline.Blob);
            state.ComponentBaselines.Add(baseline);
        }

        ar.EndArray();
        return true;
    }
}
