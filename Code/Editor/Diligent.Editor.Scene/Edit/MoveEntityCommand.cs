using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Sibling reordering: puts an entity immediately before `sibling`, under the sibling's parent, or
/// at the end of the root list when the sibling is nil. The world transform is kept only when the
/// parent actually changes; a pure reorder leaves the local alone. A move that changes nothing is
/// dropped, told by the scene's revision.
public sealed class MoveEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Guid m_sibling;
    private Guid m_oldParent;
    private Guid m_oldNext;
    private Transform m_oldLocal = new Transform();
    private bool m_hasOld;

    public MoveEntityCommand(SceneEditContext ctx, Guid entity, Guid sibling)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_sibling = sibling;
    }

    public override string TypeId => "move_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        EntityHandle sibling = m_ctx.Resolve(m_sibling);
        if ((m_sibling != Guid.Empty) && !sibling.IsAssigned)
        {
            return false;
        }

        if (m_sibling == m_entity)
        {
            return false;
        }

        if (sibling.IsAssigned)
        {
            // The slot's parent inside the moving subtree would be a cycle.
            EntityHandle parent = scene.GetParent(sibling);
            if (parent.IsAssigned
                && m_ctx.IsSelfOrAncestor(scene.GetEntityId(parent), m_entity))
            {
                return false;
            }
        }

        if (!m_hasOld)
        {
            m_oldParent = scene.GetEntityId(scene.GetParent(e));
            m_oldNext = scene.GetEntityId(scene.GetNextSibling(e));
            m_oldLocal = scene.GetLocalTransform(e);
            m_hasOld = true;
        }

        EntityHandle newParent = sibling.IsAssigned
            ? scene.GetParent(sibling)
            : EntityHandle.Invalid;
        bool parentChanges = scene.GetEntityId(newParent) != m_oldParent;

        ulong before = scene.Revision;
        if (sibling.IsAssigned)
        {
            scene.MoveBefore(e, sibling, parentChanges);
        }
        else
        {
            scene.SetParent(e, EntityHandle.Invalid, parentChanges);
        }

        return scene.Revision != before;
    }

    public override void Undo()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return;
        }

        EntityHandle oldNext = m_ctx.Resolve(m_oldNext);
        if (oldNext.IsAssigned)
        {
            scene.MoveBefore(e, oldNext);
        }
        else
        {
            // Was last: append.
            scene.SetParent(e, m_ctx.Resolve(m_oldParent));
        }

        scene.SetLocalTransform(e, m_oldLocal);
    }
}
