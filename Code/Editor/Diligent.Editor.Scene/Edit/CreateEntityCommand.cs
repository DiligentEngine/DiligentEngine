using System;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Creates an entity. The Guid is minted on the first Execute and REUSED by every redo, so later
/// commands that name the entity keep resolving.
public sealed class CreateEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly string m_name;
    private readonly Guid m_parent;
    private Guid m_id;

    public CreateEntityCommand(SceneEditContext ctx, string name, Guid parent)
    {
        m_ctx = ctx;
        m_name = name;
        m_parent = parent;
    }

    public Guid CreatedId => m_id;

    public override string TypeId => "create_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle parent = m_ctx.Resolve(m_parent);
        if ((m_parent != Guid.Empty) && !parent.IsAssigned)
        {
            // Parent gone.
            return false;
        }

        EntityHandle entity = (m_id != Guid.Empty)
            ? scene.CreateEntity(m_id, m_name)
            : scene.CreateEntity(m_name);
        if (!entity.IsAssigned)
        {
            return false;
        }

        if (m_id == Guid.Empty)
        {
            m_id = scene.GetEntityId(entity);
        }

        if (parent.IsAssigned)
        {
            scene.SetParent(entity, parent);
        }

        return true;
    }

    public override void Undo() => m_ctx.Scene.DestroyEntity(m_ctx.Resolve(m_id));
}
