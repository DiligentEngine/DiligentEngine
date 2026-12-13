using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Integration.TextureCompression;

/// Block compressed textures, end to end: encoded by the compressor, uploaded through the
/// runtime's block aware layout, sampled by a real shader on a real device, and read back.
///
/// INTEGRATION rather than unit, because every seam between those four is where this goes
/// wrong, and none of them is visible from either side alone.
///
/// A THEORY per backend where the Beef looped over the three inside one case, so a box with two
/// of them reports which one failed.
public class BcTextureProbeTests
{
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void BlockCompressedTexturesUploadAndSampleCorrectly(ProbeBackend kind)
    {
        using BcProbeFixture fixture = new BcProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // Each case is a solid colour in one format, with the channel it must come back
        // dominant in. BC5 keeps only red and green, so its blue is nought by construction.
        BcProbeCase[] cases =
        [
            new BcProbeCase("BC1-red", TextureFormat.BC1RGBAUnorm, 230, 20, 20, 0),
            new BcProbeCase("BC7-green", TextureFormat.BC7RGBAUnorm, 20, 220, 20, 1),
            new BcProbeCase("BC5-normalRG", TextureFormat.BC5RGUnorm, 200, 40, 0, 0),
            new BcProbeCase("ASTC-blue", TextureFormat.ASTC4x4Unorm, 20, 20, 225, 2),
            new BcProbeCase("BC6H-red", TextureFormat.BC6HRGBUfloat, 230, 20, 20, 0),
        ];

        foreach (BcProbeCase c in cases)
        {
            // Expected for ASTC on a desktop GPU, which is a mobile family; the leg runs on
            // hardware that has it.
            if (!BcTextureProbe.SupportsSampled(fixture.Device!, c.Format))
            {
                continue;
            }

            TextureViewHandle view = BcTextureProbe.MakeSolidBcTexture(fixture.Device!, c.Format,
                c.R, c.G, c.B, out TextureHandle tex);
            Assert.True(view.IsValid, $"{fixture.Kind} {c.Name}: the source texture built");

            CapturedImage img = BcTextureProbe.RenderTexturedCube(fixture, view);
            Assert.True(img.Valid, $"{fixture.Kind} {c.Name}: the cube rendered");

            BcTextureProbe.BrightestRgb(img, out uint pr, out uint pg, out uint pb);

            uint dominant = (c.Dominant == 0) ? pr : ((c.Dominant == 1) ? pg : pb);

            // It shows the TEXTURE rather than black: the dominant channel is clearly lit.
            Assert.True(dominant > 120,
                $"{fixture.Kind} {c.Name}: sampled ({pr},{pg},{pb}) is lit");

            // And the hue survived the decode, which is what says the upload put the right
            // block bytes at the right pitch. A wrong pitch smears or garbles it.
            if (c.Dominant != 0)
            {
                Assert.True(dominant > pr, $"{fixture.Kind} {c.Name}: beats red");
            }

            if (c.Dominant != 1)
            {
                Assert.True(dominant > pg, $"{fixture.Kind} {c.Name}: beats green");
            }

            if (c.Dominant != 2)
            {
                Assert.True(dominant > pb, $"{fixture.Kind} {c.Name}: beats blue");
            }

            TextureViewHandle viewRef = view;
            fixture.Device!.DestroyTextureView(ref viewRef);
            fixture.Device.DestroyTexture(ref tex);
        }
    }

    /// Found by the Beef port, and kept because it is cheap: the Vulkan transfer batch stored
    /// the data layout and never passed it to the buffer image copy, so a padded upload copied
    /// its padding in as texels.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void APaddedRowPitchUploadsWithoutItsPaddingBecomingPixels(ProbeBackend kind)
    {
        using BcProbeFixture fixture = new BcProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        TextureViewHandle view = BcTextureProbe.MakePaddedRgba8Texture(fixture.Device!,
            out TextureHandle tex);
        Assert.True(view.IsValid, $"{fixture.Kind}: the padded texture built");

        CapturedImage img = BcTextureProbe.RenderTexturedCube(fixture, view);
        Assert.True(img.Valid, $"{fixture.Kind}: the cube rendered");

        uint red = BcTextureProbe.CountDominant(img, 0);
        uint blue = BcTextureProbe.CountDominant(img, 2);

        Assert.True(red > 0, $"{fixture.Kind}: the texture reached the cube");

        // The padding never becomes a texel. With the row pitch ignored, half of them are
        // padding and the cube shows blue columns.
        Assert.True(blue == 0, $"{fixture.Kind}: no padding was sampled, blue={blue}");

        TextureViewHandle viewRef = view;
        fixture.Device!.DestroyTextureView(ref viewRef);
        fixture.Device.DestroyTexture(ref tex);
    }
}
