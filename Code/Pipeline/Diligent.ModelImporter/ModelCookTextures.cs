using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Content;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Models;
using Diligent.RHI;
using Diligent.Textures.Resource;

namespace Diligent.ModelImporter;

/// Cooking a model's textures straight into the output database.
///
/// The loaders DECODE most textures into raw pixels already, whether one came from a file beside the
/// model, a data reference inside it, or a buffer view in a binary container, so the cook works from
/// those bytes and an embedded texture works exactly like an external one.
///
/// A texture the loader left ON DISK, a GPU ready DDS, is the exception and is decoded here. This
/// DIRECT path has no pass through, that being the asset pipeline's, so its level nought cooks as
/// RGBA8 like everything else.
internal static class ModelCookTextures
{
    /// The stream the pixels travel in, which is the same one a cooked texture uses.
    public const string DataStream = "data";

    /// One identity per model texture, EMPTY where the texture had no usable pixels.
    ///
    /// The list stays parallel to the model's own, index for index, because every material refers to
    /// its textures by that index.
    public static void Cook(Models.Model model, Group root, string namePrefix, List<Guid> outGuids,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(outGuids);

        List<bool> linear = [];
        ModelTextureClassify.LinearTextures(model, linear);

        ReadOnlySpan<ModelTexture> textures = model.Textures;
        Imaging.Image decoded = new Imaging.Image();
        for (int i = 0; i < textures.Length; i++)
        {
            if (cancel.IsCancellationRequested)
            {
                // Short: the caller checks it.
                return;
            }

            ModelTexture texture = textures[i];
            ReadOnlySpan<byte> pixels = (texture != null) ? texture.Data : default;
            uint width = (texture != null) ? (uint)int.Max(texture.Width, 0) : 0;
            uint height = (texture != null) ? (uint)int.Max(texture.Height, 0) : 0;

            // A texture the loader left on disk decodes here, its level nought standing in.
            if ((texture != null) && pixels.IsEmpty && (texture.SourceFile.Length != 0)
                && ImageIO.LoadImage(texture.SourceFile, decoded).IsOk
                && (decoded.Format == PixelFormat.RGBA8))
            {
                pixels = decoded.PixelData;
                width = decoded.Width;
                height = decoded.Height;
            }

            // The loaders decode to four bytes a texel; anything else is not something this can
            // cook, and an empty identity says so.
            bool usable = !pixels.IsEmpty && (width > 0) && (height > 0)
                && (pixels.Length == (int)width * (int)height * 4);
            if (!usable)
            {
                outGuids.Add(Guid.Empty);
                continue;
            }

            TextureResource record = new TextureResource
            {
                Width = width,
                Height = height,

                // The colour space follows USAGE: a data map stays linear, since decoding one as
                // sRGB corrupts its values, and a colour map is sRGB encoded.
                Format = ((i < linear.Count) && linear[i])
                    ? TextureFormat.RGBA8Unorm
                    : TextureFormat.RGBA8UnormSrgb,
                MipLevels = 1,
                GenerateMipmaps = false,
            };

            string textureName = ImportedNames.ForTexture(texture!, i);
            string name = root.UniqueInstanceName($"{namePrefix}.{textureName}");

            Instance? instance = root.CreateInstance(name,
                "Diligent.Textures.Resource.TextureResource");
            if ((instance == null) || !instance.WriteObject(record).IsOk)
            {
                outGuids.Add(Guid.Empty);
                continue;
            }

            outGuids.Add(instance.WriteData(DataStream, pixels).IsOk ? instance.Id : Guid.Empty);
        }
    }

    /// Cooks one BAKED packed metal and roughness texture and returns its identity, or an empty one
    /// when there was nothing to bake.
    public static Guid CookPacked(Models.Model model, Group root, string namePrefix, int roughnessIndex,
        int metalnessIndex)
    {
        ArgumentNullException.ThrowIfNull(root);

        List<byte> pixels = [];
        PackedMetallicRoughness.Bake(model, roughnessIndex, metalnessIndex, pixels,
            out uint width, out uint height);
        if (pixels.Count == 0)
        {
            return Guid.Empty;
        }

        TextureResource record = new TextureResource
        {
            Width = width,
            Height = height,

            // A data map, so linear.
            Format = TextureFormat.RGBA8Unorm,
            MipLevels = 1,
            GenerateMipmaps = false,
        };

        string name = $"{namePrefix}.mr.packed.{roughnessIndex}.{metalnessIndex}";
        Instance? instance = root.CreateInstance(name,
            "Diligent.Textures.Resource.TextureResource");
        if (instance == null)
        {
            return Guid.Empty;
        }

        if (!instance.WriteObject(record).IsOk)
        {
            return Guid.Empty;
        }

        if (!instance.WriteData(DataStream, CollectionsMarshal.AsSpan(pixels)).IsOk)
        {
            return Guid.Empty;
        }

        return instance.Id;
    }
}
