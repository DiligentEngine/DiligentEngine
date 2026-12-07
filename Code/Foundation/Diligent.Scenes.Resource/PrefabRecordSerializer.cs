using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// The wire form of one prefab instance: which prefab, where it sits, its member map, and
/// what it overrides.
///
/// A component override travels as its component's own fields in TEXT, so a person reading
/// a diff sees what changed rather than a wall of hex, and as a blob in BINARY. The text
/// form needs the manager to decode, so an override of a type this build does not have is
/// dropped there and survives in binary.
public static class PrefabRecordSerializer
{
    /// A count larger than this is a misparse, not a record.
    ///
    /// A serializer offers no error state to poll mid read, so a garbage count would
    /// otherwise be believed and allocated: that is how a corrupt scene turns into a hang
    /// rather than a message.
    private const uint MaxEntries = 1 << 20;

    public static void Write(ISerializer ar, Scene scene, PendingPrefabInstance record, bool text)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(record);

        WriteHeaderFields(ar, record);
        WriteMembers(ar, record);
        WriteDestroyed(ar, record);
        WriteTransformOverrides(ar, record);
        WriteComponentOps(ar, scene, record, text);
    }

    public static void Read(ISerializer ar, Scene scene, PendingPrefabInstance record, bool text)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(record);

        ReadHeaderFields(ar, record);
        if (!ReadMembers(ar, record))
        {
            return;
        }

        if (!ReadDestroyed(ar, record))
        {
            return;
        }

        if (!ReadTransformOverrides(ar, record))
        {
            return;
        }

        ReadComponentOps(ar, scene, record, text);
    }

    // ---- header ----

    private static void WriteHeaderFields(ISerializer ar, PendingPrefabInstance record)
    {
        Guid prefabId = record.PrefabId;
        Guid parentId = record.ParentEntityId;
        Transform rootTransform = record.RootTransform;
        Guid rootLiveId = record.RootLiveId;
        Guid ownerRootId = record.OwnerRootEntityId;
        Guid nestedRootSourceId = record.NestedRootSourceId;
        Guid nextSiblingId = record.NextSiblingId;
        byte placement = record.ApplyPlacement ? (byte)1 : (byte)0;

        SerializeValue(ar, "prefab", ref prefabId);
        SerializeValue(ar, "parent", ref parentId);
        SceneStreamFormat.SerializeTransform(ar, ref rootTransform);
        SerializeValue(ar, "rootLive", ref rootLiveId);
        SerializeValue(ar, "owner", ref ownerRootId);
        SerializeValue(ar, "nestedSrcRoot", ref nestedRootSourceId);
        SerializeValue(ar, "nextSibling", ref nextSiblingId);
        SerializeValue(ar, "placement", ref placement);
    }

    private static void ReadHeaderFields(ISerializer ar, PendingPrefabInstance record)
    {
        Guid prefabId = default;
        Guid parentId = default;
        Transform rootTransform = new Transform();
        Guid rootLiveId = default;
        Guid ownerRootId = default;
        Guid nestedRootSourceId = default;
        Guid nextSiblingId = default;
        byte placement = 1;

        SerializeValue(ar, "prefab", ref prefabId);
        SerializeValue(ar, "parent", ref parentId);
        SceneStreamFormat.SerializeTransform(ar, ref rootTransform);
        SerializeValue(ar, "rootLive", ref rootLiveId);
        SerializeValue(ar, "owner", ref ownerRootId);
        SerializeValue(ar, "nestedSrcRoot", ref nestedRootSourceId);
        SerializeValue(ar, "nextSibling", ref nextSiblingId);
        SerializeValue(ar, "placement", ref placement);

        // The Beef read straight into the record's fields. These are properties here, which a
        // `ref` cannot name, so each lands in a local first and is assigned after.
        record.PrefabId = prefabId;
        record.ParentEntityId = parentId;
        record.RootTransform = rootTransform;
        record.RootLiveId = rootLiveId;
        record.OwnerRootEntityId = ownerRootId;
        record.NestedRootSourceId = nestedRootSourceId;
        record.NextSiblingId = nextSiblingId;
        record.ApplyPlacement = placement != 0;
    }

    // ---- the member map ----

    private static void WriteMembers(ISerializer ar, PendingPrefabInstance record)
    {
        uint count = (uint)record.SourceIds.Count;
        ar.Key("members");
        ar.BeginArray(ref count);
        for (int i = 0; i < record.SourceIds.Count; i++)
        {
            Guid source = record.SourceIds[i];
            Guid live = record.LiveIds[i];
            SerializeValue(ar, "src", ref source);
            SerializeValue(ar, "live", ref live);
        }

        ar.EndArray();
    }

    private static bool ReadMembers(ISerializer ar, PendingPrefabInstance record)
    {
        uint count = 0;
        ar.Key("members");
        ar.BeginArray(ref count);
        if (!Plausible(count, ar))
        {
            ar.EndArray();
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            Guid source = default;
            Guid live = default;
            SerializeValue(ar, "src", ref source);
            SerializeValue(ar, "live", ref live);
            record.SourceIds.Add(source);
            record.LiveIds.Add(live);
        }

        ar.EndArray();
        return true;
    }

    // ---- members the user deleted out of the instance ----

    private static void WriteDestroyed(ISerializer ar, PendingPrefabInstance record)
    {
        uint count = (uint)record.DestroyedMembers.Count;
        ar.Key("destroyed");
        ar.BeginArray(ref count);
        for (int i = 0; i < record.DestroyedMembers.Count; i++)
        {
            Guid dead = record.DestroyedMembers[i];
            SerializeValue(ar, "src", ref dead);
        }

        ar.EndArray();
    }

    private static bool ReadDestroyed(ISerializer ar, PendingPrefabInstance record)
    {
        uint count = 0;
        ar.Key("destroyed");
        ar.BeginArray(ref count);
        if (!Plausible(count, ar))
        {
            ar.EndArray();
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            Guid dead = default;
            SerializeValue(ar, "src", ref dead);
            record.DestroyedMembers.Add(dead);
        }

        ar.EndArray();
        return true;
    }

    // ---- moved members ----

    private static void WriteTransformOverrides(ISerializer ar, PendingPrefabInstance record)
    {
        uint count = (uint)record.OverrideTransformIds.Count;
        ar.Key("transformOverrides");
        ar.BeginArray(ref count);
        for (int i = 0; i < record.OverrideTransformIds.Count; i++)
        {
            Guid source = record.OverrideTransformIds[i];
            Transform transform = record.OverrideTransforms[i];
            SerializeValue(ar, "src", ref source);
            SceneStreamFormat.SerializeTransform(ar, ref transform);
        }

        ar.EndArray();
    }

    private static bool ReadTransformOverrides(ISerializer ar, PendingPrefabInstance record)
    {
        uint count = 0;
        ar.Key("transformOverrides");
        ar.BeginArray(ref count);
        if (!Plausible(count, ar))
        {
            ar.EndArray();
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            Guid source = default;
            Transform transform = new Transform();
            SerializeValue(ar, "src", ref source);
            SceneStreamFormat.SerializeTransform(ar, ref transform);
            record.OverrideTransformIds.Add(source);
            record.OverrideTransforms.Add(transform);
        }

        ar.EndArray();
        return true;
    }

    // ---- component overrides ----

    private static void WriteComponentOps(ISerializer ar, Scene scene,
        PendingPrefabInstance record, bool text)
    {
        // An op kept as text whose type still has no manager cannot be re-encoded as binary: it
        // drops from a binary write, as an unresolved component record does.
        bool Unwritable(PendingPrefabComponentOp op) =>
            !text && op.Text && (scene.FindManagerBySerializationId(op.TypeId) == null);

        uint count = 0;
        foreach (PendingPrefabComponentOp op in record.ComponentOps)
        {
            if (!Unwritable(op))
            {
                count++;
            }
        }

        if (count != (uint)record.ComponentOps.Count)
        {
            int dropped = record.ComponentOps.Count - (int)count;
            GlobalLogger.Log(LogLevel.Warning,
                $"PrefabRecordSerializer: dropping {dropped} prefab override(s) kept as text (their plugin was not loaded; load it and re-save to convert)");
        }

        ar.Key("componentOps");
        ar.BeginArray(ref count);

        // One scratch entity for the whole section: the text form decodes a blob into a
        // real component to write its FIELDS, and needs somewhere to put it.
        EntityHandle scratch = EntityHandle.Invalid;
        try
        {
            foreach (PendingPrefabComponentOp op in record.ComponentOps)
            {
                if (Unwritable(op))
                {
                    continue;
                }

                Guid source = op.SourceEntity;
                string typeId = op.TypeId;
                byte kind = (byte)op.Op;

                if (!text)
                {
                    SerializeValue(ar, "src", ref source);
                    Serialize(ar, "type", ref typeId);
                    SerializeValue(ar, "op", ref kind);
                    if (op.Text)
                    {
                        // Kept as text, its manager has arrived since: re-encoded as binary.
                        ComponentManagerBase manager =
                            scene.FindManagerBySerializationId(op.TypeId)!;
                        if (!scratch.IsAssigned)
                        {
                            scratch = scene.CreateEntity("__op_write");
                        }

                        SceneResolve.ComponentFromOp(manager, scratch, op);
                        List<byte> blob = [];
                        SceneStreamFormat.ComponentToBlob(manager, scratch, blob);
                        manager.RemoveComponent(scratch);
                        SceneSerializer.SerializeBlob(ar, "blob", blob);
                    }
                    else
                    {
                        SceneSerializer.SerializeBlob(ar, "blob", op.Blob);
                    }

                    continue;
                }

                ar.BeginObject();
                SerializeValue(ar, "src", ref source);
                Serialize(ar, "type", ref typeId);
                SerializeValue(ar, "op", ref kind);

                // A remove carries no payload: there is nothing left to describe.
                if (op.Op != PendingPrefabComponentOp.Kind.Remove)
                {
                    ComponentManagerBase? manager = scene.FindManagerBySerializationId(op.TypeId);

                    // Form one is the component's own fields, which only a manager can write.
                    // Form zero is the raw blob, so an override of an absent type still
                    // survives a transcode.
                    byte form = ((manager != null) || op.Text) ? (byte)1 : (byte)0;
                    SerializeValue(ar, "form", ref form);

                    if ((manager == null) && op.Text)
                    {
                        _ = ar.RawRemainder(op.Blob); // re-injects the kept data element
                    }
                    else if (manager != null)
                    {
                        if (!scratch.IsAssigned)
                        {
                            scratch = scene.CreateEntity("__op_write");
                        }

                        SceneResolve.ComponentFromOp(manager, scratch, op);
                        ar.Key("data");
                        ar.BeginObject();
                        manager.WriteComponent(ar, scratch);
                        ar.EndObject();
                        manager.RemoveComponent(scratch);
                    }
                    else
                    {
                        SceneSerializer.SerializeBlob(ar, "blob", op.Blob);
                    }
                }

                ar.EndObject();
            }
        }
        finally
        {
            if (scratch.IsAssigned)
            {
                scene.DestroyEntity(scratch);
            }
        }

        ar.EndArray();
    }

    private static void ReadComponentOps(ISerializer ar, Scene scene,
        PendingPrefabInstance record, bool text)
    {
        uint count = 0;
        ar.Key("componentOps");
        ar.BeginArray(ref count);
        if (!Plausible(count, ar))
        {
            ar.EndArray();
            return;
        }

        EntityHandle scratch = EntityHandle.Invalid;
        try
        {
            for (uint i = 0; i < count; i++)
            {
                PendingPrefabComponentOp op = new PendingPrefabComponentOp();
                Guid source = default;
                string typeId = string.Empty;
                byte kind = 0;

                if (!text)
                {
                    SerializeValue(ar, "src", ref source);
                    Serialize(ar, "type", ref typeId);
                    SerializeValue(ar, "op", ref kind);
                    op.TypeId = typeId;
                    SceneSerializer.SerializeBlob(ar, "blob", op.Blob);
                    op.SourceEntity = source;
                    op.Op = (PendingPrefabComponentOp.Kind)kind;
                    record.ComponentOps.Add(op);
                    continue;
                }

                ar.BeginObject();
                SerializeValue(ar, "src", ref source);
                Serialize(ar, "type", ref typeId);
                SerializeValue(ar, "op", ref kind);
                op.TypeId = typeId;
                op.SourceEntity = source;
                op.Op = (PendingPrefabComponentOp.Kind)kind;

                bool keep = true;
                if (op.Op != PendingPrefabComponentOp.Kind.Remove)
                {
                    byte form = 0;
                    SerializeValue(ar, "form", ref form);

                    if (form == 1)
                    {
                        ComponentManagerBase? manager =
                            scene.FindManagerBySerializationId(op.TypeId);
                        if (manager != null)
                        {
                            if (!scratch.IsAssigned)
                            {
                                scratch = scene.CreateEntity("__op_read");
                            }

                            ar.Key("data");
                            ar.BeginObject();
                            manager.ReadComponent(ar, scratch);
                            ar.EndObject();
                            SceneStreamFormat.ComponentToBlob(manager, scratch, op.Blob);
                            manager.RemoveComponent(scratch);
                        }
                        else
                        {
                            // Inline fields need the manager to decode: the data element is kept
                            // verbatim, as an unknown type's whole record is, and read once its
                            // plugin loads.
                            op.Text = true;
                            keep = ar.RawRemainder(op.Blob);
                            if (!keep)
                            {
                                GlobalLogger.Log(LogLevel.Warning,
                                    $"PrefabRecordSerializer: dropping an override of unknown component type '{op.TypeId}'");
                            }
                        }
                    }
                    else
                    {
                        SceneSerializer.SerializeBlob(ar, "blob", op.Blob);
                    }
                }

                ar.EndObject();

                if (keep)
                {
                    record.ComponentOps.Add(op);
                }
            }
        }
        finally
        {
            if (scratch.IsAssigned)
            {
                scene.DestroyEntity(scratch);
            }
        }

        ar.EndArray();
    }

    private static bool Plausible(uint count, ISerializer ar)
    {
        if (count <= MaxEntries)
        {
            return true;
        }

        GlobalLogger.Log(LogLevel.Error,
            $"PrefabRecordSerializer: a record claims {count} entries, which is a misparse rather than a record");
        ar.FailPayload(ErrorCode.OutOfRange);
        return false;
    }
}
