using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Xml.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// Capturing an entity subtree as a prefab PAYLOAD.
///
/// Written with the subtree's OWN guids. Those become the stable source ids every
/// instance's deltas are keyed on, which is why a template's entities must keep their
/// identity: rewriting them would orphan the overrides on every instance already placed.
///
/// The stream is deliberately the same shape a scene has, so the thing that loads a scene
/// loads a prefab unchanged and a prefab can be opened for editing like any other.
public static class PrefabCapture
{
    /// Captures <paramref name="root"/>'s subtree. A source captures as TEXT; binary stays
    /// available for an in memory payload, and spawning sniffs, so either reads back.
    public static Result Capture(Scene scene, EntityHandle root, IStream output,
        SceneStreamEncoding encoding = SceneStreamEncoding.Text)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(output);

        if (!root.IsAssigned)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        if (encoding == SceneStreamEncoding.Binary)
        {
            return WriteBody(new BinarySerializer(output, SerializeMode.Write), scene, root,
                false);
        }

        XmlSerializer ar = new XmlSerializer();
        Result written = WriteBody(ar, scene, root, true);
        if (written.IsError)
        {
            return written;
        }

        byte[] text = Encoding.UTF8.GetBytes(ar.GetOutput());
        return (output.Write(text) == text.Length) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    private static Result WriteBody(ISerializer ar, Scene scene, EntityHandle root, bool text)
    {
        SceneStreamFormat.WriteHeader(ar);

        string name = scene.GetEntityName(root);
        Serialize(ar, "name", ref name);

        // An instance INSIDE the subtree persists as a record, not as its entities: it is
        // still an instance, and flattening it would quietly turn it into a copy that an
        // edit to its own prefab would never reach again.
        List<PrefabInstanceState> contained = [];
        HashSet<Guid> nestedMembers = [];
        PrefabNesting.CollectContained(scene, root, contained, nestedMembers);

        List<EntityHandle> all = [];
        SceneStreamFormat.CollectSubtree(scene, root, all);
        List<EntityHandle> handles = [];
        foreach (EntityHandle entity in all)
        {
            if (!nestedMembers.Contains(scene.GetEntityId(entity)))
            {
                handles.Add(entity);
            }
        }

        uint entityCount = (uint)handles.Count;
        ar.Key("entities");
        ar.BeginArray(ref entityCount);
        foreach (EntityHandle entity in handles)
        {
            Guid id = scene.GetEntityId(entity);
            string entityName = scene.GetEntityName(entity);
            byte active = scene.IsActive(entity) ? (byte)1 : (byte)0;

            // The subtree's ROOT records a nil parent: spawning re-parents it wherever it
            // is being placed, and a captured parent would name an entity outside the
            // template.
            Guid parentId = (entity == root)
                ? Guid.Empty
                : scene.GetEntityId(scene.GetParent(entity));
            Transform transform = scene.GetLocalTransform(entity);

            SerializeValue(ar, "id", ref id);
            Serialize(ar, "name", ref entityName);
            SerializeValue(ar, "active", ref active);
            SerializeValue(ar, "parent", ref parentId);
            SceneStreamFormat.SerializeTransform(ar, ref transform);
        }

        ar.EndArray();

        List<ComponentManagerBase> managers = [];
        List<EntityHandle> owners = [];
        scene.ForEachManager(manager =>
        {
            if (!manager.IsSerializable)
            {
                return;
            }

            foreach (EntityHandle owner in manager.OwnerHandles)
            {
                if (handles.Contains(owner))
                {
                    managers.Add(manager);
                    owners.Add(owner);
                }
            }
        });

        uint componentCount = (uint)managers.Count;
        ar.Key("components");
        ar.BeginArray(ref componentCount);
        for (int i = 0; i < managers.Count; i++)
        {
            SceneSerializer.WriteComponentRecord(ar, scene, managers[i], owners[i], text);
        }

        ar.EndArray();

        // An EMPTY settings section, so the stream stays loadable as a scene while carrying
        // nobody's settings into whatever it is spawned in: a prefab is a subtree template,
        // not a world.
        uint settingsCount = 0;
        ar.Key("systemSettings");
        ar.BeginArray(ref settingsCount);
        ar.EndArray();

        // The contained instances, as records.
        byte sectionMode = SceneStreamFormat.PrefabWireReferenced;
        SerializeValue(ar, "prefabMode", ref sectionMode);

        List<PendingPrefabInstance> records = [];
        foreach (PrefabInstanceState nested in contained)
        {
            records.Add(BuildNestedRecord(scene, nested));
        }

        uint nestedCount = (uint)records.Count;
        ar.Key("prefabInstances");
        ar.BeginArray(ref nestedCount);
        foreach (PendingPrefabInstance record in records)
        {
            PrefabRecordSerializer.Write(ar, scene, record, text);
        }

        ar.EndArray();

        return ar.IsPayloadOk ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// One contained instance as a record in the OWNER's namespace.
    ///
    /// Its identity here is the root's live guid, which is what a scene record matches
    /// against when the owner is spawned again. The deltas are the ordinary live versus
    /// baseline ones: what the person editing this prefab changed about the inner one.
    private static PendingPrefabInstance BuildNestedRecord(Scene scene,
        PrefabInstanceState nested)
    {
        PendingPrefabInstance record = PrefabDeltas.Compute(scene, nested);
        record.RootLiveId = nested.RootEntityId;
        record.NestedRootSourceId = (nested.NestedRootSourceId != Guid.Empty)
            ? nested.NestedRootSourceId
            : nested.RootEntityId;

        EntityHandle root = scene.FindEntity(nested.RootEntityId);
        if (root.IsAssigned)
        {
            EntityHandle parent = scene.GetParent(root);
            record.ParentEntityId = parent.IsAssigned ? scene.GetEntityId(parent) : Guid.Empty;
            EntityHandle sibling = scene.GetNextSibling(root);
            record.NextSiblingId = sibling.IsAssigned ? scene.GetEntityId(sibling) : Guid.Empty;

            // A nested record's placement IS template content: where the outer prefab puts
            // the inner one is part of what the outer prefab says.
            record.RootTransform = scene.GetLocalTransform(root);
            record.ApplyPlacement = true;
        }

        return record;
    }
}
