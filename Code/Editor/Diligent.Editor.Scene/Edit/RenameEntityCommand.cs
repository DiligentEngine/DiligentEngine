using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Renames an entity. Consecutive renames of the same entity merge, so typing in the hierarchy's
/// edit box is one undo step back to the ORIGINAL name.
public sealed class RenameEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private string m_newName;
    private string m_oldName = string.Empty;
    private bool m_hasOld;

    public RenameEntityCommand(SceneEditContext ctx, Guid entity, string newName)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_newName = newName;
    }

    public override string TypeId => "rename_entity";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_oldName = m_ctx.Scene.GetEntityName(e);
            m_hasOld = true;
        }

        m_ctx.Scene.SetEntityName(e, m_newName);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (e.IsAssigned)
        {
            m_ctx.Scene.SetEntityName(e, m_oldName);
        }
    }

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not RenameEntityCommand prev) || (prev.m_entity != m_entity))
        {
            return false;
        }

        // The previous keeps its ORIGINAL old name.
        prev.m_newName = m_newName;
        return true;
    }
}
