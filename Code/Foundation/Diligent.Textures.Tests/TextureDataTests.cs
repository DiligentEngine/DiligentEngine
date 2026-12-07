using System;
using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Tests;

/// The upload descriptor: what each factory sets, and what a mip level costs.
public class TextureDataTests
{
    [Fact]
    public void TheFactoriesDescribeTheirShapes()
    {
        Span<byte> bytes = stackalloc byte[16];

        TextureData flat = TextureData.Create2D(bytes, 2, 2, TextureFormat.RGBA8Unorm);
        Assert.Equal(2u, flat.Width);
        Assert.Equal(2u, flat.Height);
        Assert.Equal(1u, flat.DepthOrArrayLayers);
        Assert.Equal(1u, flat.MipLevels);
        Assert.Equal(TextureDimension.Texture2D, flat.Dimension);
        Assert.Equal(TextureFormat.RGBA8Unorm, flat.Format);
        Assert.Equal(16ul, flat.Size);

        TextureData mipped = TextureData.Create2DWithMips(bytes, 4, 4, 3,
            TextureFormat.RGBA8Unorm);
        Assert.Equal(3u, mipped.MipLevels);
        Assert.Equal(1u, mipped.DepthOrArrayLayers);

        // A cube is six SQUARE faces, stored as six layers: the shape the GPU has.
        TextureData cube = TextureData.CreateCube(bytes, 8, TextureFormat.RGBA8Unorm);
        Assert.Equal(6u, cube.DepthOrArrayLayers);
        Assert.Equal(8u, cube.Width);
        Assert.Equal(8u, cube.Height);
        Assert.Equal(TextureDimension.Texture2D, cube.Dimension); // the cube is a view

        TextureData array = TextureData.Create2DArray(bytes, 4, 4, 5,
            TextureFormat.RGBA8Unorm);
        Assert.Equal(5u, array.DepthOrArrayLayers);
        Assert.Equal(1u, array.MipLevels);
    }

    /// The descriptor owns nothing: it points at the caller's bytes.
    [Fact]
    public void TheDescriptorPointsAtTheCallersBytes()
    {
        byte[] pixels = [1, 2, 3, 4];
        TextureData data = TextureData.Create2D(pixels, 1, 1, TextureFormat.RGBA8Unorm);

        // Span equality is reference equality over the same length, which is what the Beef
        // compared pointers for.
        Assert.True(data.Pixels == pixels.AsSpan());
        Assert.Equal(4, data.Pixels[3]);

        pixels[3] = 9;
        Assert.Equal(9, data.Pixels[3]); // a view, not a copy
    }

    /// Auto by default. Zero is not "no rows", it is "work it out from the format", which is what
    /// almost every caller wants and what a wrong guess here would silently break.
    [Fact]
    public void TheRowStridesDefaultToAuto()
    {
        TextureData data = TextureData.Create2D(default, 4, 4, TextureFormat.RGBA8Unorm);
        Assert.Equal(0u, data.BytesPerRow);
        Assert.Equal(0u, data.RowsPerImage);
    }

    [Fact]
    public void BytesPerPixelComesFromTheOneTable()
    {
        Assert.Equal(1u, TextureData.GetBytesPerPixel(TextureFormat.R8Unorm));
        Assert.Equal(2u, TextureData.GetBytesPerPixel(TextureFormat.RG8Unorm));
        Assert.Equal(4u, TextureData.GetBytesPerPixel(TextureFormat.RGBA8Unorm));
        Assert.Equal(4u, TextureData.GetBytesPerPixel(TextureFormat.RGBA8UnormSrgb));
        Assert.Equal(8u, TextureData.GetBytesPerPixel(TextureFormat.RGBA16Float));
        Assert.Equal(16u, TextureData.GetBytesPerPixel(TextureFormat.RGBA32Float));
        Assert.Equal(2u, TextureData.GetBytesPerPixel(TextureFormat.Depth16Unorm));

        // The two a second table with a default of four used to get wrong.
        Assert.Equal(8u, TextureData.GetBytesPerPixel(TextureFormat.RGBA16Unorm));
        Assert.Equal(1u, TextureData.GetBytesPerPixel(TextureFormat.Stencil8));

        // A block compressed format has no per texel size at all.
        Assert.Equal(0u, TextureData.GetBytesPerPixel(TextureFormat.BC7RGBAUnorm));
    }

    [Fact]
    public void AMipLevelHalvesAndFloorsAtOne()
    {
        TextureData data = TextureData.Create2D(default, 8, 8, TextureFormat.RGBA8Unorm);
        Assert.Equal(8ul * 8 * 4, data.CalculateMipSize(0));
        Assert.Equal(4ul * 4 * 4, data.CalculateMipSize(1));
        Assert.Equal(1ul * 1 * 4, data.CalculateMipSize(3)); // the last level is one texel
        Assert.Equal(1ul * 1 * 4, data.CalculateMipSize(9)); // and it stays there
    }

    /// A non square texture floors each dimension on its own, so the short side stops at one while
    /// the long side keeps halving.
    [Fact]
    public void ANonSquareMipFloorsEachDimensionSeparately()
    {
        TextureData data = TextureData.Create2D(default, 8, 2, TextureFormat.RGBA8Unorm);
        Assert.Equal(8ul * 2 * 4, data.CalculateMipSize(0));
        Assert.Equal(4ul * 1 * 4, data.CalculateMipSize(1));
        Assert.Equal(2ul * 1 * 4, data.CalculateMipSize(2));
        Assert.Equal(1ul * 1 * 4, data.CalculateMipSize(3));
    }

    /// Every layer costs a level, which is what makes a cube six times a face.
    [Fact]
    public void EveryLayerCostsAWholeLevel()
    {
        TextureData cube = TextureData.CreateCube(default, 8, TextureFormat.RGBA8Unorm);
        Assert.Equal(8ul * 8 * 4 * 6, cube.CalculateMipSize(0));

        TextureData array = TextureData.Create2DArray(default, 4, 4, 3,
            TextureFormat.RGBA8Unorm);
        Assert.Equal(4ul * 4 * 4 * 3, array.CalculateMipSize(0));
        Assert.Equal(2ul * 2 * 4 * 3, array.CalculateMipSize(1));
    }

    /// A compressed level is sized by BLOCK, and a block is indivisible: a 4x4 BC7 level and a 1x1
    /// one both cost one whole block.
    [Fact]
    public void ACompressedLevelIsSizedByBlock()
    {
        TextureData bc7 = TextureData.Create2D(default, 8, 8, TextureFormat.BC7RGBAUnorm);
        Assert.Equal(4ul * 16, bc7.CalculateMipSize(0)); // two by two blocks of sixteen bytes
        Assert.Equal(16ul, bc7.CalculateMipSize(1));
        Assert.Equal(16ul, bc7.CalculateMipSize(3)); // a one texel level still pays for a block

        // BC1 packs the same footprint into half the bytes.
        TextureData bc1 = TextureData.Create2D(default, 8, 8, TextureFormat.BC1RGBAUnorm);
        Assert.Equal(4ul * 8, bc1.CalculateMipSize(0));
    }
}
