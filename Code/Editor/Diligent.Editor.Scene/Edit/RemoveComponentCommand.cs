using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// Removes a component, keeping enough to bring it back exactly: its serialized bytes when the
/// manager has them, otherwise a snapshot of every reflected field.
public sealed class RemoveComponentCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;
    private readonly List<byte> m_blob = [];
    private readonly List<PropertySnapshot> m_properties = [];

    public RemoveComponentCommand(SceneEditContext ctx, Guid entity, Type componentType)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
    }

    public override string TypeId => "remove_component";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches Type.GetFields, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    [UnconditionalSuppressMessage("Trimming", "IL2080",
        Justification = "Reaches Type.GetFields, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        if (!e.IsAssigned || (manager == null) || !manager.HasComponent(e))
        {
            return false;
        }

        m_blob.Clear();
        m_properties.Clear();
        if (manager.IsSerializable)
        {
            SceneStreamFormat.ComponentToBlob(manager, e, m_blob);
        }
        else
        {
            object? box = ComponentFieldAccess.Box(manager, e);
            if (box != null)
            {
                foreach (FieldInfo field in m_type.GetFields())
                {
                    // A reference field names storage the destroyed component owned; restoring it
                    // would point at what is gone. The default component gets fresh storage.
                    if (field.IsStatic || !field.FieldType.IsValueType)
                    {
                        continue;
                    }

                    m_properties.Add(new PropertySnapshot
                    {
                        Name = field.Name,
                        Value = field.GetValue(box),
                    });
                }
            }
        }

        manager.RemoveComponent(e);
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches ComponentFieldAccess.FindField, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        if (!e.IsAssigned || (manager == null))
        {
            return;
        }

        if (manager.IsSerializable && (m_blob.Count != 0))
        {
            // Adds and fills, then the restored references' proxies bind so the component renders
            // this frame.
            SceneStreamFormat.ComponentFromBlob(manager, e, m_blob);
            m_ctx.ResolveRestoredResources();
            return;
        }

        if (!manager.AddDefaultComponent(e))
        {
            return;
        }

        object? box = ComponentFieldAccess.Box(manager, e);
        if (box == null)
        {
            return;
        }

        foreach (PropertySnapshot snap in m_properties)
        {
            FieldInfo? field = ComponentFieldAccess.FindField(m_type, snap.Name);
            field?.SetValue(box, snap.Value);
        }

        _ = ComponentFieldAccess.Store(manager, e, box);
        m_ctx.ResolveRestoredResources();
    }
}
