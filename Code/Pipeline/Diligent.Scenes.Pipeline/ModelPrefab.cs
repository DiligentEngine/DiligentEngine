using System;
using System.Collections.Generic;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Animation;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.ModelImporter;
using Diligent.Models.Resource;
using Diligent.Physics;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.Scenes.Resource;

namespace Diligent.Scenes.Pipeline;

/// A model manifest as a prefab or a scene: its node tree under one root, a mesh component per
/// meshed node with the manifest's materials, a cooked collider where the import made one, and, when
/// the model brought a skeleton, one skeletal animator on the root feeding every skinned mesh: its
/// resting clip when the model has clips, else none, the rig's rest pose (a skinned mesh fed nothing
/// draws its raw vertices). An unskinned mesh under a bone (a weapon in a hand) gets a bone
/// attachment on the nearest bone node above it (ModelPlacement.RigidMeshBone), so it moves with the
/// animation.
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
    /// not read back.
    public static bool BuildModelScene(Instance manifestInstance, Scene scene,
        out EntityHandle outRoot)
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
        bool hasCollision = manifest.CollisionGuid.Count != 0;
        RigidBodyComponentManager? rigidBodies =
            hasCollision ? scene.AddSystem<RigidBodyComponentManager>() : null;
        ColliderComponentManager? colliders =
            hasCollision ? scene.AddSystem<ColliderComponentManager>() : null;

        EntityHandle root = scene.CreateEntity(manifestInstance.Name);
        List<EntityHandle> entities = [];
        foreach (ModelNode node in nodes)
        {
            EntityHandle e = scene.CreateEntity(node.Name);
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

            if ((colliders != null) && (meshIndex < manifest.CollisionGuid.Count)
                && (manifest.CollisionGuid[meshIndex] != Guid.Empty))
            {
                ref ColliderComponent cc = ref colliders.Add(entities[i]);
                cc.Shape = ShapeKind.Cooked;
                cc.CollisionShape.SetId(manifest.CollisionGuid[meshIndex]);
            }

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

        if (rigidBodies != null)
        {
            bool anyCollider = false;
            foreach (Guid g in manifest.CollisionGuid)
            {
                anyCollider = anyCollider || (g != Guid.Empty);
            }

            if (anyCollider)
            {
                // A static body on the root, so the child colliders have something to hang off.
                ref RigidBodyComponent body = ref rigidBodies.Add(root);
                body.Motion = MotionKind.Static;
                body.Layer = PhysicsLayer.Static;
                body.HalfExtents = new Float3(0.01f, 0.01f, 0.01f);
            }
        }

        outRoot = root;
        return true;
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

    /// Writes the model as "Prefab" beside its manifest, refreshing an existing one.
    public static ModelPrefabResult GenerateModelPrefab(Instance manifestInstance)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);

        ModelPrefabResult result = default;
        using Scene scene = new Scene(manifestInstance.Name);
        if (!BuildModelScene(manifestInstance, scene, out EntityHandle root))
        {
            return result;
        }

        MemoryStream payload = new MemoryStream();
        if (!PrefabCapture.Capture(scene, root, payload).IsOk)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: model prefab: capture failed for '{manifestInstance.Name}'");
            return result;
        }

        Instance? prefab = SiblingInstance(manifestInstance.OwningGroup, "Prefab",
            typeof(PrefabDocument).FullName ?? string.Empty, out result.Regenerated);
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

    /// Writes the model as a standalone "Scene" beside its manifest, refreshing an existing one.
    public static ModelPrefabResult GenerateModelScene(Instance manifestInstance)
    {
        ArgumentNullException.ThrowIfNull(manifestInstance);

        ModelPrefabResult result = default;
        using Scene scene = new Scene(manifestInstance.Name);
        if (!BuildModelScene(manifestInstance, scene, out _))
        {
            return result;
        }

        Instance? sceneInstance = SiblingInstance(manifestInstance.OwningGroup, "Scene",
            typeof(SceneDocument).FullName ?? string.Empty, out result.Regenerated);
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

    /// The instance named `name` in the group, reused when it already is a `typeName`; a same named
    /// instance of another type is left alone and "name.2" is used instead.
    private static Instance? SiblingInstance(Group group, string name, string typeName,
        out bool regenerated)
    {
        Instance? instance = group.GetInstance(name);
        if ((instance != null)
            && !string.Equals(instance.TypeName, typeName, StringComparison.Ordinal))
        {
            string alternate = $"{name}.2";
            instance = group.GetInstance(alternate) ?? group.CreateInstance(alternate, typeName);
        }

        regenerated = instance != null;
        instance ??= group.CreateInstance(name, typeName);
        return instance;
    }
}
