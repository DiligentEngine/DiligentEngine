using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Reparents an entity, keeping it where it is in the world. Undo restores the exact old local
/// transform and sibling slot rather than decomposing a world matrix back, so a reparent-undo round
/// trip drifts by nothing.
public sealed class ReparentEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly Guid m_newParent;
    private Guid m_oldParent;
    private Guid m_oldNextSibling;
    private Transform m_oldLocal = new Transform();
    private bool m_hasOld;

    public ReparentEntityCommand(SceneEditContext ctx, Guid entity, Guid newParent)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_newParent = newParent;
    }

    public override string TypeId => "reparent_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        EntityHandle parent = m_ctx.Resolve(m_newParent);
        if ((m_newParent != Guid.Empty) && !parent.IsAssigned)
        {
            return false;
        }

        if ((m_newParent != Guid.Empty) && m_ctx.IsSelfOrAncestor(m_newParent, m_entity))
        {
            // A cycle.
            return false;
        }

        if (!m_hasOld)
        {
            m_oldParent = scene.GetEntityId(scene.GetParent(e));
            m_oldNextSibling = scene.GetEntityId(scene.GetNextSibling(e));
            m_oldLocal = scene.GetLocalTransform(e);
            m_hasOld = true;
        }

        if (m_oldParent == m_newParent)
        {
            // Already there: no undo pollution.
            return false;
        }

        scene.SetParent(e, parent, true);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return;
        }

        Diligent.Scenes.Scene scene = m_ctx.Scene;
        scene.SetParent(e, m_ctx.Resolve(m_oldParent));

        EntityHandle before = m_ctx.Resolve(m_oldNextSibling);
        if (before.IsAssigned)
        {
            scene.MoveBefore(e, before);
        }

        scene.SetLocalTransform(e, m_oldLocal);
    }
}
