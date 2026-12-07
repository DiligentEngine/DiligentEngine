using System;
using Diligent.Animation;
using Diligent.Content;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Textures.Resource;

namespace Diligent.Models.Resource;

/// Assembles a cooked manifest into a runtime model, resolving every leaf through the
/// manager.
///
/// SYNCHRONOUS: those binds ARE the model's dependency edges, and an edge is the manager's to
/// write on the thread that owns it. Each leaf still loads asynchronously on its own.
public sealed class ModelFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<ModelResource>();

    public Type CookedType => typeof(ModelManifestSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not a model, rather than a model that
        // failed to read. The Beef deleted what it had read on both paths; here the cast is the
        // whole check.
        if (instance.ReadObject() is not ModelManifestSource source)
        {
            return null;
        }

        ModelResource model = new ModelResource
        {
            BoundsMin = source.BoundsMin,
            BoundsMax = source.BoundsMax,
        };
        source.FillNodes(model.Nodes);
        model.MeshSkinned.AddRange(source.MeshSkinned);
        model.MeshMaterial.AddRange(source.MeshMaterial);

        // The per mesh slots, which the submeshes index: dropped, a user of the model could
        // only bind the whole list to every mesh and draw a part in another's material.
        model.MeshMaterialSlot.AddRange(source.MeshMaterialSlot);
        model.MeshSlotStart.AddRange(source.MeshSlotStart);
        model.MeshSlotCount.AddRange(source.MeshSlotCount);

        BindMeshes(manager, source, model);
        BindSkeletonAndClips(manager, source, model);
        BindMaterials(manager, source, model);
        return model;
    }

    /// A skinned mesh binds as the skinned type and is kept as the base one: the renderer asks
    /// whether it is skinned and uploads the skin stream, so storing it twice would be two
    /// answers to one question.
    private static void BindMeshes(ResourceManager manager, ModelManifestSource source,
        ModelResource model)
    {
        for (int i = 0; i < source.MeshGuid.Count; i++)
        {
            bool skinned = (i < source.MeshSkinned.Count) && source.MeshSkinned[i];
            model.Meshes.Add(skinned
                ? new Proxy<StaticMesh>(manager.Bind<SkinnedMesh>(source.MeshGuid[i]).Handle)
                : manager.Bind<StaticMesh>(source.MeshGuid[i]));
        }
    }

    private static void BindSkeletonAndClips(ResourceManager manager, ModelManifestSource source,
        ModelResource model)
    {
        // A nil id is a model with no skin, which is most of them.
        if (source.SkeletonGuid != Guid.Empty)
        {
            model.Skeleton = manager.Bind<Skeleton>(source.SkeletonGuid);
        }

        model.SkeletonParentNode = source.SkeletonParentNode;

        foreach (Guid id in source.AnimationGuid)
        {
            if (id != Guid.Empty)
            {
                model.Animations.Add(manager.Bind<AnimationClip>(id));
            }
        }
    }

    /// The albedo is wired in as the MATERIAL'S OWN default rather than assigned per instance,
    /// because the renderer reads a material's defaults when it builds the instance: setting
    /// it here means every mesh drawing with this material already has it.
    private static void BindMaterials(ResourceManager manager, ModelManifestSource source,
        ModelResource model)
    {
        for (int i = 0; i < source.MaterialGuid.Count; i++)
        {
            Proxy<Material> material = manager.Bind<Material>(source.MaterialGuid[i]);
            model.Materials.Add(material);

            if ((material.Get == null) || (i >= source.MaterialAlbedo.Count)
                || (source.MaterialAlbedo[i] == Guid.Empty))
            {
                continue;
            }

            Proxy<Texture> albedo = manager.Bind<Texture>(source.MaterialAlbedo[i]);

            // Still decoding, or failed: the slot stays unbound and the recorded edge brings
            // this material back once the texture settles.
            if ((albedo.Get == null) || !albedo.Get.View.IsValid)
            {
                continue;
            }

            // The material holds the texture whose view it draws with: the model's build bound
            // it, so without the hold the texture would go with the model while the material,
            // used elsewhere, still draws with its view.
            //
            // HANDED OVER rather than shared. The Beef's ResourceHold was a shared object and
            // the factory released its own share after the material took one; C#'s has one
            // owner, which is the material, so there is nothing left here to give back.
            material.Get.SetDefaultTexture("AlbedoMap", albedo.Get.View,
                new ResourceHold(albedo.Handle));
        }
    }
}
