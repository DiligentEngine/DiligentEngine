using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using System.Runtime.InteropServices;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// One serializable component of a captured entity: its manager's stable id and the bytes its
/// manager wrote, read back by whichever manager answers to that id.
public sealed class SubtreeComponentRecord
{
    public string TypeId = string.Empty;
    public List<byte> Blob { get; } = [];
}

/// One entity of a captured subtree, parents before children.
///
/// `Id` is the ORIGINAL guid: a paste mints fresh ids and uses it only to relink parents within the
/// records, while a destroy's undo recreates the entity under it. `Parent` is nil for the subtree
/// root in a clipboard capture, and the actual parent, which may lie outside the subtree, in a
/// destroy record.
public sealed class SubtreeRecord
{
    public Guid Id;
    public Guid Parent;
    public string Name = string.Empty;
    public Transform Local = new Transform();
    public bool Active = true;
    public List<SubtreeComponentRecord> Components { get; } = [];
}

/// One reflected field's value, remembered so a removed component that has no serialized form can
/// still come back with its values.
public sealed class PropertySnapshot
{
    public string Name = string.Empty;
    public object? Value;
}

/// Capturing an entity subtree as records, and the clipboard encoding of those records.
public static class SubtreeRecords
{
    /// Captures `root` and its descendants, parents first, with every serializable component.
    ///
    /// `rootParentNil` nils the root's parent, the clipboard shape, where a paste supplies the
    /// parent; false keeps the actual parent, the destroy shape, where undo puts the subtree back
    /// where it was.
    public static void Capture(Diligent.Scenes.Scene scene, EntityHandle root,
        List<SubtreeRecord> outRecords, bool rootParentNil)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outRecords);

        Visit(scene, root, outRecords, rootParentNil);
    }

    /// Restores one record's components onto a live entity, skipping any whose manager this scene
    /// does not have.
    public static void ApplyComponents(Diligent.Scenes.Scene scene, EntityHandle e,
        SubtreeRecord record)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(record);

        foreach (SubtreeComponentRecord component in record.Components)
        {
            ComponentManagerBase? manager = scene.FindManagerBySerializationId(component.TypeId);
            if (manager == null)
            {
                continue;
            }

            SceneStreamFormat.ComponentFromBlob(manager, e, component.Blob);
        }
    }

    /// The clipboard encoding: a count, then each record in order.
    public static void Write(List<SubtreeRecord> records, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(outBlob);

        MemoryStream stream = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
        uint count = (uint)records.Count;
        SerializeValue(ar, "count", ref count);
        foreach (SubtreeRecord r in records)
        {
            Guid id = r.Id;
            Guid parent = r.Parent;
            SerializeValue(ar, "id", ref id);
            SerializeValue(ar, "parent", ref parent);
            Serialize(ar, "name", ref r.Name);
            SerializeValue(ar, "position", ref r.Local.Position);
            SerializeValue(ar, "rotation", ref r.Local.Rotation);
            SerializeValue(ar, "scale", ref r.Local.Scale);
            SerializeValue(ar, "active", ref r.Active);

            uint componentCount = (uint)r.Components.Count;
            SerializeValue(ar, "components", ref componentCount);
            foreach (SubtreeComponentRecord c in r.Components)
            {
                Serialize(ar, "type", ref c.TypeId);
                WriteBlob(ar, c.Blob);
            }
        }

        outBlob.Clear();
        if (ar.IsPayloadOk)
        {
            outBlob.AddRange(stream.Bytes);
        }
    }

    /// Parses a clipboard blob; an empty list for anything malformed.
    public static void Parse(ReadOnlySpan<byte> blob, List<SubtreeRecord> outRecords)
    {
        ArgumentNullException.ThrowIfNull(outRecords);

        MemoryStream stream = new MemoryStream();
        _ = stream.Write(blob);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
        uint count = 0;
        SerializeValue(ar, "count", ref count);
        for (uint i = 0; (i < count) && ar.IsPayloadOk; i++)
        {
            SubtreeRecord r = new SubtreeRecord();
            outRecords.Add(r);
            SerializeValue(ar, "id", ref r.Id);
            SerializeValue(ar, "parent", ref r.Parent);
            Serialize(ar, "name", ref r.Name);
            SerializeValue(ar, "position", ref r.Local.Position);
            SerializeValue(ar, "rotation", ref r.Local.Rotation);
            SerializeValue(ar, "scale", ref r.Local.Scale);
            SerializeValue(ar, "active", ref r.Active);

            uint componentCount = 0;
            SerializeValue(ar, "components", ref componentCount);
            for (uint c = 0; (c < componentCount) && ar.IsPayloadOk; c++)
            {
                SubtreeComponentRecord component = new SubtreeComponentRecord();
                r.Components.Add(component);
                Serialize(ar, "type", ref component.TypeId);
                ReadBlob(ar, component.Blob);
            }
        }

        if (!ar.IsPayloadOk)
        {
            outRecords.Clear();
        }
    }

    private static void Visit(Diligent.Scenes.Scene scene, EntityHandle e,
        List<SubtreeRecord> outRecords, bool rootParentNil)
    {
        SubtreeRecord record = new SubtreeRecord
        {
            Id = scene.GetEntityId(e),
            Name = scene.GetEntityName(e),
            Local = scene.GetLocalTransform(e),
            Active = scene.IsActive(e),
        };

        Guid parent = scene.GetEntityId(scene.GetParent(e));
        record.Parent = (rootParentNil && (outRecords.Count == 0)) ? Guid.Empty : parent;

        scene.ForEachManager(manager =>
        {
            if (!manager.IsSerializable || !manager.HasComponent(e))
            {
                return;
            }

            SubtreeComponentRecord component = new SubtreeComponentRecord
            {
                TypeId = manager.SerializationTypeId,
            };

            SceneStreamFormat.ComponentToBlob(manager, e, component.Blob);
            record.Components.Add(component);
        });

        outRecords.Add(record);

        for (EntityHandle c = scene.GetFirstChild(e); c.IsAssigned; c = scene.GetNextSibling(c))
        {
            Visit(scene, c, outRecords, rootParentNil);
        }
    }

    private static void WriteBlob(BinarySerializer ar, List<byte> bytes)
    {
        ar.Key("blob");
        uint count = (uint)bytes.Count;
        ar.BeginArray(ref count);
        if (count > 0)
        {
            ar.Blob(CollectionsMarshal.AsSpan(bytes));
        }

        ar.EndArray();
    }

    private static void ReadBlob(BinarySerializer ar, List<byte> bytes)
    {
        ar.Key("blob");
        uint count = 0;
        ar.BeginArray(ref count);
        bytes.Clear();

        // BeginArray has already refused a count the stream cannot hold, so this is the length
        // that was written.
        CollectionsMarshal.SetCount(bytes, (int)count);
        if (count > 0)
        {
            ar.Blob(CollectionsMarshal.AsSpan(bytes));
        }

        ar.EndArray();
    }
}
