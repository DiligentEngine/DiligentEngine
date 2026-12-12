using System;
using System.Globalization;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.Textures.Compression;
using Diligent.Textures.Pipeline;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.Editor.Texture;

/// The texture page's headless halves: what a usage implies, the notice on a mismatch, the cooked
/// format read out.
public static class TextureAssetEdit
{
    /// A colour texture is sRGB; every data usage is linear.
    public static ImageColorSpace ColorSpaceFor(SourceUsage usage) =>
        (usage == SourceUsage.Color) ? ImageColorSpace.Srgb : ImageColorSpace.Linear;

    /// Data as sRGB warps the values, the warning that matters; colour as linear is unusual but
    /// legitimate. Empty when the pair is fine.
    public static string Lint(SourceUsage usage, ImageColorSpace colorSpace)
    {
        if ((usage != SourceUsage.Color) && (colorSpace == ImageColorSpace.Srgb))
        {
            return "Normal, mask and HDR maps are data: sRGB will warp their values. "
                + "Set the colour space to Linear.";
        }

        if ((usage == SourceUsage.Color) && (colorSpace == ImageColorSpace.Linear))
        {
            return "Colour stored as Linear is unusual (fine for data authored as an image, "
                + "a LUT).";
        }

        return string.Empty;
    }

    public static string CookedFormatName(TextureFormat format) => format switch
    {
        TextureFormat.BC1RGBAUnorm => "BC1 (opaque)",
        TextureFormat.BC1RGBAUnormSrgb => "BC1 sRGB (opaque)",
        TextureFormat.BC4RUnorm => "BC4 (single channel)",
        TextureFormat.BC5RGUnorm => "BC5 (normal RG)",
        TextureFormat.BC7RGBAUnorm => "BC7",
        TextureFormat.BC7RGBAUnormSrgb => "BC7 sRGB",
        TextureFormat.ASTC4x4Unorm => "ASTC 4x4",
        TextureFormat.ASTC4x4UnormSrgb => "ASTC 4x4 sRGB",
        TextureFormat.RGBA32Float => "RGBA32F (uncompressed)",
        _ => "uncompressed",
    };

    /// The mip chain length for a full pyramid down to one texel.
    public static uint MipLevels(uint width, uint height)
    {
        uint levels = 1;
        uint w = width;
        uint h = height;
        while ((w > 1) || (h > 1))
        {
            w = (w > 1) ? w / 2 : 1;
            h = (h > 1) ? h / 2 : 1;
            levels++;
        }

        return levels;
    }

    /// What the cook will produce for the asset on the preview's pixels, one name, or two when
    /// desktop and mobile differ.
    public static string ResolvedFormatText(TextureAsset? asset, ImageData? preview,
        PixelFormat sourceFormat)
    {
        if (asset == null)
        {
            return "-";
        }

        bool srgb = asset.ColorSpace == ImageColorSpace.Srgb;
        uint width = (preview != null) ? preview.Width : 0;
        uint height = (preview != null) ? preview.Height : 0;
        bool hasAlpha = false;
        bool multiChannel = false;
        if (preview != null)
        {
            ReadOnlySpan<byte> px = preview.PixelData;
            for (int i = 0; (i + 3) < px.Length; i += 4)
            {
                if (px[i + 3] != 255)
                {
                    hasAlpha = true;
                    break;
                }
            }

            multiChannel = TextureCompression.HasDistinctChannels(px, width, height);
        }

        TextureFormat uncompressed = (sourceFormat == PixelFormat.RGBA32F)
            ? TextureFormat.RGBA32Float
            : TextureFormat.RGBA8Unorm;

        TextureFormat desktop = TextureCompression.ResolveCompressedFormat(asset.Usage, srgb,
            hasAlpha, multiChannel, asset.Compression, width, height, TargetProfile.Desktop,
            uncompressed);
        TextureFormat mobile = TextureCompression.ResolveCompressedFormat(asset.Usage, srgb,
            hasAlpha, multiChannel, asset.Compression, width, height, TargetProfile.Mobile,
            uncompressed);

        if (desktop == mobile)
        {
            return CookedFormatName(desktop);
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{CookedFormatName(desktop)}  ·  mobile: {CookedFormatName(mobile)}");
    }
}
