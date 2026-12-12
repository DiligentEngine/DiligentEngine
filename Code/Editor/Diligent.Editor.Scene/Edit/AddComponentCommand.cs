using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// Adds a default component; dropped when the entity already has one.
public sealed class AddComponentCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Type m_type;

    public AddComponentCommand(SceneEditContext ctx, Guid entity, Type componentType)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_type = componentType;
    }

    public override string TypeId => "add_component";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        return e.IsAssigned && (manager != null) && manager.AddDefaultComponent(e);
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        ComponentManagerBase? manager = m_ctx.FindManager(m_type);
        if (e.IsAssigned && (manager != null))
        {
            manager.RemoveComponent(e);
        }
    }
}
