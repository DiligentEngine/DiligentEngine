using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Materials.Pipeline;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;

namespace Diligent.ModelImporter;

/// Fanning a model's materials out as material assets.
///
/// EVERY authored texture is wired into the material's own source rather than only the albedo, so a
/// material picked straight out of the browser renders fully textured instead of only looking right
/// when a model spawns it.
internal static class ModelImportMaterials
{
    private const string AssetTypeName = "Diligent.Materials.Pipeline.MaterialAsset";

    public static void Import(Models.Model model, Group group, List<Guid> textureGuids,
        Dictionary<ulong, Guid> alphaCopies, ModelManifestSource manifest, List<string> claimed,
        List<DeferredImportWrite>? deferredWrites, ImportOptions options)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(textureGuids);
        ArgumentNullException.ThrowIfNull(alphaCopies);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);

        Dictionary<ulong, Guid> bakedPacked = [];

        ReadOnlySpan<ModelMaterial> materials = model.Materials;
        for (int i = 0; i < materials.Length; i++)
        {
            ModelMaterial material = materials[i];
            string materialName = ImportedNames.ForAsset(material.Name, "mat", i);

            if (!options.SelectionEnabled(ImportResourceKind.Material, materialName))
            {
                // Deselected, but the slots still HOLD: a submesh names its material by index, and
                // dropping the entry would point every later mesh at the wrong one.
                manifest.MaterialGuid.Add(Guid.Empty);
                manifest.MaterialAlbedo.Add(Guid.Empty);
                continue;
            }

            // On the built-in its shading model names, every texture it reads wired in; a format's
            // separate metal and rough maps baked into one packed texture asset here, once a pair.
            MaterialAsset asset = new MaterialAsset();
            ModelMaterialBuild.Build(model, material, materialName, textureGuids,
                (roughIndex, metalIndex) => ModelImportTextures.GetOrBakePacked(model, group,
                    bakedPacked, roughIndex, metalIndex, claimed, deferredWrites),
                asset);

            // An alpha tested material reads the copy of its base colour that keeps its own
            // cutoff's coverage, where the texture's asset keeps another's or none
            // (ModelImportTextures.Import).
            int albedoIndex = material.BaseColorTextureIndex;
            Guid albedo = ((albedoIndex >= 0) && (albedoIndex < textureGuids.Count))
                ? textureGuids[albedoIndex]
                : Guid.Empty;
            if ((albedoIndex >= 0)
                && (ModelTextureClassify.BaseColorAlphaUse(material) == BaseAlphaUse.Tested)
                && alphaCopies.TryGetValue(
                    ModelTextureClassify.AlphaCopyKey(albedoIndex,
                        ModelTextureClassify.AlphaCutoffStep(material.AlphaCutoff)),
                    out Guid copy))
            {
                for (int slot = 0; slot < asset.Source.TextureSlots.Count; slot++)
                {
                    if (string.Equals(asset.Source.TextureSlots[slot], "AlbedoMap",
                        StringComparison.Ordinal))
                    {
                        asset.Source.TextureIds[slot] = copy;
                    }
                }

                albedo = copy;
            }

            Instance? instance = ClaimedInstances.Claim(group,
                options.SelectionName(ImportResourceKind.Material, materialName), AssetTypeName,
                claimed);
            if ((instance == null) || !instance.WriteObject(asset).IsOk)
            {
                manifest.MaterialGuid.Add(Guid.Empty);
                manifest.MaterialAlbedo.Add(Guid.Empty);
                continue;
            }

            manifest.MaterialGuid.Add(instance.Id);
            manifest.MaterialAlbedo.Add(albedo);
        }
    }
}
