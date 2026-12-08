using System;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.Fonts.TrueType;
using Diligent.Imaging;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.VG.Backend.Tests;

/// Text effects on the GPU: a distance-field 'I' (one rectangle) baked at 48 px and drawn at
/// that size, so a pixel of the text is a texel of the bake. In an Encoded canvas a byte is
/// coverage, so a row's coverage sums to the widths it crosses: an outline adds its width each
/// side of the stem and leaves the stem as it was; a hard shadow lands its offset away.
///
/// A THEORY PER BACKEND, as the pixel probes are: the Beef looped all three inside one case.
public sealed class TextEffectProbeTests
{
    private const float StemX = 40.0f;

    private const float Baseline = 90.0f;

    private const uint Size = VGSceneRenderer.Size;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ADistanceFieldOutlinesWidthAndAShadowsOffsetInPixels(ProbeBackend kind)
    {
        string? path = BakedFontProbeTests.FindTestFont();
        if (path == null)
        {
            Assert.Skip("the repository's Roboto is not beside this checkout");
            return;
        }

        FontLoadOptions options = FontLoadOptions.DistanceField();
        options.PixelHeight = 48.0f;

        TrueTypeFontParser parser = new TrueTypeFontParser();
        Assert.True(parser.ParseFromFile(path, options).TryGetValue(out IFont? font));

        DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
        Assert.True(baker.Bake(font!, options).TryGetValue(out IFontAtlas? atlas));

        OwnedImageData texture = new OwnedImageData(atlas!.Width, atlas.Height,
            PixelFormat.RGBA8, atlas.PixelData,
            ImageColorSpace.Linear);

        Assert.True(atlas.TryGetRegion(atlas.GlyphFor('I'), out AtlasRegion region));
        float capTop = -region.OffsetY - options.Padding - 1.0f;
        uint middle = (uint)(Baseline - (capTop * 0.5f));

        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip($"no usable {kind} device, or no shader directory, on this machine");
            return;
        }

        CapturedImage? Draw(TextEffects effects) =>
            VGSceneRenderer.RenderScene(fixture, context =>
            {
                context.SetTextEffects(effects);
                context.DrawText("I", atlas, texture, new Float2(StemX, Baseline),
                    new Color(0.0f, 1.0f, 0.0f, 1.0f));
            }, 1, VGBlendSpace.Encoded);

        CapturedImage? plain = Draw(default);

        TextEffects outlined = default;
        outlined.OutlineWidth = 1.5f;
        outlined.OutlineColor = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        CapturedImage? outline = Draw(outlined);

        Assert.True((plain != null) && plain.Valid && (outline != null) && outline.Valid,
            "the scenes rendered");

        float stem = RowCoverage(plain!, middle, 1);
        float stemOutlined = RowCoverage(outline!, middle, 1);
        float ring = RowCoverage(outline!, middle, 0);
        string detail = $"{kind}: stem {stem} px, outlined {stemOutlined} px, "
            + $"outline {ring} px across";

        Assert.True(stem > 3.0f, detail);

        // Drawn as it was, over the outline.
        Assert.True(System.Math.Abs(stemOutlined - stem) < 0.5f, detail);

        // 1.5 px each side.
        Assert.True(System.Math.Abs(ring - 3.0f) < 0.6f, detail);

        TextEffects shadowed = default;
        shadowed.ShadowOffset = new Float2(5.0f, 3.0f);
        shadowed.ShadowColor = new Color(0.0f, 0.0f, 1.0f, 1.0f);
        CapturedImage? shadow = Draw(shadowed);
        Assert.True((shadow != null) && shadow.Valid);

        int stemRight = LastInked(shadow!, true, middle, 1);
        int shadowRight = LastInked(shadow!, true, middle, 2);
        uint stemColumn = (uint)(stemRight - 1);
        int stemBottom = LastInked(shadow!, false, stemColumn, 1);
        int shadowBottom = LastInked(shadow!, false, stemColumn + 5, 2);
        string edges = $"{kind}: right edges {stemRight}/{shadowRight}, "
            + $"bottoms {stemBottom}/{shadowBottom}";

        Assert.True(stemRight >= 0, edges);
        Assert.True(shadowRight - stemRight == 5, edges);
        Assert.True(shadowBottom - stemBottom == 3, edges);
    }

    /// A row's coverage summed, of one channel.
    private static float RowCoverage(CapturedImage image, uint y, int channel)
    {
        float sum = 0;
        for (uint x = 0; x < Size; x++)
        {
            sum += image.At(x, y)[channel] / 255.0f;
        }

        return sum;
    }

    /// The last column (or row) along a line where a channel passes half.
    private static int LastInked(CapturedImage image, bool alongRow, uint line, int channel)
    {
        int last = -1;
        for (uint i = 0; i < Size; i++)
        {
            Span<byte> pixel = alongRow ? image.At(i, line) : image.At(line, i);
            if (pixel[channel] > 127)
            {
                last = (int)i;
            }
        }

        return last;
    }
}
