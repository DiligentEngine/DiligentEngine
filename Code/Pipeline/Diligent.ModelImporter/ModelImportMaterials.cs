using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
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

    /// `before` is the manifest an earlier import of the model wrote, null for a first import:
    /// a material the user has changed since it wrote it is kept rather than written over.
    public static void Import(Models.Model model, Group group, List<Guid> textureGuids,
        Dictionary<ulong, Guid> alphaCopies, ModelManifestAsset manifestAsset,
        ModelManifestAsset? before, List<string> claimed,
        List<DeferredImportWrite>? deferredWrites, ImportOptions options, string fileName)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(textureGuids);
        ArgumentNullException.ThrowIfNull(alphaCopies);
        ArgumentNullException.ThrowIfNull(manifestAsset);
        ArgumentNullException.ThrowIfNull(options);

        ModelManifestSource manifest = manifestAsset.Manifest;
        List<ulong> written = manifestAsset.MaterialWritten;
        int kept = 0;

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
                written.Add(0);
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
            if (instance == null)
            {
                manifest.MaterialGuid.Add(Guid.Empty);
                manifest.MaterialAlbedo.Add(Guid.Empty);
                written.Add(0);
                continue;
            }

            if (ChangedSinceImport(instance, asset, before, out ulong recorded))
            {
                kept++;
                manifest.MaterialGuid.Add(instance.Id);
                manifest.MaterialAlbedo.Add(albedo);
                written.Add(recorded);
                continue;
            }

            if (!instance.WriteObject(asset).IsOk)
            {
                manifest.MaterialGuid.Add(Guid.Empty);
                manifest.MaterialAlbedo.Add(Guid.Empty);
                written.Add(0);
                continue;
            }

            manifest.MaterialGuid.Add(instance.Id);
            manifest.MaterialAlbedo.Add(albedo);
            written.Add(FileHash(instance));
        }

        if (kept > 0)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Import: '{fileName}': kept {kept} material(s) changed since the last import");
        }
    }

    /// Whether a material an earlier import wrote has been changed since, which a re-import keeps:
    /// its file no longer matches the hash that import recorded for it. A manifest from before the
    /// record has none, and then a shader other than the one this import chooses is the change: a
    /// model file names no shader, so only someone choosing one put it there. `recorded` is what to
    /// carry forward for a kept material.
    private static bool ChangedSinceImport(Instance instance, MaterialAsset imported,
        ModelManifestAsset? before, out ulong recorded)
    {
        recorded = 0;
        if ((before == null) || !instance.StatEnvelope(out _))
        {
            return false; // new to this import: nothing of the user's to keep
        }

        int index = before.Manifest.MaterialGuid.IndexOf(instance.Id);
        if ((index >= 0) && (index < before.MaterialWritten.Count)
            && (before.MaterialWritten[index] != 0))
        {
            recorded = before.MaterialWritten[index];
            return FileHash(instance) != recorded;
        }

        if (instance.ReadObject() is not MaterialAsset current)
        {
            return false;
        }

        return (current.Source.ShaderId != imported.Source.ShaderId)
            || !string.Equals(current.Source.ShaderName, imported.Source.ShaderName,
                StringComparison.Ordinal);
    }

    /// A hash of an instance's file as it is on disk.
    private static ulong FileHash(Instance instance)
    {
        IStream? envelope = instance.OpenEnvelope();
        if (envelope == null)
        {
            return 0;
        }

        byte[] chunk = new byte[16384];
        ulong hash = Hashing.HashBytes(default);
        while (true)
        {
            int read = envelope.Read(chunk);
            if (read <= 0)
            {
                break;
            }

            hash = Hashing.HashBytes(chunk.AsSpan(0, read), hash);
        }

        (envelope as IDisposable)?.Dispose();
        return hash;
    }
}
