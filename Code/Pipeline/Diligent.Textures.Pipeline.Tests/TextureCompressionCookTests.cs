using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.Textures.Compression;
using Diligent.Textures.Resource;
using Xunit;
using static Diligent.RHI.TextureFormats;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.Textures.Pipeline.Tests;

/// The cook's block compression: which format the policy picks, and that the payload is EXACTLY the
/// block bytes for it.
///
/// 128 by 128 throughout, which clears the small texture escape hatch.
public sealed class TextureCompressionCookTests
{
    private const uint Size = 128;

    [Fact]
    public void ColourPicksTheSmallFormatWhenOpaqueAndTheLargeOneWhenNot()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("bc_colour");

        Cook(fixture, SourceUsage.Color, CompressionChoice.Default, ImageColorSpace.Srgb, false,
            false, out TextureFormat opaqueFormat, out uint opaqueMips, out int opaqueBytes);
        Assert.Equal(TextureFormat.BC1RGBAUnormSrgb, opaqueFormat);
        Assert.Equal(ExpectedCompressed(TextureFormat.BC1RGBAUnormSrgb, opaqueMips),
            opaqueBytes);

        // The uncompressed chain, for the size comparison.
        Cook(fixture, SourceUsage.Color, CompressionChoice.None, ImageColorSpace.Srgb, false,
            false, out TextureFormat rawFormat, out _, out int rawBytes);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, rawFormat);

        // Four bits a texel against thirty two: about eight times smaller. The check guards a real,
        // large drop rather than the exact ratio.
        Assert.True(opaqueBytes * 6 < rawBytes);

        // Alpha forces the large format, and so does an authored Quality on an opaque image.
        Cook(fixture, SourceUsage.Color, CompressionChoice.Default, ImageColorSpace.Srgb, true,
            false, out TextureFormat alphaFormat, out uint alphaMips, out int alphaBytes);
        Assert.Equal(TextureFormat.BC7RGBAUnormSrgb, alphaFormat);
        Assert.Equal(ExpectedCompressed(TextureFormat.BC7RGBAUnormSrgb, alphaMips), alphaBytes);

        Cook(fixture, SourceUsage.Color, CompressionChoice.Quality, ImageColorSpace.Linear, false,
            false, out TextureFormat qualityFormat, out _, out _);
        Assert.Equal(TextureFormat.BC7RGBAUnorm, qualityFormat);
    }

    [Fact]
    public void ANormalMapNeverGoesToTheTwoChannelFormat()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("bc_normal");

        // BC7 linear rather than BC5: the shaders decode rgb times two minus one, and BC5 has no
        // blue, so the tangent's z decodes to minus one and the surface shades white.
        Cook(fixture, SourceUsage.Normal, CompressionChoice.Default, ImageColorSpace.Linear, false,
            false, out TextureFormat format, out uint mips, out int bytes);
        Assert.Equal(TextureFormat.BC7RGBAUnorm, format);
        Assert.Equal(ExpectedCompressed(TextureFormat.BC7RGBAUnorm, mips), bytes);
    }

    [Fact]
    public void TheMaskGuardSplitsPackedFromSingleChannel()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("bc_mask");

        // This fixture's gradient has DISTINCT channels, which is the shape of a packed mask: the
        // sniff routes it to the four channel format, since the single channel one would silently
        // drop everything but red.
        Cook(fixture, SourceUsage.Mask, CompressionChoice.Default, ImageColorSpace.Linear, false,
            false, out TextureFormat packedFormat, out _, out _);
        Assert.Equal(TextureFormat.BC7RGBAUnorm, packedFormat);

        // A TRUE single channel mask, grey throughout, keeps the small one.
        Cook(fixture, SourceUsage.Mask, CompressionChoice.Default, ImageColorSpace.Linear, false,
            true, out TextureFormat grayFormat, out uint grayMips, out int grayBytes);
        Assert.Equal(TextureFormat.BC4RUnorm, grayFormat);
        Assert.Equal(ExpectedCompressed(TextureFormat.BC4RUnorm, grayMips), grayBytes);
    }

    private static void Cook(TexturePipelineFixture fixture, SourceUsage usage,
        CompressionChoice choice, ImageColorSpace colorSpace, bool alpha, bool gray,
        out TextureFormat outFormat, out uint outMipLevels, out int outPayloadBytes)
    {
        List<byte> pixels = [];
        TexturePipelineFixture.FillRamp(pixels, Size, Size, alpha, gray);

        TextureAsset asset = new TextureAsset
        {
            EmbeddedWidth = Size,
            EmbeddedHeight = Size,
            ColorSpace = colorSpace,
            GenerateMipmaps = true,
            Usage = usage,
            Compression = choice,
        };

        Instance output =
            fixture.CreateOutput($"out_{fixture.Database.RootGroup.Instances.Count}");
        Assert.True(fixture.CookEmbedded(asset, CollectionsMarshal.AsSpan(pixels), output).IsOk);

        TextureResource record = new TextureResource();
        List<byte> payload = [];
        Assert.True(TexturePipelineFixture.ReadCooked(output, record, payload).IsOk);
        outFormat = record.Format;
        outMipLevels = record.MipLevels;
        outPayloadBytes = payload.Count;
    }

    /// The sum of per level block bytes for a full chain, which is the exact cooked size.
    private static int ExpectedCompressed(TextureFormat format, uint levels)
    {
        ulong total = 0;
        uint width = Size;
        uint height = Size;
        for (uint i = 0; i < levels; i++)
        {
            total += CompressedLevelBytes(format, width, height);
            width = (width > 1) ? width / 2 : 1;
            height = (height > 1) ? height / 2 : 1;
        }

        return (int)total;
    }
}
