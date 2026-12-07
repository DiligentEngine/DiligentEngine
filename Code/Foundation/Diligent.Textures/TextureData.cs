using System;
using Diligent.Imaging;
using Diligent.RHI;

namespace Diligent.Textures;

/// A CPU side description of pixel data staged for upload.
///
/// It owns NO GPU handle and no pixels: the consumer creates the RHI texture from this and keeps
/// the bytes alive until the upload has been submitted. That is what lets the layer between images
/// and the GPU stay device free, which the cooking tools and the headless tests both depend on.
///
/// A `ref struct` in C#, because the pixels are a borrowed span: that is the Beef comment below
/// turned into something the compiler enforces, so the description cannot outlive the buffer by
/// being parked in a field or a list.
public ref struct TextureData
{
    /// NOT OWNED. The span is a view of somebody else's buffer, and its length is the total byte
    /// count.
    public Span<byte> Pixels = default;

    public uint Width = 0;
    public uint Height = 0;

    /// The depth of a volume, or the layer count of an array. Six for a cubemap.
    public uint DepthOrArrayLayers = 1;

    /// Above one, the data must contain EVERY mip, packed largest first.
    public uint MipLevels = 1;

    public TextureFormat Format = TextureFormat.RGBA8Unorm;
    public TextureDimension Dimension = TextureDimension.Texture2D;

    /// Zero means derive it from the format and the width.
    public uint BytesPerRow = 0;

    /// Zero means derive it from the height.
    public uint RowsPerImage = 0;

    public TextureData()
    {
    }

    public ulong Size => (ulong)Pixels.Length;

    public static TextureData Create2D(Span<byte> pixels, uint width, uint height,
        TextureFormat format)
    {
        TextureData data = new TextureData
        {
            Pixels = pixels,
            Width = width,
            Height = height,
            Format = format,
        };

        return data;
    }

    public static TextureData Create2DWithMips(Span<byte> pixels, uint width, uint height,
        uint mipLevels, TextureFormat format)
    {
        TextureData data = Create2D(pixels, width, height, format);
        data.MipLevels = mipLevels;
        return data;
    }

    /// Six SQUARE faces, packed as a 2D array of six layers, which is how the GPU stores one: the
    /// cube is a view over that storage, not a storage shape of its own.
    public static TextureData CreateCube(Span<byte> pixels, uint faceSize, TextureFormat format)
    {
        TextureData data = Create2D(pixels, faceSize, faceSize, format);
        data.DepthOrArrayLayers = 6;
        return data;
    }

    public static TextureData Create2DArray(Span<byte> pixels, uint width, uint height,
        uint layers, TextureFormat format)
    {
        TextureData data = Create2D(pixels, width, height, format);
        data.DepthOrArrayLayers = layers;
        return data;
    }

    /// Stages an image, reading its bytes as `colorSpace`.
    ///
    /// Stated explicitly rather than taken from the image, because the colour space is an
    /// authoring decision: a loader that guessed sRGB would corrupt every normal map that happens
    /// to be stored as eight bit RGBA.
    public static TextureData FromImage(ImageData image, ImageColorSpace colorSpace) =>
        Create2D(image.PixelData, image.Width, image.Height,
            TextureFormatUtils.Convert(image.Format, colorSpace));

    /// The same, taking the image at its word. For a source that carried its colour space through
    /// the load rather than one that has yet to be told.
    public static TextureData FromImage(ImageData image) => FromImage(image, image.ColorSpace);

    /// Bytes one texel occupies, or ZERO for a block compressed format, which has no per texel
    /// size at all: CalculateMipSize sizes those by block.
    ///
    /// One table, the RHI's. A second copy here defaulting unknown formats to four would be wrong
    /// for RGBA16Unorm and Stencil8.
    public static uint GetBytesPerPixel(TextureFormat format)
        => TextureFormats.BytesPerPixel(format);

    /// The bytes one mip level of this texture occupies.
    public readonly ulong CalculateMipSize(uint mipLevel)
    {
        // Every dimension floors at one: a 8x1 texture still has mips, and they are all one texel
        // tall.
        // uint.Max, not the engine's Math.Max, which takes floats.
        uint mipWidth = uint.Max(1u, Width >> (int)mipLevel);
        uint mipHeight = uint.Max(1u, Height >> (int)mipLevel);

        if (TextureFormats.IsCompressed(Format))
        {
            return TextureFormats.CompressedLevelBytes(Format, mipWidth, mipHeight)
                * DepthOrArrayLayers;
        }

        return (ulong)mipWidth * mipHeight * DepthOrArrayLayers * GetBytesPerPixel(Format);
    }
}
