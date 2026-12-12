using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Sets an entity's local transform. Consecutive sets on one entity merge, so a gizmo drag is one
/// undo step back to where the drag STARTED.
public sealed class SetTransformCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private Transform m_new;
    private Transform m_old = new Transform();
    private bool m_hasOld;

    public SetTransformCommand(SceneEditContext ctx, Guid entity, Transform transform)
    {
        m_ctx = ctx;
        m_entity = entity;
        m_new = transform;
    }

    public override string TypeId => "set_transform";

    public override bool Execute()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (!e.IsAssigned)
        {
            return false;
        }

        if (!m_hasOld)
        {
            m_old = m_ctx.Scene.GetLocalTransform(e);
            m_hasOld = true;
        }

        m_ctx.Scene.SetLocalTransform(e, m_new);
        return true;
    }

    public override void Undo()
    {
        EntityHandle e = m_ctx.Resolve(m_entity);
        if (e.IsAssigned)
        {
            m_ctx.Scene.SetLocalTransform(e, m_old);
        }
    }

    public override bool MergeInto(EditorCommand previous)
    {
        if ((previous is not SetTransformCommand prev) || (prev.m_entity != m_entity))
        {
            return false;
        }

        // The previous keeps its ORIGINAL old transform.
        prev.m_new = m_new;
        return true;
    }
}
