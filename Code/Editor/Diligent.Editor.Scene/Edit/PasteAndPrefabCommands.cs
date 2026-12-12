using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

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

/// Spawns a prefab instance. The member guids are pinned on the first Execute, and so are the
/// nested instances it produced, so a redo recreates the SAME identities and later commands naming
/// them keep resolving.
public sealed class SpawnPrefabCommand : EditorCommand
{
    private readonly SceneEditContext m_ctx;
    private readonly Guid m_prefabId;
    private readonly List<byte> m_payload;
    private readonly Guid m_parent;

    /// The sibling slot to take: in the replace flow, the entity being replaced.
    private readonly Guid m_placeBefore;

    /// Source id to live id, pinned on the first Execute.
    private readonly Dictionary<Guid, Guid> m_preassigned = [];
    private readonly List<PendingPrefabInstance> m_nestedPins = [];

    private readonly Transform m_rootTransform = new Transform();
    private readonly bool m_hasTransform;
    private Guid m_rootId;

    /// TAKES `payload`.
    public SpawnPrefabCommand(SceneEditContext ctx, Guid prefabId, List<byte> payload, Guid parent,
        Transform? rootTransform, Guid placeBefore)
    {
        m_ctx = ctx;
        m_prefabId = prefabId;
        m_payload = payload;
        m_parent = parent;
        m_placeBefore = placeBefore;
        if (rootTransform.HasValue)
        {
            m_rootTransform = rootTransform.Value;
            m_hasTransform = true;
        }
    }

    public Guid RootGuid => m_rootId;

    public override string TypeId => "spawn_prefab";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A spawned component's entity references are remapped by reflection; the "
        + "editor is not trimmed.")]
    public override bool Execute()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        MemoryStream stream = new MemoryStream();
        _ = stream.Write([.. m_payload]);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        EntityHandle parent = m_ctx.Resolve(m_parent);
        EntityHandle root = PrefabSpawn.Spawn(scene, stream, m_prefabId, parent,
            (m_preassigned.Count == 0) ? null : m_preassigned, m_ctx.PrefabResolver,
            (m_nestedPins.Count == 0) ? null : m_nestedPins);
        if (!root.IsAssigned)
        {
            return false;
        }

        if (m_hasTransform)
        {
            scene.SetLocalTransform(root, m_rootTransform);
        }

        if (m_placeBefore != Guid.Empty)
        {
            EntityHandle before = m_ctx.Resolve(m_placeBefore);
            if (before.IsAssigned)
            {
                scene.MoveBefore(root, before);
            }
        }

        m_rootId = scene.GetEntityId(root);
        if (m_preassigned.Count == 0)
        {
            PrefabInstanceState? state = scene.FindPrefabInstanceByRoot(m_rootId);
            if (state != null)
            {
                for (int i = 0; i < state.SourceIds.Count; i++)
                {
                    m_preassigned[state.SourceIds[i]] = state.LiveIds[i];
                }
            }

            scene.ForEachPrefabInstance(nested =>
            {
                if (nested.OwnerRootEntityId != m_rootId)
                {
                    return;
                }

                PendingPrefabInstance pin = new PendingPrefabInstance
                {
                    PrefabId = nested.PrefabId,
                    NestedRootSourceId = nested.NestedRootSourceId,
                    ApplyPlacement = false,
                };

                pin.SourceIds.AddRange(nested.SourceIds);
                pin.LiveIds.AddRange(nested.LiveIds);
                m_nestedPins.Add(pin);
            });
        }

        // Spawned refs render this frame.
        m_ctx.ResolveRestoredResources();
        return true;
    }

    public override void Undo()
    {
        Diligent.Scenes.Scene scene = m_ctx.Scene;
        foreach (KeyValuePair<Guid, Guid> kv in m_preassigned)
        {
            EntityHandle e = scene.FindEntity(kv.Value);
            if (e.IsAssigned)
            {
                scene.DestroyEntity(e);
            }
        }

        scene.RemovePrefabInstance(m_rootId);
    }
}
