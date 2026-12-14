using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.ModelImporter;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.Scenes.Resource;

namespace Diligent.Scenes.Pipeline;

/// A model manifest as a prefab or a scene: its node tree under one root, a mesh component per
/// meshed node with the manifest's materials, what its contributors add (physics' colliders and the
/// root's static body where the import made collision shapes), and, when the model brought a
/// skeleton, one skeletal animator on the root feeding every skinned mesh: its resting clip when
/// the model has clips, else none, the rig's rest pose (a skinned mesh fed nothing draws its raw
/// vertices). An unskinned mesh under a bone (a weapon in a hand) gets a bone attachment on the
/// nearest bone node above it (ModelPlacement.RigidMeshBone), so it moves with the animation.
///
/// A re-import regenerates the prefab and the scene in place, and each entity keeps the guid it had
/// wherever its node still sits in the same place (KeptEntityIds): a scene's instance of the prefab
/// refers to its members by those guids, and a fresh set would leave every placed instance
/// referring to nothing (a character's animator driving no meshes).
public static class ModelPrefab
{
    /// The skeleton's bone names, read from the skeleton asset beside the manifest, into `outNames`
    /// (none when the model has no skeleton or it does not read back).
    public static void SkeletonBoneNames(Instance manifestInstance, ModelManifestSource manifest,
        List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(outNames);

        if (manifest.SkeletonGuid == Guid.Empty)
        {
            return;
        }

        foreach (Instance sibling in manifestInstance.OwningGroup.Instances)
        {
            if (sibling.Id != manifest.SkeletonGuid)
            {
                continue;
            }

            if (sibling.ReadObject() is SkeletonAsset skeleton)
            {
                foreach (string name in skeleton.Source.BoneName)
                {
                    outNames.Add(name);
                }
            }

            break;
        }
    }

    /// Builds the model's entities into `scene`, answering the root; false when the manifest does
    /// not read back. `ids` gives the entities their guids (KeptEntityIds); `outNodes` receives the
    /// entity made for each manifest node.
    public static bool BuildModelScene(Instance manifestInstance, Scene scene,
        out EntityHandle outRoot, ModelEntityIds? ids = null, List<EntityHandle>? outNodes = null)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);
        ArgumentNullException.ThrowIfNull(scene);

        outRoot = EntityHandle.Invalid;
        if (manifestInstance.ReadObject() is not ModelManifestAsset asset)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model prefab/scene: manifest '{manifestInstance.Name}' failed to read back");
            return false;
        }

        ModelManifestSource manifest = asset.Manifest;
        List<ModelNode> nodes = [];
        manifest.FillNodes(nodes);

        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager anims =
            scene.AddSystem<SkeletalAnimationComponentManager>();

        EntityHandle Create(Guid id, string name) =>
            (id == Guid.Empty) ? scene.CreateEntity(name) : scene.CreateEntity(id, name);

        EntityHandle root = Create(ids?.Root ?? Guid.Empty, manifestInstance.Name);
        List<EntityHandle> entities = [];
        for (int i = 0; i < nodes.Count; i++)
        {
            ModelNode node = nodes[i];
            bool kept = (ids != null) && (i < ids.Nodes.Count);
            EntityHandle e = Create(kept ? ids!.Nodes[i] : Guid.Empty, node.Name);
            scene.SetLocalTransform(e, node.LocalTransform);
            entities.Add(e);
        }

        bool rigged = manifest.SkeletonGuid != Guid.Empty;
        List<EntityHandle> skinnedEntities = [];
        for (int i = 0; i < nodes.Count; i++)
        {
            ModelNode node = nodes[i];
            if ((node.ParentIndex >= 0) && (node.ParentIndex < entities.Count))
            {
                scene.SetParent(entities[i], entities[node.ParentIndex]);
            }
            else
            {
                // A top level node hangs off the prefab root.
                scene.SetParent(entities[i], root);
            }

            if ((node.MeshIndex < 0) || (node.MeshIndex >= manifest.MeshGuid.Count))
            {
                continue;
            }

            int meshIndex = node.MeshIndex;
            if (manifest.MeshGuid[meshIndex] == Guid.Empty)
            {
                continue;
            }

            ref MeshComponent mc = ref meshes.Add(entities[i]);
            mc.Mesh.SetId(manifest.MeshGuid[meshIndex]);
            mc.Materials ??= [];
            BindMeshMaterials(manifest, meshIndex, mc.Materials);

            bool skinned = (meshIndex < manifest.MeshSkinned.Count)
                && manifest.MeshSkinned[meshIndex];
            if (skinned && rigged)
            {
                skinnedEntities.Add(entities[i]);
                PlaceInSkeletonSpace(scene, manifest, nodes, entities, root, i);
            }
        }

        // An unskinned mesh under a bone follows it: one attachment on the nearest bone node above.
        if (rigged)
        {
            List<string> bones = [];
            SkeletonBoneNames(manifestInstance, manifest, bones);
            BoneAttachmentComponentManager attachments =
                scene.AddSystem<BoneAttachmentComponentManager>();
            bool IsBone(string name)
            {
                foreach (string b in bones)
                {
                    if (string.Equals(b, name, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                int meshIndex = nodes[i].MeshIndex;
                if ((meshIndex < 0) || (meshIndex >= manifest.MeshGuid.Count)
                    || (manifest.MeshGuid[meshIndex] == Guid.Empty)
                    || ((meshIndex < manifest.MeshSkinned.Count)
                        && manifest.MeshSkinned[meshIndex]))
                {
                    continue;
                }

                int bone = ModelPlacement.RigidMeshBone(nodes, i, IsBone);
                if ((bone >= 0) && !attachments.Has(entities[bone]))
                {
                    attachments.Add(entities[bone]).Bone = nodes[bone].Name;
                }
            }
        }

        if (skinnedEntities.Count != 0)
        {
            ref SkeletalAnimationComponent ac = ref anims.Add(root);
            ac.Skeleton.SetId(manifest.SkeletonGuid);
            if (manifest.AnimationGuid.Count != 0)
            {
                ac.Clip.SetId(manifest.AnimationGuid[RestingClip(manifestInstance, manifest)]);
            }

            ac.MeshEntities ??= [];
            foreach (EntityHandle e in skinnedEntities)
            {
                ac.MeshEntities.Add(new EntityRef(scene.GetEntityId(e)));
            }
        }

        ModelSceneContributors.BuildAll(new ModelSceneBuild
        {
            Scene = scene,
            Manifest = manifest,
            Nodes = entities,
            Root = root,
        });

        outRoot = root;
        outNodes?.AddRange(entities);
        return true;
    }

    /// Every entity of the hierarchy under `entity` (itself included) keyed by where it sits: its
    /// parent's key, a slash and its name, a later sibling of the same name with "#n" after (the
    /// nth, in sibling order). The root's key is empty.
    public static void HierarchyKeys(Scene scene, EntityHandle entity, string key,
        Dictionary<string, EntityHandle> outKeys)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(outKeys);

        outKeys[key] = entity;
        Dictionary<string, int> seen = [];
        for (EntityHandle child = scene.GetFirstChild(entity); child.IsAssigned;
             child = scene.GetNextSibling(child))
        {
            string childKey = $"{key}/{scene.GetEntityName(child)}";
            if (seen.TryGetValue(childKey, out int count))
            {
                seen[childKey] = count + 1;
                childKey = $"{childKey}#{count}";
            }
            else
            {
                seen[childKey] = 1;
            }

            HierarchyKeys(scene, child, childKey, outKeys);
        }
    }

    /// The guids a regenerated hierarchy keeps from the one it replaces: `previous` holds the old
    /// hierarchy's guid at each key (HierarchyKeys), and the model is built once to find each new
    /// node's key. A node whose place is new, or that a rename moved, gets a fresh guid. Empty
    /// `previous` leaves every guid fresh. False when the manifest does not read back.
    public static bool KeptEntityIds(Instance manifestInstance,
        Dictionary<string, Guid> previous, ModelEntityIds outIds)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(outIds);

        outIds.Root = Guid.Empty;
        outIds.Nodes.Clear();
        if (previous.Count == 0)
        {
            return true;
        }

        using Scene probe = new Scene(manifestInstance.Name);
        List<EntityHandle> nodes = [];
        if (!BuildModelScene(manifestInstance, probe, out EntityHandle root, null, nodes))
        {
            return false;
        }

        Dictionary<string, EntityHandle> keys = [];
        HierarchyKeys(probe, root, string.Empty, keys);
        Dictionary<Guid, Guid> byEntity = []; // the probe's guid -> the one to keep
        foreach (KeyValuePair<string, EntityHandle> pair in keys)
        {
            if (previous.TryGetValue(pair.Key, out Guid id))
            {
                byEntity[probe.GetEntityId(pair.Value)] = id;
            }
        }

        outIds.Root = byEntity.GetValueOrDefault(probe.GetEntityId(root));
        foreach (EntityHandle node in nodes)
        {
            outIds.Nodes.Add(byEntity.GetValueOrDefault(probe.GetEntityId(node)));
        }

        return true;
    }

    /// The guid of every entity in a model prefab, keyed as HierarchyKeys keys them: the payload's
    /// own guids (the instance's source ids), which a scene's placed instances refer to.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A spawned component's entity references are remapped by reflection; the "
        + "pipeline runs in the editor and the tools, which are not trimmed.")]
    public static Dictionary<string, Guid> PrefabEntityIds(Instance prefab)
    {
        ArgumentNullException.ThrowIfNull(prefab);

        Dictionary<string, Guid> ids = [];
        IStream? payload = prefab.ReadData("scene");
        if (payload == null)
        {
            return ids;
        }

        try
        {
            using Scene scratch = new Scene(prefab.Name);
            EntityHandle root = PrefabSpawn.Spawn(scratch, payload, prefab.Id);
            if (!root.IsAssigned)
            {
                return ids;
            }

            PrefabInstanceState? state = scratch.FindPrefabInstanceByRoot(scratch.GetEntityId(root));
            if (state == null)
            {
                return ids;
            }

            Dictionary<Guid, Guid> sourceOf = [];
            for (int i = 0; (i < state.LiveIds.Count) && (i < state.SourceIds.Count); i++)
            {
                sourceOf[state.LiveIds[i]] = state.SourceIds[i];
            }

            Dictionary<string, EntityHandle> keys = [];
            HierarchyKeys(scratch, root, string.Empty, keys);
            foreach (KeyValuePair<string, EntityHandle> pair in keys)
            {
                if (sourceOf.TryGetValue(scratch.GetEntityId(pair.Value), out Guid source))
                {
                    ids[pair.Key] = source;
                }
            }
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }

        return ids;
    }

    /// The guid of every entity in a saved model scene, keyed from its first root as HierarchyKeys
    /// keys them.
    public static Dictionary<string, Guid> SceneEntityIds(Instance sceneInstance)
    {
        ArgumentNullException.ThrowIfNull(sceneInstance);

        Dictionary<string, Guid> ids = [];
        using Scene scratch = new Scene(sceneInstance.Name);
        if (!SceneStorage.LoadScene(sceneInstance, scratch).IsOk || !scratch.FirstRoot.IsAssigned)
        {
            return ids;
        }

        Dictionary<string, EntityHandle> keys = [];
        HierarchyKeys(scratch, scratch.FirstRoot, string.Empty, keys);
        foreach (KeyValuePair<string, EntityHandle> pair in keys)
        {
            ids[pair.Key] = scratch.GetEntityId(pair.Value);
        }

        return ids;
    }

    /// The clip the animator starts on: the model's idle when it has one (a clip named Idle, or else
    /// one whose name contains it), else its first. The clips are the manifest's siblings; their
    /// names are the importer's, from the source's animation names.
    public static int RestingClip(Instance manifestInstance, ModelManifestSource manifest)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);
        ArgumentNullException.ThrowIfNull(manifest);

        int containing = -1;
        for (int i = 0; i < manifest.AnimationGuid.Count; i++)
        {
            foreach (Instance sibling in manifestInstance.OwningGroup.Instances)
            {
                if (sibling.Id != manifest.AnimationGuid[i])
                {
                    continue;
                }

                if (string.Equals(sibling.Name, "Idle", StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }

                if ((containing < 0)
                    && (sibling.Name.Contains("idle", StringComparison.OrdinalIgnoreCase)))
                {
                    containing = i;
                }
            }
        }

        return (containing >= 0) ? containing : 0;
    }

    /// What a finished model import generates, by its options (null is the defaults): the prefab
    /// unless GeneratePrefab is off, the scene when GenerateScene is on. Every host runs it once an
    /// import has landed, so a model imported anywhere gets the same assets; the editor adds its own
    /// effects (refreshing placed instances) around it. False, generating nothing, when `primary` is
    /// not a model manifest. A result's Instance is null when that one was not asked for, or failed
    /// (logged).
    public static bool GenerateForImport(Instance? primary, ImportOptions? options,
        out ModelPrefabResult outPrefab, out ModelPrefabResult outScene)
    {
        outPrefab = default;
        outScene = default;
        if ((primary == null)
            || !string.Equals(primary.TypeName, typeof(ModelManifestAsset).FullName,
                StringComparison.Ordinal))
        {
            return false;
        }

        bool wantPrefab = true;
        bool wantScene = false;
        if (options is ModelImportOptions modelOptions)
        {
            wantPrefab = modelOptions.GeneratePrefab;
            wantScene = modelOptions.GenerateScene;
        }

        if (wantPrefab)
        {
            outPrefab = GenerateModelPrefab(primary);
        }

        if (wantScene)
        {
            outScene = GenerateModelScene(primary);
        }

        return true;
    }

    /// Writes the model as "Prefab" beside its manifest, refreshing an existing one, its entities
    /// keeping their guids (KeptEntityIds).
    public static ModelPrefabResult GenerateModelPrefab(Instance manifestInstance)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);

        ModelPrefabResult result = default;
        string typeName = typeof(PrefabDocument).FullName ?? string.Empty;
        Instance? prefab = ExistingSibling(manifestInstance.OwningGroup, "Prefab", typeName,
            out string name);
        result.Regenerated = prefab != null;

        ModelEntityIds ids = new ModelEntityIds();
        if ((prefab != null) && !KeptEntityIds(manifestInstance, PrefabEntityIds(prefab), ids))
        {
            result.Regenerated = false;
            return result;
        }

        using Scene scene = new Scene(manifestInstance.Name);
        if (!BuildModelScene(manifestInstance, scene, out EntityHandle root, ids))
        {
            result.Regenerated = false;
            return result;
        }

        MemoryStream payload = new MemoryStream();
        if (!PrefabCapture.Capture(scene, root, payload).IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model prefab: capture failed for '{manifestInstance.Name}'");
            result.Regenerated = false;
            return result;
        }

        prefab ??= manifestInstance.OwningGroup.CreateInstance(name, typeName);
        if (prefab == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model prefab: could not create the 'Prefab' instance beside '{manifestInstance.Name}'");
            return result;
        }

        PrefabDocument doc = new PrefabDocument
        {
            Name = manifestInstance.Name,
        };
        if (!prefab.WriteObject(doc).IsOk
            || !prefab.WriteData("scene", payload.Bytes, StreamEncoding.Text).IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model prefab write failed for '{manifestInstance.Name}'");
            result.Regenerated = false;
            return result;
        }

        result.Instance = prefab;
        return result;
    }

    /// Writes the model as a standalone "Scene" beside its manifest, refreshing an existing one,
    /// its entities keeping their guids (KeptEntityIds).
    public static ModelPrefabResult GenerateModelScene(Instance manifestInstance)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);

        ModelPrefabResult result = default;
        string typeName = typeof(SceneDocument).FullName ?? string.Empty;
        Instance? sceneInstance = ExistingSibling(manifestInstance.OwningGroup, "Scene", typeName,
            out string name);
        result.Regenerated = sceneInstance != null;

        ModelEntityIds ids = new ModelEntityIds();
        if ((sceneInstance != null)
            && !KeptEntityIds(manifestInstance, SceneEntityIds(sceneInstance), ids))
        {
            result.Regenerated = false;
            return result;
        }

        using Scene scene = new Scene(manifestInstance.Name);
        if (!BuildModelScene(manifestInstance, scene, out _, ids))
        {
            result.Regenerated = false;
            return result;
        }

        sceneInstance ??= manifestInstance.OwningGroup.CreateInstance(name, typeName);
        if (sceneInstance == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model scene: could not create the 'Scene' instance beside '{manifestInstance.Name}'");
            return result;
        }

        if (!SceneStorage.SaveScene(scene, sceneInstance).IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model scene write failed for '{manifestInstance.Name}'");
            result.Regenerated = false;
            return result;
        }

        result.Instance = sceneInstance;
        return result;
    }

    /// Fills a mesh component's material list from the manifest.
    ///
    /// The manifest records the slots each mesh uses and its submeshes index THAT run, so an entity
    /// binds only the materials it draws rather than the model's whole table: a model sharing one
    /// table across thousands of nodes gave every one of them all of it. A mesh whose parts name no
    /// material has none (the default material draws it, not the model's first: a shadow plane drew
    /// the character's texture). Only a manifest recording no slot lists at all leaves the whole
    /// table, which is what its submeshes index.
    public static void BindMeshMaterials(ModelManifestSource manifest, int meshIndex,
        List<Ref<Material>> outMaterials)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(outMaterials);

        ReadOnlySpan<int> slots = manifest.MaterialSlotsOf(meshIndex);
        if (manifest.MeshSlotStart.Count == 0)
        {
            foreach (Guid g in manifest.MaterialGuid)
            {
                outMaterials.Add(new Ref<Material>(g));
            }

            return;
        }

        foreach (int slot in slots)
        {
            // An unresolvable slot stays an EMPTY ref rather than shifting the ones after it, which
            // would bind every later submesh to the wrong material.
            Guid resolved = ((slot >= 0) && (slot < manifest.MaterialGuid.Count))
                ? manifest.MaterialGuid[slot]
                : Guid.Empty;
            outMaterials.Add(new Ref<Material>(resolved));
        }
    }

    /// The skinned mesh entity under the skeleton's parent node at identity, or left where the file
    /// put it (ModelPlacement.SkinnedMeshParent says which).
    private static void PlaceInSkeletonSpace(Scene scene, ModelManifestSource manifest,
        List<ModelNode> nodes, List<EntityHandle> entities, EntityHandle root, int meshNode)
    {
        int parent = ModelPlacement.SkinnedMeshParent(nodes, manifest.SkeletonParentNode,
            meshNode);
        if ((parent == ModelPlacement.SkinnedMeshKeepsPlace) || (parent >= entities.Count))
        {
            return;
        }

        scene.SetParent(entities[meshNode], (parent >= 0) ? entities[parent] : root);
        scene.SetLocalTransform(entities[meshNode], new Transform());
    }

    /// The existing instance named `name` in the group when it is a `typeName`, else null; a same
    /// named instance of another type is left alone and "name.2" is used instead. `outName` is
    /// the name to create when none exists yet.
    private static Instance? ExistingSibling(Group group, string name, string typeName,
        out string outName)
    {
        outName = name;
        Instance? instance = group.GetInstance(name);
        if ((instance != null)
            && !string.Equals(instance.TypeName, typeName, StringComparison.Ordinal))
        {
            outName = $"{name}.2";
            instance = group.GetInstance(outName);
        }

        return instance;
    }
}

/// The guids a regenerated model hierarchy gives its entities: the root's and one per manifest
/// node, Guid.Empty for a fresh one.
public sealed class ModelEntityIds
{
    public Guid Root { get; set; }

    public List<Guid> Nodes { get; } = [];
}
