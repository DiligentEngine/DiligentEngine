using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.Models;
using Diligent.Pipeline.Importer;
using Diligent.Textures.Pipeline;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.ModelImporter;

/// Fanning a model's images out as texture ASSETS, which the cook then compresses and mips.
///
/// The loaders decode most images already, whether one came from a file beside the model or from a
/// buffer inside it, so an embedded texture and an external one arrive here the same way: as pixels
/// that travel in the asset's own sidecar stream.
///
/// A GPU READY container is the exception. The loaders leave a DDS on disk, and it becomes a FILE
/// BACKED asset instead, so the cook passes its block compressed levels through rather than
/// embedding pixels that were decoded only to be encoded again.
internal static class ModelImportTextures
{
    private const string AssetTypeName = "Diligent.Textures.Pipeline.TextureAsset";

    /// One identity per model texture, EMPTY where the image was unusable or deselected.
    ///
    /// The list stays parallel to the model's own, index for index, because a material names its
    /// textures by that index and a hole in the list would shift every later one.
    ///
    /// A base colour that materials test at more than one cutoff, or that one blends with, also
    /// gets a copy per other cutoff keeping that cutoff's coverage (`outAlphaCopies`, by
    /// ModelTextureClassify.AlphaCopyKey): a masked material reads the copy for its cutoff, the rest
    /// the texture's own asset.
    public static void Import(Models.Model model, ImportContext context, bool sidecarsCopied,
        Group group, ImportOptions options, List<Guid> outGuids,
        Dictionary<ulong, Guid> outAlphaCopies, List<string> claimed,
        List<DeferredImportWrite>? deferredWrites)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(outGuids);
        ArgumentNullException.ThrowIfNull(outAlphaCopies);

        // Colour space follows USAGE: a data map stays linear, since sRGB decoding one corrupts its
        // values, and a flat normal would arrive bent.
        List<bool> linear = [];
        ModelTextureClassify.LinearTextures(model, linear);
        List<bool> normal = [];
        ModelTextureClassify.NormalTextures(model, normal);

        // What the base colour's materials need of its alpha.
        List<TextureAlphaUses> alpha = [];
        ModelTextureClassify.ClassifyBaseColorAlpha(model, alpha);

        ReadOnlySpan<ModelTexture> textures = model.Textures;
        for (int i = 0; i < textures.Length; i++)
        {
            ModelTexture texture = textures[i];
            TextureAlphaUses? uses = (i < alpha.Count) ? alpha[i] : null;
            byte ownCutoff = (uses != null) ? uses.OwnCutoff : (byte)0;
            bool isNormal = (i < normal.Count) && normal[i];
            bool isLinear = (i < linear.Count) && linear[i];
            bool usable = (texture != null) && !texture.Data.IsEmpty && (texture.Width > 0)
                && (texture.Height > 0)
                && (texture.DataSize == texture.Width * texture.Height * 4);
            if (!usable)
            {
                // A texture the loader left ON DISK becomes a file backed asset; anything else was
                // simply unusable, so dependents wire nothing.
                Instance? fileBacked = ((texture != null) && (texture.SourceFile.Length != 0))
                    ? ImportFileBacked(texture, i, isNormal, isLinear, ownCutoff, string.Empty,
                        context, sidecarsCopied, group, options, claimed, deferredWrites)
                    : null;
                outGuids.Add((fileBacked != null) ? fileBacked.Id : Guid.Empty);
                if ((fileBacked != null) && (uses != null))
                {
                    foreach (byte cutoff in uses.Cutoffs)
                    {
                        if (cutoff == ownCutoff)
                        {
                            continue;
                        }

                        string suffix = ModelTextureClassify.AlphaCopySuffix(cutoff);
                        Instance? copy = ImportFileBacked(texture!, i, isNormal, isLinear, cutoff,
                            suffix, context, sidecarsCopied, group, options, claimed,
                            deferredWrites);
                        if (copy != null)
                        {
                            outAlphaCopies[ModelTextureClassify.AlphaCopyKey(i, cutoff)] = copy.Id;
                        }
                    }
                }

                continue;
            }

            string textureName = ImportedNames.ForTexture(texture!, i);
            if (!options.SelectionEnabled(ImportResourceKind.Texture, textureName))
            {
                outGuids.Add(Guid.Empty);
                continue;
            }

            // The texture's own asset (keeping `ownCutoff`'s coverage, or none), then a copy per
            // other cutoff its materials test at.
            outGuids.Add(ImportEmbedded(texture!, textureName, isLinear, ownCutoff, string.Empty,
                group, options, claimed, deferredWrites));
            if (uses != null)
            {
                foreach (byte cutoff in uses.Cutoffs)
                {
                    if (cutoff == ownCutoff)
                    {
                        continue;
                    }

                    Guid copy = ImportEmbedded(texture!, textureName, isLinear, cutoff,
                        ModelTextureClassify.AlphaCopySuffix(cutoff), group, options, claimed,
                        deferredWrites);
                    if (copy != Guid.Empty)
                    {
                        outAlphaCopies[ModelTextureClassify.AlphaCopyKey(i, cutoff)] = copy;
                    }
                }
            }
        }
    }

    /// Bakes ONE packed metal and roughness texture from a format that supplied the two separately,
    /// returning its identity or an empty one when there was nothing to bake.
    ///
    /// Cached by the PAIR rather than per material, since materials in one model routinely share the
    /// same two maps and baking is not cheap.
    public static Guid GetOrBakePacked(Models.Model model, Group group, Dictionary<ulong, Guid> cache,
        int roughnessIndex, int metalnessIndex, List<string> claimed,
        List<DeferredImportWrite>? deferredWrites)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(cache);

        ulong key = ((ulong)(uint)roughnessIndex << 32) | (uint)metalnessIndex;
        if (cache.TryGetValue(key, out Guid hit))
        {
            return hit;
        }

        List<byte> pixels = [];
        PackedMetallicRoughness.Bake(model, roughnessIndex, metalnessIndex, pixels,
            out uint width, out uint height);
        if (pixels.Count == 0)
        {
            cache[key] = Guid.Empty;
            return Guid.Empty;
        }

        TextureAsset asset = new TextureAsset
        {
            EmbeddedWidth = width,
            EmbeddedHeight = height,

            // A data map.
            ColorSpace = ImageColorSpace.Linear,
            GenerateMipmaps = true,
        };

        string name = $"mr.packed.{roughnessIndex}.{metalnessIndex}";
        Instance? instance = ClaimedInstances.Claim(group, name, AssetTypeName, claimed);
        if ((instance == null) || !instance.WriteObject(asset).IsOk)
        {
            cache[key] = Guid.Empty;
            return Guid.Empty;
        }

        if (deferredWrites != null)
        {
            // Baked HERE rather than borrowed from the model, so the deferred write owns the bytes
            // and outlives this call.
            DeferredImportWrite write = new DeferredImportWrite
            {
                Instance = instance,
                StreamName = TextureAssetBuilder.EmbeddedStreamName,
            };
            write.Owned.AddRange(pixels);
            deferredWrites.Add(write);
        }
        else if (!instance.WriteData(TextureAssetBuilder.EmbeddedStreamName,
            CollectionsMarshal.AsSpan(pixels)).IsOk)
        {
            cache[key] = Guid.Empty;
            return Guid.Empty;
        }

        cache[key] = instance.Id;
        return instance.Id;
    }

    /// Whether a uri is MODEL RELATIVE, meaning no root, no drive and no step upwards.
    ///
    /// Such a uri keeps its path under the sources tree, the way the glTF sidecar copy lays files
    /// out, so "textures/shared/x.dds" stays where the model expects it. Anything else, such as a
    /// container's resolved absolute path, lands flat under its file name.
    private static bool IsModelRelativeUri(ReadOnlySpan<char> uri)
    {
        if (uri.IsEmpty || (uri[0] == '/') || (uri[0] == '\\'))
        {
            return false;
        }

        if ((uri.Length >= 2) && (uri[1] == ':'))
        {
            // A drive.
            return false;
        }

        for (int k = 0; (k + 1) < uri.Length; k++)
        {
            if ((uri[k] == '.') && (uri[k + 1] == '.'))
            {
                return false;
            }
        }

        return true;
    }

    /// The texture's own asset, or a copy of it keeping another cutoff's coverage: the Beef's nested
    /// function, which a span field keeps from being one here.
    private static Guid ImportEmbedded(ModelTexture texture, string textureName, bool isLinear,
        byte cutoff, string suffix, Group group, ImportOptions options, List<string> claimed,
        List<DeferredImportWrite>? deferredWrites)
    {
        TextureAsset asset = new TextureAsset
        {
            EmbeddedWidth = (uint)texture.Width,
            EmbeddedHeight = (uint)texture.Height,
            ColorSpace = isLinear ? ImageColorSpace.Linear : ImageColorSpace.Srgb,
            GenerateMipmaps = true,

            // Provenance for the texture page, and DISPLAY ONLY: the asset's name prefers the file
            // stem, so a rename or an embedded image can leave the two disagreeing, and nothing may
            // load from this.
            SourceHint = texture.Uri,
        };

        // A masked material's base colour: its mipmaps keep the cutoff's coverage.
        if (cutoff > 0)
        {
            asset.PreserveAlphaCoverage = true;
            asset.AlphaCoverageReference = cutoff / 255.0f;
        }

        string name = options.SelectionName(ImportResourceKind.Texture, textureName) + suffix;
        Instance? instance = ClaimedInstances.Claim(group, name, AssetTypeName, claimed);
        if ((instance == null) || !instance.WriteObject(asset).IsOk)
        {
            return Guid.Empty;
        }

        if (deferredWrites != null)
        {
            // Decoded pixels are the bulk of an import, hundreds of megabytes for a big model, so
            // they are parked for the worker flush. The Beef pointed its view straight at the
            // prepared model's bytes; a span cannot be held in a field, so the payload is produced
            // on the worker instead, reading the same model, which the caller keeps alive until the
            // flush is done. Nothing is copied while the fan out runs either way.
            DeferredImportWrite write = new DeferredImportWrite
            {
                Instance = instance,
                StreamName = TextureAssetBuilder.EmbeddedStreamName,
                Produce = owned =>
                {
                    owned.AddRange(texture.Data);
                    return Result.Ok;
                },
            };
            deferredWrites.Add(write);
            return instance.Id;
        }

        return instance.WriteData(TextureAssetBuilder.EmbeddedStreamName, texture.Data).IsOk
            ? instance.Id
            : Guid.Empty;
    }

    /// A texture the loader left on disk: copied into the sources tree and referenced by a FILE
    /// BACKED asset, so the cook passes its GPU ready levels through.
    ///
    /// The usage comes from the material SLOT, which knows what the map is for, and the rest from
    /// the file's own header facts. Null means deselected, or that it could not be copied.
    ///
    /// `coverageCutoff` (ModelTextureClassify.AlphaCutoffStep, 0 for none) is the cutoff whose
    /// coverage its mipmaps keep. A copy of a texture (another cutoff's, its suffix in `nameSuffix`)
    /// names itself after the texture with the suffix, follows the texture's selection, and does not
    /// copy the source file again.
    private static Instance? ImportFileBacked(ModelTexture texture, int index, bool normalSlot,
        bool linear, byte coverageCutoff, string nameSuffix, ImportContext context,
        bool sidecarsCopied, Group group, ImportOptions options, List<string> claimed,
        List<DeferredImportWrite>? deferredWrites)
    {
        bool relative = IsModelRelativeUri(texture.Uri);

        // What the asset references under the sources tree: the model relative uri, else the bare
        // file name, in the model's folder.
        ReadOnlySpan<char> localName = relative
            ? texture.Uri
            : ImportPaths.FileNameOf(texture.SourceFile);
        if (localName.IsEmpty)
        {
            return null;
        }

        string fileName = context.InFolder(localName.ToString());

        string textureName = ImportedNames.ForTexture(texture, index);
        if (!options.SelectionEnabled(ImportResourceKind.Texture, textureName))
        {
            return null;
        }

        // The glTF sidecar pass already copies every relative uri, the same bytes to the same place,
        // so copying again here would double a large package. Only what it did not cover is copied:
        // an absolute reference, or a container with no sidecar pass. A copy's file came in with the
        // texture's own asset.
        bool copyFile = nameSuffix.Length == 0;
        if (copyFile && !(relative && sidecarsCopied))
        {
            if (deferredWrites != null)
            {
                DeferredImportWrite copy = new DeferredImportWrite
                {
                    CopyFrom = texture.SourceFile,
                    CopyTo = context.FileOf(fileName),
                };
                deferredWrites.Add(copy);
            }
            else
            {
                List<byte> bytes = [];
                if (!ReadFile(texture.SourceFile, bytes).IsOk)
                {
                    return null;
                }

                string target = context.FileOf(fileName);
                ReadOnlySpan<char> parent = Core.IO.Path.Parent(target);
                if (!parent.IsEmpty)
                {
                    _ = CreateDirectory(parent.ToString());
                }

                if (!WriteFile(target, CollectionsMarshal.AsSpan(bytes)).IsOk)
                {
                    return null;
                }
            }
        }

        TextureAsset asset = new TextureAsset
        {
            SourceHint = texture.Uri,
        };
        asset.FileName.Set(fileName);

        // The FILE's facts first, BC5 being a normal map, BC4 a mask and a DX10 header naming the
        // colour space, and then the slot, which knows what the material does with it.
        TextureFileImporter.SetupForDds(asset, texture.SourceFile,
            ImportPaths.StemOf(localName).ToString());
        if (normalSlot)
        {
            asset.SetupForNormalMap();
        }
        else if (linear)
        {
            asset.SetupForDataMask();
        }

        // A masked material's base colour: its mipmaps keep the cutoff's coverage.
        if (coverageCutoff > 0)
        {
            asset.PreserveAlphaCoverage = true;
            asset.AlphaCoverageReference = coverageCutoff / 255.0f;
        }

        string name = options.SelectionName(ImportResourceKind.Texture, textureName) + nameSuffix;
        Instance? instance = ClaimedInstances.Claim(group, name, AssetTypeName, claimed);
        if ((instance == null) || !instance.WriteObject(asset).IsOk)
        {
            return null;
        }

        return instance;
    }
}
