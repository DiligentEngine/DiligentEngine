using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Animation;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.Models.Resource;
using Diligent.ModelImporter;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Pipeline;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// A model manifest rebuilt as its node tree on a private stage, each node's mesh bound by id with
/// its own materials, and a rigged model's animator with no clip so its skinned meshes draw in the
/// rig's rest pose.
public sealed class ModelManifestThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly EditorContext m_context;
    private bool m_spawned;

    public ModelManifestThumbnailGenerator(EditorContext context) => m_context = context;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("ModelManifestAsset");
    }

    public bool NeedsPrivateScene => true;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A model manifest asset is read by reflection; the editor is not trimmed.")]
    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene,
        ResourceManager resources, ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!m_spawned)
        {
            Instance? instance = ThumbnailStaging.SourceInstance(m_context, id);
            if (instance == null)
            {
                return ThumbnailStageStep.Failed;
            }

            MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
            if ((instance.ReadObject() is not ModelManifestAsset asset) || (meshes == null))
            {
                return ThumbnailStageStep.Failed;
            }

            ModelManifestSource manifest = asset.Manifest;
            EntityHandle root = scene.CreateEntity(instance.Name);
            List<EntityHandle> entities = [];
            List<EntityHandle> skinnedEntities = [];
            int nodeCount = manifest.NodeName.Count;
            for (int i = 0; i < nodeCount; i++)
            {
                EntityHandle entity = scene.CreateEntity(manifest.NodeName[i]);
                scene.SetLocalTransform(entity, new Transform(manifest.NodeTranslation[i],
                    manifest.NodeRotation[i], manifest.NodeScale[i]));
                entities.Add(entity);
            }

            for (int i = 0; i < nodeCount; i++)
            {
                int parentIndex = manifest.NodeParent[i];
                bool hasParent = (parentIndex >= 0) && (parentIndex < entities.Count);
                scene.SetParent(entities[i], hasParent ? entities[parentIndex] : root, false);

                int meshIndex = manifest.NodeMesh[i];
                if ((meshIndex < 0) || (meshIndex >= manifest.MeshGuid.Count))
                {
                    continue;
                }

                ref MeshComponent component = ref meshes.Add(entities[i]);
                component.Mesh.SetId(manifest.MeshGuid[meshIndex]);
                component.Materials ??= [];
                ModelPrefab.BindMeshMaterials(manifest, meshIndex, component.Materials);
            }

            // A skinned mesh in its skeleton's space, as the model's prefab puts it (after every
            // node has its parent, as a skeleton's parent may come later in the list).
            for (int i = 0; i < nodeCount; i++)
            {
                int meshIndex = manifest.NodeMesh[i];
                if ((meshIndex < 0) || (meshIndex >= manifest.MeshGuid.Count)
                    || (meshIndex >= manifest.MeshSkinned.Count)
                    || !manifest.MeshSkinned[meshIndex])
                {
                    continue;
                }

                skinnedEntities.Add(entities[i]);

                int parent = ModelPlacement.SkinnedMeshParent(manifest.NodeParent,
                    manifest.SkeletonParentNode, i);
                if (parent == ModelPlacement.SkinnedMeshKeepsPlace)
                {
                    continue;
                }

                scene.SetParent(entities[i], (parent >= 0) ? entities[parent] : root, false);
                scene.SetLocalTransform(entities[i], new Transform());
            }

            SkeletalAnimationComponentManager? animators =
                scene.GetSystem<SkeletalAnimationComponentManager>();
            if ((animators != null) && (manifest.SkeletonGuid != Guid.Empty)
                && (skinnedEntities.Count > 0))
            {
                ref SkeletalAnimationComponent animator = ref animators.Add(root);
                animator.Skeleton.SetId(manifest.SkeletonGuid);
                animator.MeshEntities ??= [];
                foreach (EntityHandle e in skinnedEntities)
                {
                    animator.MeshEntities.Add(new EntityRef(scene.GetEntityId(e)));
                }
            }

            SceneResolve.ResolveSceneResources(scene, resources);
            ThumbnailStaging.AddSun(scene);
            m_spawned = true;
        }

        if (!ThumbnailStaging.MeshRefsSettled(scene) || !ThumbnailStaging.PoseSkinnedMeshes(scene))
        {
            return ThumbnailStageStep.Pending;
        }

        scene.UpdateTransforms();
        ThumbnailStaging.FrameFromBounds(ThumbnailStaging.WorldMeshBounds(scene), ref outFraming);
        return ThumbnailStageStep.Ready;
    }

    /// The scene is per job.
    public void Unstage(Diligent.Scenes.Scene scene) => m_spawned = false;
}
