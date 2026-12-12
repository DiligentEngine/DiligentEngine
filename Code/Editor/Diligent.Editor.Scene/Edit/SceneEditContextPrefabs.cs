using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene;

/// The prefab verbs of a scene page's edits: placing an instance, swapping an entity for
/// one, and putting a member's component back to what the template gave it.
///
/// THE BEEF PUT THESE IN AN `extension` of the class, in a file of its own; the port says
/// the same thing with a partial class.
public sealed partial class SceneEditContext
{
    /// Spawns an instance of `prefabId` from `payload` under `parent`, at `rootTransform` when
    /// given, in the slot before `placeBefore` when given. Selects and answers the root; nil when
    /// the payload would not spawn. TAKES `payload`.
    public Guid SpawnPrefabInstance(Guid prefabId, List<byte> payload, Guid parent = default,
        Transform? rootTransform = null, Guid placeBefore = default)
    {
        SpawnPrefabCommand command = new SpawnPrefabCommand(this, prefabId, payload, parent,
            rootTransform, placeBefore);
        if (!m_commands.Execute(command))
        {
            return Guid.Empty;
        }

        Guid created = command.RootGuid;
        m_selection.Set(created);
        return created;
    }

    /// Swaps `entity` for an instance in its place: same parent, same slot, same placement. ONE
    /// undo step. TAKES `payload`.
    public Guid ReplaceWithPrefabInstance(Guid entity, Guid prefabId, List<byte> payload)
    {
        EntityHandle live = Resolve(entity);
        if (!live.IsAssigned)
        {
            return Guid.Empty;
        }

        EntityHandle parentHandle = m_scene.GetParent(live);
        Guid parent = parentHandle.IsAssigned ? m_scene.GetEntityId(parentHandle) : Guid.Empty;
        Transform placement = m_scene.GetLocalTransform(live);

        m_commands.BeginGroup("prefab_replace");
        Guid root = SpawnPrefabInstance(prefabId, payload, parent, placement, entity);
        if (root != Guid.Empty)
        {
            DestroyEntity(entity);
        }

        m_commands.EndGroup();
        if (root != Guid.Empty)
        {
            m_selection.Set(root);
        }

        return root;
    }

    /// Puts a member's component back to the template's baseline, or removes it when the template
    /// never gave the member one. False for an entity that is not a member.
    public bool RevertComponentToBaseline(Guid entity, Type componentType)
    {
        if (!PrefabOverrides.FindMember(m_scene, entity, out PrefabMemberInfo member))
        {
            return false;
        }

        ComponentManagerBase? manager = FindManager(componentType);
        if (manager == null)
        {
            return false;
        }

        Guid sourceId = member.State!.SourceIds[member.MemberIndex];
        PrefabComponentBaseline? baseline = PrefabOverrides.FindBaseline(member.State, sourceId,
            manager.SerializationTypeId);
        if (baseline == null)
        {
            EntityHandle live = Resolve(entity);
            if (live.IsAssigned && manager.HasComponent(live))
            {
                RemoveComponent(entity, componentType);
            }

            return true;
        }

        // The baseline is the component's bytes; a paste blob is the manager id then those.
        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        string typeId = manager.SerializationTypeId;
        Serialize(ar, "type", ref typeId);
        if (!ar.IsPayloadOk)
        {
            return false;
        }

        _ = buffer.Write([.. baseline.Blob]);
        return PasteComponent(entity, buffer.Bytes);
    }
}
