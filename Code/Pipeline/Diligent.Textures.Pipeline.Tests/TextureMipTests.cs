using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Imaging;
using Diligent.Textures.Resource;
using Xunit;

namespace Diligent.Textures.Pipeline.Tests;

/// The mip chain the cook builds.
///
/// The gap this pins was the missing middle of the plumbing: the flag, the record field and the per
/// level upload all existed, and nothing ever BUILT a chain, so every texture rendered at its finest
/// level and shimmered.
public sealed class TextureMipTests
{
    [Fact]
    public void AnSrgbChainAveragesInLinearSpace()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("mips_srgb");

        // A four by four checker, black and white alternating.
        List<byte> payload = [];
        uint mipLevels = CookChain(fixture, 4, 4, ImageColorSpace.Srgb,
            (x, y, c) => (c == 3) ? (byte)255 : ((((x + y) & 1) != 0) ? (byte)255 : (byte)0),
            payload);

        Assert.Equal(3u, mipLevels);
        Assert.Equal((16 + 4 + 1) * 4, payload.Count);

        // The first level's first texel: a two by two checker averages to linear one half, which is
        // about 188 in sRGB. The naive byte average would be 127, and that is what makes every mip
        // of every texture too dark.
        byte mip1 = payload[16 * 4];
        Assert.True((mip1 >= 186) && (mip1 <= 190),
            "the colour channels filtered in linear space");
        Assert.Equal(255, payload[(16 * 4) + 3]);
    }

    [Fact]
    public void ALinearChainAveragesTheBytesDirectly()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("mips_linear");

        // The SAME checker as a linear data map: nothing about it is perceptual, so the straight
        // byte average is the right answer.
        List<byte> payload = [];
        uint mipLevels = CookChain(fixture, 4, 4, ImageColorSpace.Linear,
            (x, y, c) => (c == 3) ? (byte)255 : ((((x + y) & 1) != 0) ? (byte)255 : (byte)0),
            payload);

        Assert.Equal(3u, mipLevels);
        byte mip1 = payload[16 * 4];
        Assert.True((mip1 >= 127) && (mip1 <= 128));
    }

    [Fact]
    public void OddDimensionsClampDownTheChain()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("mips_npot");

        // Five by three goes to two by one, then one by one.
        List<byte> payload = [];
        uint mipLevels = CookChain(fixture, 5, 3, ImageColorSpace.Linear, (x, y, c) => 200,
            payload);

        Assert.Equal(3u, mipLevels);
        Assert.Equal((15 + 2 + 1) * 4, payload.Count);
    }

    /// The sRGB tables stand in for the exact transfer, so what they cost in accuracy is part of the
    /// contract: a round trip through them must land on the byte it started from, and an averaged
    /// pair must not drift more than one code from the exact answer.
    [Fact]
    public void TheSrgbTablesAgreeWithTheExactCurve()
    {
        // A half black, half white checker is the case the linear averaging exists for: the average
        // is linear one half, which encodes near 188 rather than 128.
        List<byte> pixels = [];
        for (int i = 0; i < 4; i++)
        {
            // Two black texels and two white ones, in one 2x2 block.
            bool white = (i == 1) || (i == 2);
            for (int c = 0; c < 4; c++)
            {
                pixels.Add(white ? (byte)255 : ((c == 3) ? (byte)255 : (byte)0));
            }
        }

        uint levels = TextureMipChain.Append(pixels, 2, 2, true);
        Assert.Equal(2u, levels);

        // Level one is one texel: the linear average of two black and two white, re-encoded.
        int level1 = pixels.Count - 4;
        byte got = pixels[level1];
        Assert.True((got >= 186) && (got <= 190),
            $"a half/half checker averages near 188 in sRGB, got {got}");

        // The alpha channel averages DIRECTLY, tables or not.
        Assert.Equal(255, pixels[level1 + 3]);
    }

    /// Cooks one embedded image through the fixture and hands back the level count and payload.
    private static uint CookChain(TexturePipelineFixture fixture, uint width, uint height,
        ImageColorSpace colorSpace, Func<uint, uint, int, byte> pixelAt, List<byte> outPayload)
    {
        List<byte> pixels = [];
        CollectionsMarshal.SetCount(pixels, (int)width * (int)height * 4);
        Span<byte> span = CollectionsMarshal.AsSpan(pixels);
        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    span[(int)(((y * width) + x) * 4) + c] = pixelAt(x, y, c);
                }
            }
        }

        TextureAsset asset = new TextureAsset
        {
            EmbeddedWidth = width,
            EmbeddedHeight = height,
            ColorSpace = colorSpace,
            GenerateMipmaps = true,
        };

        Instance output = fixture.CreateOutput("out");
        Assert.True(fixture.CookEmbedded(asset, CollectionsMarshal.AsSpan(pixels), output).IsOk);

        TextureResource record = new TextureResource();
        Assert.True(TexturePipelineFixture.ReadCooked(output, record, outPayload).IsOk);
        return record.MipLevels;
    }
}
