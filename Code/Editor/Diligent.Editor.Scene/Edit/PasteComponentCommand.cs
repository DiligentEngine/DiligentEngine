using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// Pastes a component blob (its manager's id, then the component's bytes) onto an entity, adding or
/// overwriting. Undo removes what was added, or restores the exact prior bytes.
public sealed class PasteComponentCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly List<byte> m_blob = [];
    private readonly List<byte> m_previous = [];

    /// Non empty makes consecutive pastes of the SAME key one undo step, which is what turns a
    /// slider drag over a nested value into a single entry. Empty never merges.
    private readonly string m_mergeKey;

    private string m_typeId = string.Empty;
    private bool m_hadComponent;
    private bool m_captured;

    public PasteComponentCommand(SceneEditContext ctx, Guid entity, ReadOnlySpan<byte> blob,
        string mergeKey = "")
    {
        m_ctx = ctx;
        m_entity = entity;
        m_blob.AddRange(blob);
        m_mergeKey = mergeKey;
    }

    public override string TypeId => "paste_component";

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not PasteComponentCommand prev) || (m_mergeKey.Length == 0)
            || (prev.m_mergeKey != m_mergeKey) || (prev.m_entity != m_entity))
        {
            return false;
        }

        // The previous keeps its ORIGINAL prior state and takes over this one's blob.
        prev.m_blob.Clear();
        prev.m_blob.AddRange(m_blob);
        return true;
    }

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write([.. m_blob]);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        Serialize(ar, "type", ref m_typeId);

        ComponentManagerBase? manager = scene.FindManagerBySerializationId(m_typeId);
        if ((manager == null) || !ar.IsPayloadOk)
        {
            return false;
        }

        if (!m_captured)
        {
            m_hadComponent = manager.HasComponent(e);
            if (m_hadComponent)
            {
                SceneStreamFormat.ComponentToBlob(manager, e, m_previous);
            }

            m_captured = true;
        }

        // Adds or overwrites.
        manager.ReadComponent(ar, e);
        m_ctx.ResolveRestoredResources();
        return ar.IsPayloadOk;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.Scene.FindManagerBySerializationId(m_typeId);
        if (!e.IsAssigned || (manager == null))
        {
            return;
        }

        if (!m_hadComponent)
        {
            manager.RemoveComponent(e);
            return;
        }

        SceneStreamFormat.ComponentFromBlob(manager, e, m_previous);
        m_ctx.ResolveRestoredResources();
    }
}
