namespace Diligent.VG.Backend.Tests;

using System;
using System.IO;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Fonts.Coverage.Baker;
using Diligent.Fonts.Resource;
using Diligent.Fonts.TrueType;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.RHI.TestSupport;
using Xunit;
using Path = Diligent.VG.Path;

/// The baked font net.
///
/// The SAME text at the SAME size, once through the service that rasterises on demand, which is
/// the development path, and once through the BAKED wrappers a cooked font resource loads into,
/// must come out as near enough the same pixels: the bake IS a snapshot of that same rasteriser.
/// A divergence means the baked draw path is lying about its regions, coordinates or metrics,
/// which is what jumbled text on screen actually is.
public sealed class BakedFontProbeTests
{
    private const string ProbeText = "AVWaji 42";

    private const uint Size = VGSceneRenderer.Size;

    /// Walks up for the repository's own font, the same way the shader root is found.
    internal static string? FindTestFont()
    {
        DirectoryInfo? directory = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (int depth = 0; (depth < 12) && (directory != null); depth++)
        {
            string candidate = System.IO.Path.Combine(directory.FullName,
                "Data/Engine/Fonts/roboto/Roboto-Regular.ttf");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    [Fact]
    public void TheBakedPathMatchesTheOnDemandPath()
    {
        using VGProbeFixture fixture = new VGProbeFixture();
        if (!fixture.Ready)
        {
            Assert.Skip("no usable Vulkan device, or no shader directory, on this machine");
            return;
        }

        string? fontPath = FindTestFont();
        if (fontPath == null)
        {
            Assert.Skip("the repository's Roboto is not beside this checkout");
            return;
        }

        byte[] ttfBytes = File.ReadAllBytes(fontPath);
        Assert.NotEmpty(ttfBytes);

        // Path A: rasterise on demand, which is the development path and the ground truth.
        using TrueTypeFontService ttfService = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success, ttfService.LoadFont("Roboto", fontPath));

        CachedFont? ttfFont = ttfService.GetFont("Roboto", 20.0f);
        Assert.NotNull(ttfFont);

        // The service serves its CLOSEST loaded size rather than the one asked for, so the bake
        // has to target the size strip A actually rendered at, or this compares two different
        // sizes and calls the difference a bug.
        float servedSize = ttfFont!.Font.PixelHeight;

        CapturedImage? ttfPixels = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.SetFontService(ttfService);
            context.DrawText(ProbeText, ttfFont, new Float2(4.0f, 60.0f),
                new Color(1, 1, 1, 1));
        });

        // Path B: the BAKED wrappers, which are the very objects a cooked font resource loads
        // into.
        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = servedSize;

        Assert.True(FontBaker.Bake(ttfBytes, options).TryGetValue(out BakedFontData? baked),
            "the bake succeeded");

        baked!.Detach(out Fonts.Coverage.BakedFont? bakedFont,
            out Fonts.Coverage.BakedFontAtlas? bakedAtlas);

        Font product = new Font();
        product.SetFamily("Roboto");

        FontEntry entry = new FontEntry
        {
            PixelHeight = servedSize,
            Font = bakedFont,
            Atlas = bakedAtlas,
            AtlasImage = FontAtlasTexture.ExpandR8ToRGBA8(bakedAtlas!),
        };

        Assert.NotNull(entry.AtlasImage);
        product.AddEntry(entry);

        using ResourceFontService bakedService = new ResourceFontService();
        bakedService.AddFont(product);

        CachedFont? cookedFont = bakedService.GetFont("Roboto", servedSize);
        Assert.NotNull(cookedFont);

        CapturedImage? bakedPixels = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.SetFontService(bakedService);
            context.DrawText(ProbeText, cookedFont, new Float2(4.0f, 60.0f),
                new Color(1, 1, 1, 1));
        });

        // Written out for eyes on diagnosis when this fails.
        SaveProbe(ttfPixels, "font-probe-ttf.png");
        SaveProbe(bakedPixels, "font-probe-baked.png");

        Assert.True((ttfPixels != null) && ttfPixels.Valid, "the on demand strip rendered");
        Assert.True((bakedPixels != null) && bakedPixels.Valid, "the baked strip rendered");

        // Both drew SOMETHING...
        Assert.True(InkedPixels(ttfPixels!) > 100, "the on demand strip has ink");
        Assert.True(InkedPixels(bakedPixels!) > 100, "the baked strip has ink");

        // ...and the same something. Beyond the antialiasing noise the two must agree, because
        // one is a snapshot of the other.
        double mismatch = MismatchFraction(ttfPixels!, bakedPixels!);
        Assert.True(mismatch < 0.02, $"and they agree: {mismatch:P2} of pixels differ");
    }

    private static void SaveProbe(CapturedImage? pixels, string name)
    {
        if ((pixels == null) || !pixels.Valid)
        {
            return;
        }

        Imaging.Image image = new Imaging.Image(Size, Size, PixelFormat.RGBA8,
            pixels.Rgba);
        _ = ImageIO.SaveImage(image, name, ImageFileFormat.PNG);
    }

    /// How many pixels have no acceptable match anywhere in a one pixel neighbourhood.
    ///
    /// The slack absorbs the sub pixel placement difference between the on demand path's
    /// floating point quads and the baked path's integer regions, while still catching the
    /// jumble: overlapping or wrongly scaled glyphs disagree however far you look.
    private static double MismatchFraction(CapturedImage a, CapturedImage b)
    {
        if (!a.Valid || !b.Valid)
        {
            return 1.0;
        }

        int mismatched = 0;
        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                Span<byte> pa = a.At(x, y);
                int best = 255;

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = (int)x + dx;
                        int ny = (int)y + dy;
                        if ((nx < 0) || (ny < 0) || (nx >= (int)Size) || (ny >= (int)Size))
                        {
                            continue;
                        }

                        best = System.Math.Min(best,
                            ChannelDelta(pa, b.At((uint)nx, (uint)ny)));
                    }
                }

                if (best > 32)
                {
                    mismatched++;
                }
            }
        }

        return mismatched / ((double)Size * Size);
    }

    private static int ChannelDelta(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        int delta = 0;
        for (int c = 0; c < 3; c++)
        {
            int d = a[c] - b[c];
            delta = System.Math.Max(delta, (d < 0) ? -d : d);
        }

        return delta;
    }

    private static int InkedPixels(CapturedImage image)
    {
        if (!image.Valid)
        {
            return 0;
        }

        int inked = 0;
        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                if (image.At(x, y)[0] > 40)
                {
                    inked++;
                }
            }
        }

        return inked;
    }
}
