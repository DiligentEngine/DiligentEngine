using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Diligent.Animation;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Models.Resource;
using Diligent.ModelImporter;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Pipeline;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// A skeleton's bind pose as a mesh of bone octahedra, one per parented bone.
public sealed class SkeletonThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly ThumbnailStageEntities m_entities = new ThumbnailStageEntities();
    private Float4x4[] m_world = [];
    private Proxy<Skeleton> m_proxy;
    private StaticMesh? m_mesh;
    private Material? m_material;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("SkeletonAsset");
    }

    public bool NeedsPrivateScene => false;

    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene,
        ResourceManager resources, ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(resources);

        ref MeshComponent component = ref m_entities.Ensure(scene, "ThumbSkeleton");
        if (Unsafe.IsNullRef(ref component))
        {
            return ThumbnailStageStep.Failed;
        }

        m_proxy = resources.Bind<Skeleton>(id);
        Skeleton? skeleton = m_proxy.Get;
        if (skeleton == null)
        {
            return ThumbnailStaging.StepForPending(m_proxy);
        }

        int boneCount = skeleton.BoneCount;
        if (boneCount <= 0)
        {
            return ThumbnailStageStep.Failed;
        }

        if (m_world.Length < boneCount)
        {
            m_world = new Float4x4[boneCount];
        }

        // Empty is the bind pose.
        skeleton.ComputeWorldPoses(default, new Span<Float4x4>(m_world, 0, boneCount));

        // (head, tip) pairs, one per bone with a parent.
        List<Float3> segments = [];
        for (int b = 0; b < boneCount; b++)
        {
            Bone? bone = skeleton.GetBone(b);
            if ((bone == null) || (bone.ParentIndex < 0))
            {
                continue;
            }

            Float3 head = TranslationOf(m_world[bone.ParentIndex]);
            Float3 tip = TranslationOf(m_world[b]);
            if (Length(tip - head) >= 0.0005f)
            {
                segments.Add(head);
                segments.Add(tip);
            }
        }

        if (segments.Count == 0)
        {
            // A single root: a stub so the thumbnail is not blank.
            segments.Add(TranslationOf(m_world[0]) - new Float3(0, 0.05f, 0));
            segments.Add(TranslationOf(m_world[0]) + new Float3(0, 0.05f, 0));
        }

        m_mesh ??= new StaticMesh();
        m_mesh.ClearForReload();

        uint indexCount = (uint)(segments.Count / 2) * 24;
        m_mesh.Vertices.Capacity = System.Math.Max(m_mesh.Vertices.Capacity, (int)indexCount);
        m_mesh.Indices.Resize(indexCount);
        m_mesh.Indices.Resize(0);
        for (int i = 0; (i + 1) < segments.Count; i += 2)
        {
            _ = AppendBoneOctahedron(m_mesh, segments[i], segments[i + 1]);
        }

        m_mesh.GenerateNormals();
        m_mesh.GenerateTangents();
        _ = m_mesh.CalculateBounds();
        m_mesh.SubMeshes.Add(new SubMesh(0, (int)m_mesh.IndexCount, 0, PrimitiveType.Triangles));

        component.Mesh.SetId(Guid.Empty);
        component.Mesh.SetDirect(m_mesh);
        m_material ??= MaterialPresets.CreatePbr("ThumbSkeletonDefault");
        component.SetMaterial(m_material);

        Transform t = new Transform
        {
            Position = Float3.Zero - m_mesh.Bounds.Center(),
        };

        scene.SetLocalTransform(m_entities.Display, t);
        outFraming.Radius = System.Math.Max(Length(m_mesh.Bounds.Extents()), 0.05f);
        return ThumbnailStageStep.Ready;
    }

    public void Unstage(Diligent.Scenes.Scene scene)
    {
        ThumbnailStaging.ClearDisplayMesh(scene, m_entities.Display);
        m_proxy = default;
        m_entities.Deactivate(scene);
    }

    private static Float3 TranslationOf(Float4x4 world) =>
        new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);

    /// Eight facets: a short cap toward the parent joint, a long one toward the child.
    private static bool AppendBoneOctahedron(StaticMesh mesh, Float3 head, Float3 tip)
    {
        Float3 axis = tip - head;
        float length = Length(axis);
        if (length < 0.0005f)
        {
            return false;
        }

        Float3 direction = axis * (1.0f / length);
        Float3 up = (System.Math.Abs(direction.Y) < 0.95f)
            ? new Float3(0, 1, 0)
            : new Float3(1, 0, 0);
        Float3 side = Normalized(Cross(direction, up));
        Float3 binormal = Cross(direction, side);
        float radius = System.Math.Clamp(length * 0.12f, 0.002f, 0.08f);
        Float3 girdleCenter = head + (axis * 0.2f);
        Float3[] girdle =
        [
            girdleCenter + (side * radius), girdleCenter + (binormal * radius),
            girdleCenter - (side * radius), girdleCenter - (binormal * radius),
        ];

        for (int i = 0; i < 4; i++)
        {
            Float3 a = girdle[i];
            Float3 b = girdle[(i + 1) % 4];
            EmitTriangle(mesh, head, b, a);
            EmitTriangle(mesh, tip, a, b);
        }

        return true;
    }

    private static void EmitTriangle(StaticMesh mesh, Float3 a, Float3 b, Float3 c)
    {
        uint first = mesh.VertexCount;
        foreach (Float3 p in (Float3[])[a, b, c])
        {
            StaticMeshVertex vertex = new StaticMeshVertex
            {
                Position = p,
                Normal = new Float3(0, 1, 0),
                TexCoord = new Float2(0, 0),
                Color = 0xFFFFFFFF,
                Tangent = new Float4(1, 0, 0, 1),
            };

            mesh.Vertices.Add(vertex);
        }

        mesh.Indices.AddTriangle(first, first + 1, first + 2);
    }
}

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
