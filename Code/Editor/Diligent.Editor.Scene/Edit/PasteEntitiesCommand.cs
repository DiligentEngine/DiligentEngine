using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Recreates captured records under a parent with FRESH guids, minted on the first Execute and
/// reused by every redo. The records' original ids serve only to relink parents.
public sealed class PasteEntitiesCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly List<SubtreeRecord> m_records;
    private readonly Guid m_parent;

    /// Parallel to the records.
    private readonly List<Guid> m_newIds = [];

    /// TAKES `records`.
    public PasteEntitiesCommand(SceneEditContext ctx, List<SubtreeRecord> records, Guid parent)
    {
        m_ctx = ctx;
        m_records = records;
        m_parent = parent;
    }

    public Guid RootGuid => (m_newIds.Count == 0) ? Guid.Empty : m_newIds[0];

    public override string TypeId => "paste_entities";

    public override bool Execute()
    {
        if (m_records.Count == 0)
        {
            return false;
        }

        Diligent.Scenes.Scene scene = m_ctx.Scene;
        if (m_newIds.Count == 0)
        {
            foreach (SubtreeRecord record in m_records)
            {
                m_newIds.Add(scene.GetEntityId(scene.CreateEntity(record.Name)));
            }
        }
        else
        {
            for (int i = 0; i < m_records.Count; i++)
            {
                _ = scene.CreateEntity(m_newIds[i], m_records[i].Name);
            }
        }

        for (int i = 0; i < m_records.Count; i++)
        {
            SubtreeRecord record = m_records[i];
            EntityHandle e = m_ctx.Resolve(m_newIds[i]);
            scene.SetLocalTransform(e, record.Local);
            scene.SetActive(e, record.Active);

            EntityHandle parent = EntityHandle.Invalid;
            if (record.Parent == Guid.Empty)
            {
                parent = m_ctx.Resolve(m_parent);
            }
            else
            {
                for (int j = 0; j < m_records.Count; j++)
                {
                    if (m_records[j].Id == record.Parent)
                    {
                        parent = m_ctx.Resolve(m_newIds[j]);
                        break;
                    }
                }
            }

            if (parent.IsAssigned)
            {
                scene.SetParent(e, parent);
            }

            SubtreeRecords.ApplyComponents(scene, e, record);
        }

        // Pasted refs render this frame, not next load.
        m_ctx.ResolveRestoredResources();
        return true;
    }

    public override void Undo()
    {
        if (m_newIds.Count == 0)
        {
            return;
        }

        EntityHandle root = m_ctx.Resolve(m_newIds[0]);
        if (root.IsAssigned)
        {
            m_ctx.Scene.DestroyEntity(root);
        }
    }
}
