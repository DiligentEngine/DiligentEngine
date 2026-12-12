using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// The clipboard verbs of a scene page's edits: entities and components as byte blobs
/// that survive a trip through another scene, and the duplicate that is a copy-paste onto
/// the same parent.
///
/// THE BEEF PUT THESE IN AN `extension` of the class, in a file of its own; the port says
/// the same thing with a partial class.
public sealed partial class SceneEditContext
{
    /// A subtree as clipboard bytes; empty when the entity is gone.
    public void CopyEntity(Guid entity, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        EntityHandle root = Resolve(entity);
        if (!root.IsAssigned)
        {
            return;
        }

        List<SubtreeRecord> records = [];
        SubtreeRecords.Capture(m_scene, root, records, true);
        SubtreeRecords.Write(records, outBlob);
    }

    /// Pastes a copied subtree under `parent` (nil for a root) with fresh guids, selecting and
    /// answering the new root; nil for a malformed blob.
    public Guid PasteEntities(ReadOnlySpan<byte> blob, Guid parent = default)
    {
        List<SubtreeRecord> records = [];
        SubtreeRecords.Parse(blob, records);
        return (records.Count == 0) ? Guid.Empty : RunPasteCommand(records, parent);
    }

    /// A copy pasted beside the original, named apart from it, as one undo step.
    public Guid DuplicateEntity(Guid entity)
    {
        EntityHandle root = Resolve(entity);
        if (!root.IsAssigned)
        {
            return Guid.Empty;
        }

        List<SubtreeRecord> records = [];
        SubtreeRecords.Capture(m_scene, root, records, true);
        if (records.Count == 0)
        {
            return Guid.Empty;
        }

        EntityHandle parentHandle = m_scene.GetParent(root);
        Guid parent = m_scene.GetEntityId(parentHandle);
        records[0].Name = UniqueSiblingName(records[0].Name, parentHandle);
        return RunPasteCommand(records, parent);
    }

    /// "Name (2)", "Name (3)", ... whichever is first free among `parent`'s children. A base that
    /// already carries a " (n)" suffix has it stripped first, so a copy of a copy is "Name (3)"
    /// rather than "Name (2) (2)".
    public string UniqueSiblingName(string baseName, EntityHandle parent)
    {
        ArgumentNullException.ThrowIfNull(baseName);

        string stem = baseName;
        if ((stem.Length != 0) && (stem[^1] == ')'))
        {
            int open = stem.Length;
            for (int i = stem.Length; i > 0; i--)
            {
                if (stem[i - 1] == '(')
                {
                    open = i - 1;
                    break;
                }
            }

            if ((open >= 2) && (stem[open - 1] == ' '))
            {
                stem = stem[..(open - 1)];
            }
        }

        for (uint counter = 2; ; counter++)
        {
            string name = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{stem} ({counter})");
            bool taken = false;
            m_scene.ForEachEntity(e =>
            {
                if ((m_scene.GetParent(e) == parent) && (m_scene.GetEntityName(e) == name))
                {
                    taken = true;
                }
            });

            if (!taken)
            {
                return name;
            }
        }
    }

    /// A component as clipboard bytes: its manager's id, then the component. Empty for an entity
    /// without one, or a manager that does not serialize.
    public void CopyComponent(Guid entity, Type componentType, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        EntityHandle e = Resolve(entity);
        ComponentManagerBase? manager = FindManager(componentType);
        if (!e.IsAssigned || (manager == null) || !manager.IsSerializable
            || !manager.HasComponent(e))
        {
            return;
        }

        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        string typeId = manager.SerializationTypeId;
        Serialize(ar, "type", ref typeId);
        manager.WriteComponent(ar, e);
        if (ar.IsPayloadOk)
        {
            outBlob.AddRange(buffer.Bytes);
        }
    }

    /// The manager id a component blob was copied from, which is what a paste menu greys out
    /// against; empty for a malformed blob.
    public static string PeekComponentTypeId(ReadOnlySpan<byte> blob)
    {
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write(blob);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        string typeId = string.Empty;
        Serialize(ar, "type", ref typeId);
        return ar.IsPayloadOk ? typeId : string.Empty;
    }

    /// Pastes a component blob onto an entity, adding or overwriting; false when the blob names a
    /// manager this scene lacks.
    public bool PasteComponent(Guid entity, ReadOnlySpan<byte> blob, string mergeKey = "") =>
        m_commands.Execute(new PasteComponentCommand(this, entity, blob, mergeKey));

    /// TAKES `records`.
    private Guid RunPasteCommand(List<SubtreeRecord> records, Guid parent)
    {
        PasteEntitiesCommand command = new PasteEntitiesCommand(this, records, parent);
        if (!m_commands.Execute(command))
        {
            return Guid.Empty;
        }

        Guid created = command.RootGuid;
        m_selection.Set(created);
        return created;
    }
}
