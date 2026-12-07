using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource;

/// Diffing a nested instance against the PURE template of the prefab it is an instance of.
///
/// Apply-to-prefab needs this and the ordinary baseline diff will not do. A nested
/// instance's baselines already have the OWNER's customisation folded into them, on
/// purpose: that is what makes an owner edit propagate rather than pin. But when the owner
/// is being written back as a template, that customisation is exactly what has to end up
/// in the record, and a baseline diff would report it as nothing at all and lose it.
///
/// So the baselines come from the child's own template payload instead: what the inner
/// prefab says, against what this instance actually is.
public static class PrefabTemplateDiff
{
    /// One of the template's components, as a blob so it compares against a live component
    /// exactly as a baseline does. The Beef carried these as a tuple of owned strings and
    /// lists it freed by hand; here the tuple is enough.
    private readonly record struct TemplateBlob(Guid Source, string TypeId, List<byte> Blob);

    /// The record for <paramref name="state"/>, keyed against
    /// <paramref name="templatePayload"/> rather than its baselines.
    ///
    /// Falls back to the ordinary baseline diff when the template cannot be read: losing
    /// the owner's customisation is bad, and losing the record entirely is worse.
    public static PendingPrefabInstance ComputeVsTemplate(Scene scene,
        PrefabInstanceState state, IStream templatePayload)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(state);

        SceneStreamReader reader = new SceneStreamReader();
        if (!reader.Open(templatePayload).TryGetValue(out Serializer? ar))
        {
            return PrefabDeltas.Compute(scene, state);
        }

        bool text = reader.Encoding == SceneStreamEncoding.Text;
        if (SceneStreamFormat.ReadHeader(ar).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"PrefabTemplateDiff: the child template is not in the current format, falling back to the baseline diff. Re-save it.");
            return PrefabDeltas.Compute(scene, state);
        }

        string name = string.Empty;
        Serialize(ar, "name", ref name);

        Dictionary<Guid, Transform> templateTransforms = [];
        ReadTemplateEntities(ar, templateTransforms);

        List<TemplateBlob> templateBlobs = [];
        ReadTemplateComponents(ar, scene, text, templateBlobs);

        if (!ar.IsPayloadOk)
        {
            return PrefabDeltas.Compute(scene, state);
        }

        return BuildRecord(scene, state, templateTransforms, templateBlobs);
    }

    private static void ReadTemplateEntities(Serializer ar,
        Dictionary<Guid, Transform> outTransforms)
    {
        uint entityCount = 0;
        ar.Key("entities");
        ar.BeginArray(ref entityCount);
        for (uint i = 0; i < entityCount; i++)
        {
            Guid id = default;
            string entityName = string.Empty;
            byte active = 0;
            Guid parentId = default;
            Transform transform = new Transform();

            SerializeValue(ar, "id", ref id);
            Serialize(ar, "name", ref entityName);
            SerializeValue(ar, "active", ref active);
            SerializeValue(ar, "parent", ref parentId);
            SceneStreamFormat.SerializeTransform(ar, ref transform);

            outTransforms[id] = transform;
        }

        ar.EndArray();
    }

    /// The template's components as blobs, so they compare against a live component the same
    /// way a baseline does.
    ///
    /// A TEXT template stores fields rather than bytes, so reading one needs a manager to
    /// decode into a scratch entity and re-blob. A type with no manager is simply skipped:
    /// nothing here can say whether it changed.
    private static void ReadTemplateComponents(Serializer ar, Scene scene, bool text,
        List<TemplateBlob> outBlobs)
    {
        uint componentCount = 0;
        ar.Key("components");
        ar.BeginArray(ref componentCount);

        EntityHandle scratch = EntityHandle.Invalid;
        try
        {
            for (uint i = 0; (i < componentCount) && ar.IsPayloadOk; i++)
            {
                Guid source = default;
                string typeId = string.Empty;
                List<byte> blob = [];

                if (text)
                {
                    ar.BeginObject();
                    SerializeValue(ar, "owner", ref source);
                    Serialize(ar, "type", ref typeId);

                    ComponentManagerBase? manager = scene.FindManagerBySerializationId(typeId);
                    if (manager != null)
                    {
                        if (!scratch.IsAssigned)
                        {
                            scratch = scene.CreateEntity("__template_read");
                        }

                        ar.Key("data");
                        ar.BeginObject();
                        manager.ReadComponent(ar, scratch);
                        ar.EndObject();
                        SceneStreamFormat.ComponentToBlob(manager, scratch, blob);
                        manager.RemoveComponent(scratch);
                        outBlobs.Add(new TemplateBlob(source, typeId, blob));
                    }

                    ar.EndObject();
                    continue;
                }

                SerializeValue(ar, "owner", ref source);
                Serialize(ar, "type", ref typeId);
                SceneSerializer.SerializeBlob(ar, "data", blob);
                outBlobs.Add(new TemplateBlob(source, typeId, blob));
            }
        }
        finally
        {
            if (scratch.IsAssigned)
            {
                scene.DestroyEntity(scratch);
            }
        }

        ar.EndArray();
    }

    private static PendingPrefabInstance BuildRecord(Scene scene, PrefabInstanceState state,
        Dictionary<Guid, Transform> templateTransforms, List<TemplateBlob> templateBlobs)
    {
        PendingPrefabInstance record = new PendingPrefabInstance
        {
            PrefabId = state.PrefabId,
            RootLiveId = state.RootEntityId,
        };
        record.SourceIds.AddRange(state.SourceIds);
        record.LiveIds.AddRange(state.LiveIds);

        EntityHandle liveRoot = scene.FindEntity(state.RootEntityId);
        if (liveRoot.IsAssigned)
        {
            EntityHandle parent = scene.GetParent(liveRoot);
            record.ParentEntityId = parent.IsAssigned ? scene.GetEntityId(parent) : Guid.Empty;
            record.RootTransform = scene.GetLocalTransform(liveRoot);
            EntityHandle sibling = scene.GetNextSibling(liveRoot);
            record.NextSiblingId = sibling.IsAssigned ? scene.GetEntityId(sibling) : Guid.Empty;
        }

        // The placement counts only when it differs from what the child TEMPLATE says.
        for (int i = 0; i < state.LiveIds.Count; i++)
        {
            if (state.LiveIds[i] != state.RootEntityId)
            {
                continue;
            }

            if (liveRoot.IsAssigned
                && templateTransforms.TryGetValue(state.SourceIds[i], out Transform templateRoot))
            {
                record.ApplyPlacement =
                    !PrefabDeltas.TransformsEqual(record.RootTransform, templateRoot);
            }

            break;
        }

        for (int i = 0; i < state.SourceIds.Count; i++)
        {
            Guid sourceId = state.SourceIds[i];
            EntityHandle live = scene.FindEntity(state.LiveIds[i]);
            if (!live.IsAssigned)
            {
                record.DestroyedMembers.Add(sourceId);
                continue;
            }

            if (state.LiveIds[i] != state.RootEntityId)
            {
                Transform transform = scene.GetLocalTransform(live);

                // A member the template does not mention at all counts as moved: it is not
                // where the template put it, because the template does not put it anywhere.
                if (!templateTransforms.TryGetValue(sourceId, out Transform templateTransform)
                    || !PrefabDeltas.TransformsEqual(transform, templateTransform))
                {
                    record.OverrideTransformIds.Add(sourceId);
                    record.OverrideTransforms.Add(transform);
                }
            }

            CollectOps(scene, sourceId, live, templateBlobs, record);
        }

        foreach (PendingPrefabComponentOp op in state.UnresolvedComponentOps)
        {
            record.ComponentOps.Add(PrefabDeltas.CopyOp(op));
        }

        return record;
    }

    private static void CollectOps(Scene scene, Guid sourceId, EntityHandle live,
        List<TemplateBlob> templateBlobs, PendingPrefabInstance record)
    {
        scene.ForEachManager(manager =>
        {
            if (!manager.IsSerializable)
            {
                return;
            }

            List<byte>? templateBlob = null;
            foreach (TemplateBlob entry in templateBlobs)
            {
                if ((entry.Source == sourceId)
                    && string.Equals(entry.TypeId, manager.SerializationTypeId,
                        StringComparison.Ordinal))
                {
                    templateBlob = entry.Blob;
                    break;
                }
            }

            PendingPrefabComponentOp op = new PendingPrefabComponentOp
            {
                SourceEntity = sourceId,
                TypeId = manager.SerializationTypeId,
            };

            if (manager.HasComponent(live))
            {
                List<byte> current = [];
                SceneStreamFormat.ComponentToBlob(manager, live, current);

                if (templateBlob == null)
                {
                    op.Op = PendingPrefabComponentOp.Kind.Add;
                    op.Blob.AddRange(current);
                }
                else if (!SceneStreamFormat.BlobsEqual(current, templateBlob))
                {
                    op.Op = PendingPrefabComponentOp.Kind.Modify;
                    op.Blob.AddRange(current);
                }
                else
                {
                    return;
                }
            }
            else if (templateBlob != null)
            {
                op.Op = PendingPrefabComponentOp.Kind.Remove;
            }
            else
            {
                return;
            }

            record.ComponentOps.Add(op);
        });
    }
}
