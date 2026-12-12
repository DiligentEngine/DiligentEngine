using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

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
