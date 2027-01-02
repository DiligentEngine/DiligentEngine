namespace Diligent.Textures.Compression.Tests;

using Diligent.RHI;
using Xunit;
using static Diligent.Textures.Compression.TextureCompression;
using TextureUsage = Diligent.Textures.Compression.TextureUsage;

/// The format policy: what a source's semantics plus a target's capabilities cook to, and the exact
/// byte count the chosen format then occupies.
public sealed class CompressionPolicyTests
{
    [Fact]
    public void ThePolicyTableOnABcTarget()
    {
        TargetProfile bc = TargetProfile.Desktop;
        TextureFormat uncompressed = TextureFormat.RGBA8Unorm;

        // Colour: opaque by default goes to BC1, alpha forces BC7, and an authored Quality forces
        // BC7 even when opaque. The sRGB variants follow the flag.
        Assert.Equal(TextureFormat.BC1RGBAUnorm,
            ResolveCompressedFormat(TextureUsage.Color, false, false, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));
        Assert.Equal(TextureFormat.BC1RGBAUnormSrgb,
            ResolveCompressedFormat(TextureUsage.Color, true, false, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            ResolveCompressedFormat(TextureUsage.Color, false, true, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));
        Assert.Equal(TextureFormat.BC7RGBAUnormSrgb,
            ResolveCompressedFormat(TextureUsage.Color, true, true, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            ResolveCompressedFormat(TextureUsage.Color, false, false, false,
                CompressionChoice.Quality, 256, 256, bc, uncompressed));

        // A normal map goes to BC7 linear rather than BC5, and a single channel mask to BC4. Both
        // ignore the sRGB flag.
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            ResolveCompressedFormat(TextureUsage.Normal, false, false, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));
        Assert.Equal(TextureFormat.BC4RUnorm,
            ResolveCompressedFormat(TextureUsage.Mask, false, false, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));

        // A packed mask authored as one carries distinct channels, so it goes to BC7 linear and
        // never to channel dropping BC4.
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            ResolveCompressedFormat(TextureUsage.Mask, false, false, true,
                CompressionChoice.Default, 256, 256, bc, uncompressed));

        // The escape hatches: an authored None, and anything small enough to be interface art.
        Assert.Equal(uncompressed,
            ResolveCompressedFormat(TextureUsage.Color, true, true, false,
                CompressionChoice.None, 256, 256, bc, uncompressed));
        Assert.Equal(uncompressed,
            ResolveCompressedFormat(TextureUsage.Color, true, false, false,
                CompressionChoice.Default, 64, 64, bc, uncompressed));

        // HDR has its own row.
        Assert.Equal(TextureFormat.BC6HRGBUfloat,
            ResolveCompressedFormat(TextureUsage.HDR, false, false, false,
                CompressionChoice.Default, 256, 256, bc, uncompressed));

        // A target with no family this build can encode stays uncompressed whatever the usage.
        TargetProfile none = new TargetProfile();
        Assert.Equal(uncompressed,
            ResolveCompressedFormat(TextureUsage.Color, false, true, false,
                CompressionChoice.Default, 256, 256, none, uncompressed));
    }

    [Fact]
    public void ThePolicyTableOnAnAstcTarget()
    {
        TargetProfile astc = TargetProfile.Mobile;
        TextureFormat uncompressed = TextureFormat.RGBA8Unorm;

        // One 4x4 format covers every low dynamic range usage, and sRGB applies only to colour.
        Assert.Equal(TextureFormat.ASTC4x4UnormSrgb,
            ResolveCompressedFormat(TextureUsage.Color, true, true, false,
                CompressionChoice.Default, 256, 256, astc, uncompressed));
        Assert.Equal(TextureFormat.ASTC4x4Unorm,
            ResolveCompressedFormat(TextureUsage.Color, false, false, false,
                CompressionChoice.Default, 256, 256, astc, uncompressed));
        Assert.Equal(TextureFormat.ASTC4x4Unorm,
            ResolveCompressedFormat(TextureUsage.Normal, false, false, false,
                CompressionChoice.Default, 256, 256, astc, uncompressed));
        Assert.Equal(TextureFormat.ASTC4x4Unorm,
            ResolveCompressedFormat(TextureUsage.Mask, true, false, false,
                CompressionChoice.Default, 256, 256, astc, uncompressed));

        // The same escape hatches as BC, and ASTC has no HDR row yet.
        Assert.Equal(uncompressed,
            ResolveCompressedFormat(TextureUsage.Color, true, false, false,
                CompressionChoice.None, 256, 256, astc, uncompressed));
        Assert.Equal(uncompressed,
            ResolveCompressedFormat(TextureUsage.Color, true, false, false,
                CompressionChoice.Default, 64, 64, astc, uncompressed));
        Assert.Equal(uncompressed,
            ResolveCompressedFormat(TextureUsage.HDR, false, false, false,
                CompressionChoice.Default, 256, 256, astc, uncompressed));

        // A target with BOTH families prefers BC, desktop first.
        TargetProfile both = new TargetProfile(true, true, false);
        Assert.Equal(TextureFormat.BC1RGBAUnorm,
            ResolveCompressedFormat(TextureUsage.Color, false, false, false,
                CompressionChoice.Default, 256, 256, both, uncompressed));
    }

    [Fact]
    public void TheHdrRowIsBc6hOnBcTargetsAndUncompressedElsewhere()
    {
        Assert.Equal(TextureFormat.BC6HRGBUfloat,
            ResolveCompressedFormat(TextureUsage.HDR, false, false, false,
                CompressionChoice.Default, 512, 256, TargetProfile.Desktop,
                TextureFormat.RGBA32Float));

        // Mobile has no BC6H; the ASTC HDR profile is the follow up.
        Assert.Equal(TextureFormat.RGBA32Float,
            ResolveCompressedFormat(TextureUsage.HDR, false, false, false,
                CompressionChoice.Default, 512, 256, TargetProfile.Mobile,
                TextureFormat.RGBA32Float));

        // And the authored escape and the small texture escape still apply.
        Assert.Equal(TextureFormat.RGBA32Float,
            ResolveCompressedFormat(TextureUsage.HDR, false, false, false,
                CompressionChoice.None, 512, 256, TargetProfile.Desktop,
                TextureFormat.RGBA32Float));
        Assert.Equal(TextureFormat.RGBA32Float,
            ResolveCompressedFormat(TextureUsage.HDR, false, false, false,
                CompressionChoice.Default, 32, 32, TargetProfile.Desktop,
                TextureFormat.RGBA32Float));
    }

    [Fact]
    public void BlockCompressedSizeCountsWholeBlocks()
    {
        // 256 by 256 is 64 by 64 blocks, which is 4096 of them. BC1 and BC4 are eight bytes a
        // block; BC3, BC5 and BC7 are sixteen.
        Assert.Equal(4096ul * 8, BlockCompressedSize(TextureFormat.BC1RGBAUnorm, 256, 256));
        Assert.Equal(4096ul * 8, BlockCompressedSize(TextureFormat.BC4RUnorm, 256, 256));
        Assert.Equal(4096ul * 16, BlockCompressedSize(TextureFormat.BC7RGBAUnorm, 256, 256));
        Assert.Equal(4096ul * 16, BlockCompressedSize(TextureFormat.BC5RGUnorm, 256, 256));

        // A level that is not a multiple of four rounds UP: 65 becomes seventeen blocks.
        Assert.Equal(17ul * 17 * 16, BlockCompressedSize(TextureFormat.BC7RGBAUnorm, 65, 65));
    }
}
