using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Geometry.Pipeline;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Core;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter;

/// Cooking a whole loaded model into a content database.
///
/// Everything a model carries becomes its own instance, and a MANIFEST records their identities plus
/// the node hierarchy. The runtime binds the manifest, which pulls the meshes and materials in
/// behind it and spawns the hierarchy the file described.
///
/// Hierarchy PRESERVING, deliberately: a node becomes an entity rather than every mesh being merged
/// into one, so what the author built is what arrives.
public static class ModelCook
{
    /// Whether a mesh carries skinning at all.
    public static bool IsSkinned(ModelMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        ReadOnlySpan<VertexElement> elements = mesh.VertexElements;
        for (int i = 0; i < elements.Length; i++)
        {
            if (elements[i].Semantic == VertexSemantic.Joints)
            {
                return true;
            }
        }

        return false;
    }

    /// Cooks the model and writes the manifest's identity, which is what to bind at runtime.
    ///
    /// The prefix namespaces every instance created, so two models in one database cannot collide
    /// over a name they happen to share.
    ///
    /// It only reads `model`, so a worker may cook a model the main thread reads too (the import
    /// window's preview cooks the model the importer read). `cancel` (none: never) is checked
    /// between textures, clips and meshes: once cancelled it returns ErrorCode.Cancelled, what it
    /// made so far left in outDb for its owner to discard.
    public static Result<Guid> Cook(Models.Model model, ContentDatabase outDb, string namePrefix,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outDb);

        Group? root = outDb.RootGroup;
        if (root == null)
        {
            return Result<Guid>.Fail(ErrorCode.Unknown);
        }

        // The model space box from the meshes' own (the loaders work each out), worked out here
        // rather than written into the model, which another thread may be reading.
        ModelManifestSource manifest = new ModelManifestSource();
        bool any = false;
        foreach (ModelMesh mesh in model.Meshes)
        {
            if (mesh == null)
            {
                continue;
            }

            manifest.BoundsMin = any ? Min(manifest.BoundsMin, mesh.Bounds.Min) : mesh.Bounds.Min;
            manifest.BoundsMax = any ? Max(manifest.BoundsMax, mesh.Bounds.Max) : mesh.Bounds.Max;
            any = true;
        }

        List<Guid> textureGuids = [];
        ModelCookTextures.Cook(model, root, namePrefix, textureGuids, cancel);
        if (cancel.IsCancellationRequested)
        {
            return Result<Guid>.Fail(ErrorCode.Cancelled);
        }

        ModelCookMaterials.Cook(model, root, namePrefix, textureGuids, manifest.MaterialGuid,
            manifest.MaterialAlbedo);

        // The skeleton and its animations, from the FIRST skin. A model with several is rare and
        // would need a manifest that can carry more than one.
        Dictionary<int, int> boneToJoint = [];
        bool hasSkin = !model.Skins.IsEmpty;
        if (hasSkin)
        {
            Result cooked = CookSkeletonAndAnimations(model, root, namePrefix, boneToJoint,
                manifest, cancel);
            if (!cooked.IsOk)
            {
                return Result<Guid>.Fail(cooked.Error);
            }
        }

        Result meshes = CookMeshes(model, root, namePrefix, hasSkin, manifest, cancel);
        if (!meshes.IsOk)
        {
            return Result<Guid>.Fail(meshes.Error);
        }

        CookNodes(model, manifest);

        string manifestName = root.UniqueInstanceName($"{namePrefix}.model");
        Instance? manifestInstance = root.CreateInstance(manifestName,
            "Diligent.Models.Resource.ModelManifestSource");
        if (manifestInstance == null)
        {
            return Result<Guid>.Fail(ErrorCode.Unknown);
        }

        Result written = manifestInstance.WriteObject(manifest);
        if (!written.IsOk)
        {
            return Result<Guid>.Fail(written.Error);
        }

        return Result<Guid>.Ok(manifestInstance.Id);
    }

    private static Result CookSkeletonAndAnimations(Models.Model model, Group root, string namePrefix,
        Dictionary<int, int> boneToJoint, ModelManifestSource manifest, CancellationToken cancel)
    {
        ModelSkin skin = model.Skins[0];

        // The skin's, then the bones it hangs from.
        List<int> joints = [];
        AnimConvert.SkeletonJoints(model, skin, joints);
        AnimConvert.BuildBoneToJoint(CollectionsMarshal.AsSpan(joints), boneToJoint);
        manifest.SkeletonParentNode = AnimConvert.SkeletonParentNode(model, CollectionsMarshal.AsSpan(joints));

        SkeletonAsset skeletonAsset = new SkeletonAsset();
        AnimConvert.SkeletonFromModel(model, skin, CollectionsMarshal.AsSpan(joints), boneToJoint,
            skeletonAsset.Source);

        // Every name unique in the group, as the textures' and materials' are: a file can call its
        // mesh, its texture and its material the same (some exports do), and CreateInstance hands
        // back the instance a name already has.
        string skeletonName = root.UniqueInstanceName($"{namePrefix}.skeleton");
        Instance? skeletonInstance = root.CreateInstance(skeletonName,
            "Diligent.Animation.Resource.SkeletonSource");
        if (skeletonInstance != null)
        {
            AssetBuildContext context = new AssetBuildContext
            {
                Output = skeletonInstance,
            };

            if (new SkeletonAssetBuilder().Build(skeletonAsset, context).IsOk)
            {
                manifest.SkeletonGuid = skeletonInstance.Id;
            }
        }

        AnimationClipAssetBuilder clipBuilder = new AnimationClipAssetBuilder();
        ReadOnlySpan<ModelAnimation> animations = model.Animations;
        for (int a = 0; a < animations.Length; a++)
        {
            if (cancel.IsCancellationRequested)
            {
                return ErrorCode.Cancelled;
            }

            string clipName = ImportedNames.ForAsset(animations[a].Name, "anim", a);
            string qualified = $"{namePrefix}.{clipName}";

            AnimationClipAsset clipAsset = new AnimationClipAsset();
            AnimConvert.ClipFromModel(animations[a], boneToJoint, qualified, clipAsset.Source,
                manifest.SkeletonParentNode);

            Instance? clipInstance = root.CreateInstance(root.UniqueInstanceName(qualified),
                "Diligent.Animation.Resource.AnimationClipSource");
            if (clipInstance == null)
            {
                continue;
            }

            AssetBuildContext context = new AssetBuildContext
            {
                Output = clipInstance,
            };

            if (clipBuilder.Build(clipAsset, context).IsOk)
            {
                manifest.AnimationGuid.Add(clipInstance.Id);
            }
        }

        return Result.Ok;
    }

    private static Result CookMeshes(Models.Model model, Group root, string namePrefix, bool hasSkin,
        ModelManifestSource manifest, CancellationToken cancel)
    {
        StaticMeshAssetBuilder staticBuilder = new StaticMeshAssetBuilder();
        SkinnedMeshAssetBuilder skinnedBuilder = new SkinnedMeshAssetBuilder();

        ReadOnlySpan<ModelMesh> meshes = model.Meshes;
        for (int i = 0; i < meshes.Length; i++)
        {
            if (cancel.IsCancellationRequested)
            {
                return ErrorCode.Cancelled;
            }

            ModelMesh mesh = meshes[i];
            bool skinned = IsSkinned(mesh) && hasSkin;

            string meshName = ImportedNames.ForAsset(mesh.Name, "mesh", i);

            Instance? instance = root.CreateInstance(
                root.UniqueInstanceName($"{namePrefix}.{meshName}"),
                skinned ? "Diligent.Geometry.SkinnedMeshSource"
                    : "Diligent.Geometry.StaticMeshSource");
            if (instance == null)
            {
                return ErrorCode.Unknown;
            }

            AssetBuildContext context = new AssetBuildContext
            {
                Output = instance,
            };

            Result built;
            if (skinned)
            {
                SkinnedMeshAsset asset = new SkinnedMeshAsset();
                MeshConvert.SkinnedFromModel(mesh, 0, asset.Source);
                built = skinnedBuilder.Build(asset, context);
            }
            else
            {
                StaticMeshAsset asset = new StaticMeshAsset();
                MeshConvert.StaticFromModel(mesh, asset.Source);
                built = staticBuilder.Build(asset, context);
            }

            if (!built.IsOk)
            {
                return built;
            }

            manifest.MeshGuid.Add(instance.Id);
            manifest.MeshSkinned.Add(skinned);

            // ONE material per mesh, taken from the first submesh, which is what a manifest can
            // carry: a mesh with several materials keeps them in its own submesh table.
            ReadOnlySpan<ModelMeshPart> parts = mesh.Parts;
            manifest.MeshMaterial.Add(parts.IsEmpty ? -1 : parts[0].MaterialIndex);
            List<int> slots = [];
            MeshConvert.CollectMaterialSlots(mesh, slots);
            manifest.AddMeshMaterialSlots(CollectionsMarshal.AsSpan(slots));
        }

        return Result.Ok;
    }

    private static void CookNodes(Models.Model model, ModelManifestSource manifest)
    {
        ReadOnlySpan<ModelBone> bones = model.Bones;
        for (int i = 0; i < bones.Length; i++)
        {
            ModelBone bone = bones[i];
            manifest.NodeName.Add(bone.Name);
            manifest.NodeParent.Add(bone.ParentIndex);
            manifest.NodeTranslation.Add(bone.Translation);
            manifest.NodeRotation.Add(bone.Rotation);
            manifest.NodeScale.Add(bone.Scale);
            manifest.NodeMesh.Add(bone.MeshIndex);
        }
    }
}
