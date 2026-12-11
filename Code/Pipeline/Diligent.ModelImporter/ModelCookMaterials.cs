using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Materials.Pipeline;
using Diligent.Models;
using Diligent.Pipeline.Core;

namespace Diligent.ModelImporter;

/// Cooking a model's materials into the output database.
internal static class ModelCookMaterials
{
    /// Cooks every material, recording its identity and its albedo texture's.
    ///
    /// The lists stay parallel to the model's own, an empty identity marking one that failed,
    /// because a mesh refers to its material by index.
    public static void Cook(Models.Model model, Group root, string namePrefix, List<Guid> textureGuids,
        List<Guid> outMaterialGuids, List<Guid> outAlbedoGuids)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(textureGuids);
        ArgumentNullException.ThrowIfNull(outMaterialGuids);
        ArgumentNullException.ThrowIfNull(outAlbedoGuids);

        MaterialAssetBuilder builder = new MaterialAssetBuilder();

        // Materials in one model often share the same pair of separate maps, so a bake is cached by
        // the pair rather than repeated per material.
        Dictionary<ulong, Guid> bakedPacked = [];

        ReadOnlySpan<ModelMaterial> materials = model.Materials;
        for (int i = 0; i < materials.Length; i++)
        {
            ModelMaterial material = materials[i];
            string materialName = ImportedNames.ForAsset(material.Name, "mat", i);

            // On the built-in its shading model names, every texture it reads wired in; a format's
            // separate metal and rough maps baked into one packed texture product, once a pair.
            MaterialAsset asset = new MaterialAsset();
            ModelMaterialBuild.Build(model, material, $"{namePrefix}.{materialName}", textureGuids,
                (roughIndex, metalIndex) =>
                    PackedProduct(model, root, namePrefix, bakedPacked, roughIndex, metalIndex),
                asset);

            string name = root.UniqueInstanceName($"{namePrefix}.{materialName}");
            Instance? instance = root.CreateInstance(name,
                "Diligent.Materials.Resource.MaterialSource");
            if (instance == null)
            {
                outMaterialGuids.Add(Guid.Empty);
                outAlbedoGuids.Add(Guid.Empty);
                continue;
            }

            AssetBuildContext context = new AssetBuildContext
            {
                Output = instance,
            };

            outMaterialGuids.Add(builder.Build(asset, context).IsOk ? instance.Id : Guid.Empty);

            int albedoIndex = material.BaseColorTextureIndex;
            outAlbedoGuids.Add(((albedoIndex >= 0) && (albedoIndex < textureGuids.Count))
                ? textureGuids[albedoIndex]
                : Guid.Empty);
        }
    }

    /// A format's separate metal and rough maps baked into one packed texture product, once a pair
    /// (materials in one model often share the same pair).
    private static Guid PackedProduct(Models.Model model, Group root, string namePrefix,
        Dictionary<ulong, Guid> bakedPacked, int roughIndex, int metalIndex)
    {
        ulong key = ((ulong)(uint)roughIndex << 32) | (uint)metalIndex;
        if (bakedPacked.TryGetValue(key, out Guid cached))
        {
            return cached;
        }

        Guid packed = ModelCookTextures.CookPacked(model, root, namePrefix, roughIndex,
            metalIndex);
        bakedPacked[key] = packed;
        return packed;
    }
}
