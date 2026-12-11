using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// Baking a packed metal and roughness texture out of the separate grayscale maps some formats
/// carry.
///
/// The shading path wants ONE texture with roughness in green and metalness in blue. A format that
/// supplies them separately would otherwise need a second sampler and a second code path for the
/// whole renderer.
public static class PackedMetallicRoughness
{
    /// Bakes the pair, or leaves the result EMPTY when neither map is usable, in which case the
    /// caller falls back to the scalar factors alone.
    ///
    /// A missing map bakes as full, which is the identity the factor then scales. The sizes may
    /// differ, so the output takes the larger and samples the smaller nearest.
    public static void Bake(Models.Model model, int roughnessIndex, int metalnessIndex,
        List<byte> outPixels, out uint outWidth, out uint outHeight)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outPixels);

        outPixels.Clear();
        outWidth = 0;
        outHeight = 0;

        ModelTexture? rough = Fetch(model, roughnessIndex);
        ModelTexture? metal = Fetch(model, metalnessIndex);
        if ((rough == null) && (metal == null))
        {
            return;
        }

        uint width = (uint)int.Max((rough != null) ? rough.Width : 0,
            (metal != null) ? metal.Width : 0);
        uint height = (uint)int.Max((rough != null) ? rough.Height : 0,
            (metal != null) ? metal.Height : 0);

        CollectionsMarshal.SetCount(outPixels, (int)width * (int)height * 4);
        Span<byte> pixels = CollectionsMarshal.AsSpan(outPixels);
        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                int texel = (int)(((y * width) + x) * 4);

                // Unused here, where a packed occlusion would live.
                pixels[texel + 0] = 255;
                pixels[texel + 1] = Sample(rough, x, y, width, height);
                pixels[texel + 2] = Sample(metal, x, y, width, height);
                pixels[texel + 3] = 255;
            }
        }

        outWidth = width;
        outHeight = height;
    }

    private static ModelTexture? Fetch(Models.Model model, int index)
    {
        if ((index < 0) || (index >= model.Textures.Length))
        {
            return null;
        }

        ModelTexture texture = model.Textures[index];
        if (texture == null)
        {
            return null;
        }

        bool usable = !texture.Data.IsEmpty && (texture.Width > 0) && (texture.Height > 0)
            && (texture.DataSize == texture.Width * texture.Height * 4);
        return usable ? texture : null;
    }

    private static byte Sample(ModelTexture? texture, uint x, uint y, uint width, uint height)
    {
        if (texture == null)
        {
            // The identity the scalar factor carries the real value through.
            return 255;
        }

        uint sx = (width > 1) ? (x * (uint)texture.Width) / width : 0;
        uint sy = (height > 1) ? (y * (uint)texture.Height) / height : 0;

        // Grey, so red.
        return texture.Data[(int)(((sy * (uint)texture.Width) + sx) * 4)];
    }
}
