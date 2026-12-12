using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Destroys a subtree, remembering every entity and serializable component in it so undo rebuilds
/// it exactly: same guids, same parents, same transforms, same component bytes.
public sealed class DestroyEntityCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_entity;
    private readonly List<SubtreeRecord> m_records = [];

    public DestroyEntityCommand(SceneEditContext ctx, Guid entity)
    {
        m_ctx = ctx;
        m_entity = entity;
    }

    public override string TypeId => "destroy_entity";

    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        EntityHandle root = m_ctx.Resolve(m_entity);
        if (!root.IsAssigned)
        {
            return false;
        }

        m_records.Clear();
        SubtreeRecords.Capture(scene, root, m_records, false);
        scene.DestroyEntity(root);
        return true;
    }

    public override void Undo()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;

        // Parents before children, so each record's parent is already back.
        foreach (SubtreeRecord record in m_records)
        {
            EntityHandle e = scene.CreateEntity(record.Id, record.Name);
            scene.SetLocalTransform(e, record.Local);
            scene.SetActive(e, record.Active);

            EntityHandle parent = m_ctx.Resolve(record.Parent);
            if (parent.IsAssigned)
            {
                scene.SetParent(e, parent);
            }

            SubtreeRecords.ApplyComponents(scene, e, record);
        }

        m_ctx.ResolveRestoredResources();
    }
}
