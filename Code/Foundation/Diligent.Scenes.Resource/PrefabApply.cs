using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Xml.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// Applying an instance BACK to its prefab: what the user built in the scene becomes the
/// template.
///
/// Two rules make this safe for every OTHER instance of the same prefab.
///
/// The members are written under their SOURCE ids rather than their live ones, so the
/// deltas every other instance keys on still name the same things afterwards. An entity the
/// user ADDED keeps its live guid, which becomes a brand new source id: it was never in the
/// template, so nothing can be keyed on it yet.
///
/// The root's transform is written from its spawn time BASELINE, not from where the
/// instance currently sits. A root transform is the PLACEMENT of that one instance, not
/// content of the template, and letting it through would teleport every other instance to
/// wherever this one happened to be.
public static class PrefabApply
{
    /// Captures <paramref name="state"/>'s instance as a template payload. A source lands in
    /// the prefab asset as text.
    ///
    /// <paramref name="resolver"/> reaches the templates of the prefabs this instance
    /// CONTAINS. Their records are diffed against those pure templates rather than against
    /// baselines that already have this owner's customisation folded in; without a resolver the
    /// diff degrades to the baseline one and that customisation is lost, which is said out loud
    /// rather than quietly.
    public static Result CaptureAsTemplate(Scene scene, PrefabInstanceState state,
        IStream output, ScenePrefabs.PayloadResolver? resolver = null,
        SceneStreamEncoding encoding = SceneStreamEncoding.Text)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(output);

        if (encoding == SceneStreamEncoding.Binary)
        {
            return WriteBody(new BinarySerializer(output, SerializeMode.Write), scene, state,
                false, resolver);
        }

        XmlSerializer ar = new XmlSerializer();
        Result written = WriteBody(ar, scene, state, true, resolver);
        if (written.IsError)
        {
            return written;
        }

        byte[] text = Encoding.UTF8.GetBytes(ar.GetOutput());
        return (output.Write(text) == text.Length) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    private static Result WriteBody(ISerializer ar, Scene scene, PrefabInstanceState state,
        bool text, ScenePrefabs.PayloadResolver? resolver)
    {
        EntityHandle root = scene.FindEntity(state.RootEntityId);
        if (!root.IsAssigned)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // Live id to source id, for every member that is still there.
        Dictionary<Guid, Guid> sourceOf = [];
        for (int i = 0; i < state.SourceIds.Count; i++)
        {
            sourceOf[state.LiveIds[i]] = state.SourceIds[i];
        }

        // A user added entity has no source id, so its live guid BECOMES one.
        Guid Substituted(Guid live) =>
            sourceOf.TryGetValue(live, out Guid source) ? source : live;

        // The template's own root transform, which is the baseline rather than wherever
        // this instance was placed.
        Transform rootTemplateTransform = scene.GetLocalTransform(root);
        for (int i = 0; i < state.LiveIds.Count; i++)
        {
            if ((state.LiveIds[i] == state.RootEntityId)
                && (i < state.BaselineTransforms.Count))
            {
                rootTemplateTransform = state.BaselineTransforms[i];
                break;
            }
        }

        SceneStreamFormat.WriteHeader(ar);

        string name = scene.GetEntityName(root);
        Serialize(ar, "name", ref name);

        // An instance inside the subtree becomes a nested RECORD rather than plain entities:
        // an owner-linked one keeps its stable identity, and one somebody spawned inside is
        // absorbed as a new record.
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
            Guid id = Substituted(scene.GetEntityId(entity));
            string entityName = scene.GetEntityName(entity);
            byte active = scene.IsActive(entity) ? (byte)1 : (byte)0;
            Guid parentId = (entity == root)
                ? Guid.Empty
                : Substituted(scene.GetEntityId(scene.GetParent(entity)));
            Transform transform = (entity == root)
                ? rootTemplateTransform
                : scene.GetLocalTransform(entity);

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
            Guid ownerId = Substituted(scene.GetEntityId(owners[i]));
            string typeId = managers[i].SerializationTypeId;

            if (text)
            {
                ar.BeginObject();
                SerializeValue(ar, "owner", ref ownerId);
                Serialize(ar, "type", ref typeId);
                ar.Key("data");
                ar.BeginObject();
                managers[i].WriteComponent(ar, owners[i]);
                ar.EndObject();
                ar.EndObject();
                continue;
            }

            SerializeValue(ar, "owner", ref ownerId);
            Serialize(ar, "type", ref typeId);
            List<byte> blob = [];
            SceneStreamFormat.ComponentToBlob(managers[i], owners[i], blob);
            SceneSerializer.SerializeBlob(ar, "data", blob);
        }

        ar.EndArray();

        // A template carries nobody's settings.
        uint settingsCount = 0;
        ar.Key("systemSettings");
        ar.BeginArray(ref settingsCount);
        ar.EndArray();

        byte sectionMode = SceneStreamFormat.PrefabWireReferenced;
        SerializeValue(ar, "prefabMode", ref sectionMode);

        List<PendingPrefabInstance> records = [];
        foreach (PrefabInstanceState nested in contained)
        {
            records.Add(BuildNestedRecord(scene, nested, resolver, Substituted));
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

    /// One contained instance as a record in the template being written.
    ///
    /// Diffed against the child's OWN template when the resolver can reach it. The
    /// instance's baselines cannot serve: they already have this owner's customisation
    /// folded in, so diffing against them would report that customisation as nothing and
    /// drop it out of the template being written.
    private static PendingPrefabInstance BuildNestedRecord(Scene scene,
        PrefabInstanceState nested, ScenePrefabs.PayloadResolver? resolver,
        Func<Guid, Guid> substituted)
    {
        PendingPrefabInstance record;
        IStream? childTemplate = resolver?.Invoke(nested.PrefabId);
        if (childTemplate != null)
        {
            try
            {
                record = PrefabTemplateDiff.ComputeVsTemplate(scene, nested, childTemplate);
            }
            finally
            {
                (childTemplate as IDisposable)?.Dispose();
            }
        }
        else
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"PrefabApply: a nested template did not resolve, so this owner's customisation of it may be lost");
            record = PrefabDeltas.Compute(scene, nested);
        }

        // Its identity in the template being written is the one it already answers to in
        // its owner's namespace, so a scene record still matches it after the apply.
        if (nested.NestedRootSourceId != Guid.Empty)
        {
            record.RootLiveId = nested.NestedRootSourceId;
        }

        record.ParentEntityId = substituted(record.ParentEntityId);
        record.NextSiblingId = substituted(record.NextSiblingId);

        // The links belong to the live scene, not to a template.
        record.OwnerRootEntityId = Guid.Empty;
        record.NestedRootSourceId = Guid.Empty;
        return record;
    }
}
