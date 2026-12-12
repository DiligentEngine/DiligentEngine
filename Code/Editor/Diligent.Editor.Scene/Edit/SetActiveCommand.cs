using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Toggles an entity's active flag; setting what is already set is dropped.
public sealed class SetActiveCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly bool m_active;
    private bool m_old;

    public SetActiveCommand(SceneEditContext ctx, Guid entity, bool active)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_active = active;
    }

    public override string TypeId => "set_active";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        m_old = m_ctx.Scene.IsActive(e);
        if (m_old == m_active)
        {
            return false;
        }

        m_ctx.Scene.SetActive(e, m_active);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (e.IsAssigned)
        {
            m_ctx.Scene.SetActive(e, m_old);
        }
    }
}
