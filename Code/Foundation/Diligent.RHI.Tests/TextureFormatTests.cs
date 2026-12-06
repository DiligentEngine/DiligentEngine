using Xunit;

namespace Diligent.RHI.Tests;

/// The format tables. Pure data, but the depth and compressed predicates are RANGE CHECKS over
/// the enum's declaration order, so these also pin that order.
public class TextureFormatTests
{
    [Fact]
    public void DepthPredicatesBracketTheDepthRun()
    {
        foreach (TextureFormat f in (TextureFormat[])[
            TextureFormat.Depth16Unorm, TextureFormat.Depth24Plus,
            TextureFormat.Depth24PlusStencil8, TextureFormat.Depth32Float,
            TextureFormat.Depth32FloatStencil8])
        {
            Assert.True(TextureFormats.IsDepthFormat(f), $"{f} is a depth format");
            Assert.True(TextureFormats.IsDepthStencil(f));
            Assert.True(TextureFormats.HasDepth(f));
        }

        // Stencil8 is depth STENCIL but carries no depth, which is exactly why the two
        // predicates have different upper bounds.
        Assert.False(TextureFormats.IsDepthFormat(TextureFormat.Stencil8));
        Assert.True(TextureFormats.IsDepthStencil(TextureFormat.Stencil8));
        Assert.False(TextureFormats.HasDepth(TextureFormat.Stencil8));
        Assert.True(TextureFormats.HasStencil(TextureFormat.Stencil8));

        // A colour format is neither, and neither is a compressed one: the ranges must not have
        // drifted into their neighbours.
        foreach (TextureFormat f in (TextureFormat[])[
            TextureFormat.RGBA8Unorm, TextureFormat.R32Float, TextureFormat.BC1RGBAUnorm,
            TextureFormat.ASTC8x8UnormSrgb, TextureFormat.Undefined])
        {
            Assert.False(TextureFormats.IsDepthStencil(f), $"{f} is not depth stencil");
            Assert.False(TextureFormats.HasDepth(f));
            Assert.False(TextureFormats.HasStencil(f));
        }
    }

    [Fact]
    public void OnlyTheStencilCarryingFormatsHaveStencil()
    {
        Assert.True(TextureFormats.HasStencil(TextureFormat.Depth24PlusStencil8));
        Assert.True(TextureFormats.HasStencil(TextureFormat.Depth32FloatStencil8));
        Assert.False(TextureFormats.HasStencil(TextureFormat.Depth16Unorm));
        Assert.False(TextureFormats.HasStencil(TextureFormat.Depth32Float));
    }

    [Fact]
    public void CompressionBracketsTheBlockFormats()
    {
        Assert.True(TextureFormats.IsCompressed(TextureFormat.BC1RGBAUnorm));
        Assert.True(TextureFormats.IsCompressed(TextureFormat.ASTC8x8UnormSrgb));
        Assert.True(TextureFormats.IsCompressed(TextureFormat.BC7RGBAUnormSrgb));

        // The members either side of the run.
        Assert.False(TextureFormats.IsCompressed(TextureFormat.Stencil8));
        Assert.False(TextureFormats.IsCompressed(TextureFormat.RGBA32Float));
        Assert.False(TextureFormats.IsCompressed(TextureFormat.Undefined));
    }

    [Fact]
    public void SrgbIsOnlyTheSrgbVariants()
    {
        Assert.True(TextureFormats.IsSrgb(TextureFormat.RGBA8UnormSrgb));
        Assert.True(TextureFormats.IsSrgb(TextureFormat.BGRA8UnormSrgb));
        Assert.True(TextureFormats.IsSrgb(TextureFormat.BC7RGBAUnormSrgb));
        Assert.True(TextureFormats.IsSrgb(TextureFormat.ASTC4x4UnormSrgb));

        Assert.False(TextureFormats.IsSrgb(TextureFormat.RGBA8Unorm));
        Assert.False(TextureFormats.IsSrgb(TextureFormat.BGRA8Unorm));
        Assert.False(TextureFormats.IsSrgb(TextureFormat.BC7RGBAUnorm));
        Assert.False(TextureFormats.IsSrgb(TextureFormat.RGBA16Float));
    }

    [Fact]
    public void FloatIsTheFloatingPointColourFormats()
    {
        foreach (TextureFormat f in (TextureFormat[])[
            TextureFormat.R16Float, TextureFormat.R32Float, TextureFormat.RG16Float,
            TextureFormat.RG11B10Float, TextureFormat.RG32Float, TextureFormat.RGBA16Float,
            TextureFormat.RGBA32Float])
        {
            Assert.True(TextureFormats.IsFloat(f), $"{f}");
        }

        Assert.False(TextureFormats.IsFloat(TextureFormat.RGBA8Unorm));
        Assert.False(TextureFormats.IsFloat(TextureFormat.RGBA8UnormSrgb));
        Assert.False(TextureFormats.IsFloat(TextureFormat.R16Uint));
    }

    [Fact]
    public void BytesPerPixelCoversTheListedFormats()
    {
        Assert.Equal(1u, TextureFormats.BytesPerPixel(TextureFormat.R8Unorm));
        Assert.Equal(1u, TextureFormats.BytesPerPixel(TextureFormat.Stencil8));
        Assert.Equal(2u, TextureFormats.BytesPerPixel(TextureFormat.R16Float));
        Assert.Equal(2u, TextureFormats.BytesPerPixel(TextureFormat.Depth16Unorm));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RGBA8Unorm));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.BGRA8UnormSrgb));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.Depth32Float));
        Assert.Equal(8u, TextureFormats.BytesPerPixel(TextureFormat.Depth32FloatStencil8));
        Assert.Equal(8u, TextureFormats.BytesPerPixel(TextureFormat.RGBA16Float));
        Assert.Equal(16u, TextureFormats.BytesPerPixel(TextureFormat.RGBA32Float));

        // Compressed formats have no per pixel size: BlockBytes is the question to ask.
        Assert.Equal(0u, TextureFormats.BytesPerPixel(TextureFormat.BC1RGBAUnorm));
        Assert.Equal(0u, TextureFormats.BytesPerPixel(TextureFormat.ASTC4x4Unorm));
    }

    /// EVERY uncompressed format has a texel size, and every compressed one has a block size.
    /// Neither is never the answer.
    ///
    /// Walked over the whole enum rather than spot checked, so a format added later that nobody
    /// sizes fails HERE instead of silently making an upload zero bytes long. The table used to
    /// omit sixteen ordinary uncompressed formats, which is exactly the shape of defect this
    /// catches.
    [Fact]
    public void EveryFormatIsSizedOneWayOrTheOther()
    {
        for (int raw = 1; raw <= (int)TextureFormat.ASTC8x8UnormSrgb; raw++)
        {
            TextureFormat format = (TextureFormat)raw;
            uint bytesPerPixel = TextureFormats.BytesPerPixel(format);
            uint blockBytes = TextureFormats.BlockBytes(format);

            if (TextureFormats.IsCompressed(format))
            {
                Assert.True(blockBytes > 0, $"{format} is compressed but has no block size");
                Assert.True(bytesPerPixel == 0,
                    $"{format} is compressed, so it has no per texel size");
            }
            else
            {
                Assert.True(bytesPerPixel > 0,
                    $"{format} is uncompressed but reports zero bytes per texel");
                Assert.True(blockBytes == 0,
                    $"{format} is uncompressed, so it has no block size");
            }
        }
    }

    /// The formats the table used to miss, checked by value.
    ///
    /// Spot checks on top of the sweep above: the sweep proves each is non zero, and these prove
    /// each is the RIGHT size.
    [Fact]
    public void TheFormerlyMissingFormatsAreSizedCorrectly()
    {
        Assert.Equal(1u, TextureFormats.BytesPerPixel(TextureFormat.R8Snorm));
        Assert.Equal(1u, TextureFormats.BytesPerPixel(TextureFormat.R8Uint));
        Assert.Equal(1u, TextureFormats.BytesPerPixel(TextureFormat.R8Sint));
        Assert.Equal(2u, TextureFormats.BytesPerPixel(TextureFormat.RG8Snorm));
        Assert.Equal(2u, TextureFormats.BytesPerPixel(TextureFormat.RG8Uint));
        Assert.Equal(2u, TextureFormats.BytesPerPixel(TextureFormat.RG8Sint));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RG16Uint));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RG16Sint));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RGBA8Snorm));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RGBA8Uint));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RGBA8Sint));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RGB10A2Uint));
        Assert.Equal(4u, TextureFormats.BytesPerPixel(TextureFormat.RGB9E5Float));
        Assert.Equal(8u, TextureFormats.BytesPerPixel(TextureFormat.RG32Sint));
        Assert.Equal(8u, TextureFormats.BytesPerPixel(TextureFormat.RGBA16Unorm));
        Assert.Equal(8u, TextureFormats.BytesPerPixel(TextureFormat.RGBA16Snorm));
    }

    [Fact]
    public void BlockFootprintsMatchTheFormatFamily()
    {
        // Uncompressed is a one by one block of no bytes.
        Assert.Equal(1u, TextureFormats.BlockWidth(TextureFormat.RGBA8Unorm));
        Assert.Equal(1u, TextureFormats.BlockHeight(TextureFormat.RGBA8Unorm));
        Assert.Equal(0u, TextureFormats.BlockBytes(TextureFormat.RGBA8Unorm));

        // Every BC block is four by four.
        foreach (TextureFormat f in (TextureFormat[])[
            TextureFormat.BC1RGBAUnorm, TextureFormat.BC3RGBAUnorm, TextureFormat.BC5RGSnorm,
            TextureFormat.BC7RGBAUnorm])
        {
            Assert.Equal(4u, TextureFormats.BlockWidth(f));
            Assert.Equal(4u, TextureFormats.BlockHeight(f));
        }

        // BC1 and BC4 are eight byte blocks; every other BC and all ASTC are sixteen.
        Assert.Equal(8u, TextureFormats.BlockBytes(TextureFormat.BC1RGBAUnorm));
        Assert.Equal(8u, TextureFormats.BlockBytes(TextureFormat.BC1RGBAUnormSrgb));
        Assert.Equal(8u, TextureFormats.BlockBytes(TextureFormat.BC4RUnorm));
        Assert.Equal(8u, TextureFormats.BlockBytes(TextureFormat.BC4RSnorm));
        Assert.Equal(16u, TextureFormats.BlockBytes(TextureFormat.BC3RGBAUnorm));
        Assert.Equal(16u, TextureFormats.BlockBytes(TextureFormat.BC7RGBAUnorm));
        Assert.Equal(16u, TextureFormats.BlockBytes(TextureFormat.ASTC4x4Unorm));

        // ASTC block sizes follow the name.
        Assert.Equal(4u, TextureFormats.BlockWidth(TextureFormat.ASTC4x4Unorm));
        Assert.Equal(5u, TextureFormats.BlockWidth(TextureFormat.ASTC5x5UnormSrgb));
        Assert.Equal(6u, TextureFormats.BlockWidth(TextureFormat.ASTC6x6Unorm));
        Assert.Equal(8u, TextureFormats.BlockWidth(TextureFormat.ASTC8x8UnormSrgb));

        // Every supported block is square.
        foreach (TextureFormat f in (TextureFormat[])[
            TextureFormat.ASTC5x5Unorm, TextureFormat.ASTC6x6Unorm, TextureFormat.ASTC8x8Unorm])
        {
            Assert.Equal(TextureFormats.BlockWidth(f), TextureFormats.BlockHeight(f));
        }
    }

    /// The row pitch rounds the width UP to whole blocks, which is what makes a level whose width
    /// is not a multiple of the block size upload correctly.
    [Fact]
    public void CompressedPitchRoundsUpToWholeBlocks()
    {
        // BC1: 4x4 blocks of 8 bytes. 16 wide is 4 blocks.
        Assert.Equal(4u * 8, TextureFormats.CompressedRowPitch(TextureFormat.BC1RGBAUnorm, 16));

        // 17 wide still needs 5 blocks, not 4 and a bit.
        Assert.Equal(5u * 8, TextureFormats.CompressedRowPitch(TextureFormat.BC1RGBAUnorm, 17));

        // And a width smaller than one block is still one block.
        Assert.Equal(1u * 8, TextureFormats.CompressedRowPitch(TextureFormat.BC1RGBAUnorm, 1));

        // BC7: same footprint, 16 byte blocks.
        Assert.Equal(4u * 16, TextureFormats.CompressedRowPitch(TextureFormat.BC7RGBAUnorm, 16));

        // ASTC 8x8: 16 wide is 2 blocks.
        Assert.Equal(2u * 16, TextureFormats.CompressedRowPitch(TextureFormat.ASTC8x8Unorm, 16));

        // Uncompressed has no block pitch at all.
        Assert.Equal(0u, TextureFormats.CompressedRowPitch(TextureFormat.RGBA8Unorm, 16));
    }

    [Fact]
    public void CompressedLevelBytesRoundsBothAxes()
    {
        // BC1, 16x16: 4 by 4 blocks of 8 bytes.
        Assert.Equal(4ul * 4 * 8,
            TextureFormats.CompressedLevelBytes(TextureFormat.BC1RGBAUnorm, 16, 16));

        // 17x17 rounds both axes up to 5 by 5.
        Assert.Equal(5ul * 5 * 8,
            TextureFormats.CompressedLevelBytes(TextureFormat.BC1RGBAUnorm, 17, 17));

        // A 1x1 mip tail is still one whole block.
        Assert.Equal(8ul, TextureFormats.CompressedLevelBytes(TextureFormat.BC1RGBAUnorm, 1, 1));

        Assert.Equal(0ul,
            TextureFormats.CompressedLevelBytes(TextureFormat.RGBA8Unorm, 16, 16));
    }

    /// The twin is the same bytes with or without the sRGB transfer, both ways round; a format
    /// with no such pair has none.
    [Fact]
    public void SrgbTwinPairsBothWays()
    {
        Assert.Equal(TextureFormat.RGBA8Unorm,
            TextureFormats.SrgbTwin(TextureFormat.RGBA8UnormSrgb));
        Assert.Equal(TextureFormat.RGBA8UnormSrgb,
            TextureFormats.SrgbTwin(TextureFormat.RGBA8Unorm));
        Assert.Equal(TextureFormat.BGRA8UnormSrgb,
            TextureFormats.SrgbTwin(TextureFormat.BGRA8Unorm));
        Assert.Equal(TextureFormat.BGRA8Unorm,
            TextureFormats.SrgbTwin(TextureFormat.BGRA8UnormSrgb));
        Assert.Equal(TextureFormat.BC1RGBAUnormSrgb,
            TextureFormats.SrgbTwin(TextureFormat.BC1RGBAUnorm));
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            TextureFormats.SrgbTwin(TextureFormat.BC7RGBAUnormSrgb));
        Assert.Equal(TextureFormat.Undefined,
            TextureFormats.SrgbTwin(TextureFormat.RGBA16Float));
        Assert.Equal(TextureFormat.Undefined,
            TextureFormats.SrgbTwin(TextureFormat.Depth32Float));
    }
}
