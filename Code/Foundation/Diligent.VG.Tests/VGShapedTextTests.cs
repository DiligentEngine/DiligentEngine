using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Single-line text in a font with a shaper is shaped, so its ligatures draw, and shaped once.
public class VGShapedTextTests
{
    [Fact]
    public void TextInAFontWithAShaperIsShapedOnceSoLigaturesDraw()
    {
        LigatureShaper shaper = new LigatureShaper();
        CachedFont font = new CachedFont(new LigatureFont(), new LigatureAtlas(), shaper);
        OneFontService service = new OneFontService
        {
            Font = font,
        };

        VGContext context = new VGContext();
        context.SetFontService(service);

        context.DrawText("fi", font, new Float2(0.0f, 20.0f), Color.White);
        Assert.Equal(1, Quads(context)); // one ligature glyph, not f and i
        context.DrawText("fi", font, new Rectangle(0, 0, 100, 20), TextAlignment.Center,
            VerticalAlignment.Middle, Color.White);
        Assert.Equal(2, Quads(context));
        Assert.Equal(1, shaper.Calls); // shaped once, then drawn from the cache
        Assert.Equal(1u, context.ShapedTextCount);

        context.Clear();
        context.DrawText("fi", font, new Float2(0.0f, 20.0f), Color.White);
        Assert.Equal(1, shaper.Calls); // across frames too
    }

    /// Centred by the shaped width, as the unshaped path centres by the measured one.
    [Fact]
    public void ShapedTextIsAlignedByItsShapedWidth()
    {
        CachedFont font = new CachedFont(new LigatureFont(), new LigatureAtlas(),
            new LigatureShaper());
        OneFontService service = new OneFontService
        {
            Font = font,
        };

        VGContext context = new VGContext();
        context.SetFontService(service);

        // The ligature is 12 wide in a 100 wide box: its pen starts at 44.
        context.DrawText("fi", font, new Rectangle(0, 0, 100, 20), TextAlignment.Center,
            VerticalAlignment.Middle, Color.White);
        VGBatch batch = context.GetBatch();
        Assert.True(batch.Vertices.Count >= 4);

        float minX = float.MaxValue;
        foreach (VGVertex vertex in batch.Vertices)
        {
            minX = Min(minX, vertex.Position.X);
        }

        Assert.True(Abs(minX - 44.0f) < 0.01f,
            string.Create(CultureInfo.InvariantCulture, $"left edge {minX}"));
    }

    /// The test font's ascent is 10 and its descent -3 (below the baseline, as fonts report it),
    /// and its glyphs stand 8 tall on the baseline: in a 20 tall box the baseline sits at 17, the
    /// descent above the bottom, not 3 below it.
    [Fact]
    public void BottomAlignedTextKeepsItsDescendersInTheBoxShapedOrNot()
    {
        for (int pass = 0; pass < 2; pass++)
        {
            bool shaped = pass == 1;
            CachedFont font = new CachedFont(new LigatureFont(), new LigatureAtlas(),
                shaped ? new LigatureShaper() : null);
            OneFontService service = new OneFontService
            {
                Font = font,
            };

            VGContext context = new VGContext();
            context.SetFontService(service);

            context.DrawText("fi", font, new Rectangle(0, 0, 100, 20), TextAlignment.Left,
                VerticalAlignment.Bottom, Color.White);
            VGBatch batch = context.GetBatch();
            Assert.NotEmpty(batch.Vertices);

            float lowest = float.MinValue;
            foreach (VGVertex vertex in batch.Vertices)
            {
                lowest = Max(lowest, vertex.Position.Y);
            }

            Assert.True(Abs(lowest - 17.0f) < 0.01f, string.Create(
                CultureInfo.InvariantCulture, $"shaped {shaped}: lowest {lowest}"));
        }
    }

    private static int Quads(VGContext context)
    {
        int quads = 0;
        foreach (VGCommand command in context.GetBatch().Commands)
        {
            quads += command.IndexCount / 6;
        }

        return quads;
    }

    /// Glyph 70 is 'f' alone, 73 'i' alone.
    private sealed class LigatureFont : IFont
    {
        public string FamilyName => "Lig";

        public Span<byte> SourceData => default;

        public FontMetrics Metrics => new FontMetrics(10.0f, -3.0f, 0.0f, 13.0f, 1.0f);

        public float PixelHeight => 13.0f;

        public GlyphInfo GetGlyphInfo(int codepoint)
        {
            GlyphInfo info = default;
            info.Codepoint = codepoint;
            info.GlyphIndex = (codepoint == 'f') ? 70 : 73;
            info.AdvanceWidth = 8.0f;
            return info;
        }

        public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

        public bool HasGlyph(int codepoint) => true;

        public float MeasureString(ReadOnlySpan<char> text) => 8.0f * text.Length;

        public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
        {
            outPositions.Clear();
            return MeasureString(text);
        }
    }

    /// Turns "fi" into one glyph (77), as a real shaper's ligature does, and counts its calls.
    private sealed class LigatureShaper : ClusterTextShaper
    {
        public int Calls { get; private set; }

        public override Result<float, FontLoadResult> ShapeText(IFont font,
            ReadOnlySpan<char> text, List<GlyphPosition> outPositions) =>
            ShapeText(font, text, 0, 0, outPositions);

        public override Result<float, FontLoadResult> ShapeText(IFont font,
            ReadOnlySpan<char> text, float startX, float startY,
            List<GlyphPosition> outPositions)
        {
            Calls++;
            outPositions.Clear();
            GlyphPosition glyph = new GlyphPosition
            {
                X = startX,
                Y = startY,
                Advance = 12.0f,
                GlyphId = text.SequenceEqual("fi") ? 77 : 70,
                ClusterLength = text.Length,
            };

            outPositions.Add(glyph);
            return 12.0f;
        }

        public override Result<float, FontLoadResult> ShapeTextWrapped(IFont font,
            ReadOnlySpan<char> text, float maxWidth, List<GlyphPosition> outPositions)
        {
            Result<float, FontLoadResult> shaped = ShapeText(font, text, outPositions);
            if (shaped.TryGetError(out FontLoadResult error))
            {
                return error;
            }

            return 13.0f;
        }

        public override void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints,
            List<int> outGlyphs) => outGlyphs.Clear();

        protected override Result<float, FontLoadResult> ShapeRun(ShapeRequest request,
            List<uint> codepoints, List<int> offsets, int start, int end,
            RunDirection direction, float x, float y, List<GlyphPosition> outPositions) =>
            ShapeText(request.Fonts[0], request.Text, x, y, outPositions);
    }

    /// Holds glyphs 70, 73 and 77.
    private sealed class LigatureAtlas : IFontAtlas
    {
        public uint Width => 64;

        public uint Height => 64;

        public Span<byte> PixelData => default;

        public Float2 WhitePixelUV => new Float2(0.5f, 0.5f);

        public int GlyphFor(int codepoint) => (codepoint == 'f') ? 70 : 73;

        public bool Contains(int glyphId) =>
            (glyphId == 70) || (glyphId == 73) || (glyphId == 77);

        public bool TryGetRegion(int glyphId, out AtlasRegion region)
        {
            region = Contains(glyphId)
                ? new AtlasRegion(0, 0, 8, 8, 0.0f, -8.0f, 8.0f)
                : default;
            return Contains(glyphId);
        }

        public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY,
            out GlyphQuad quad)
        {
            quad = default;
            if (!Contains(glyphId))
            {
                return false;
            }

            quad = new GlyphQuad(cursorX, cursorY - 8.0f, cursorX + 8.0f, cursorY, 0, 0, 0.125f,
                0.125f);
            cursorX += 8.0f;
            return true;
        }

        public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
        {
            float cursor = x;
            return GetGlyphQuad(glyphId, ref cursor, y, out quad);
        }
    }

    private sealed class OneFontService : IFontService
    {
        public CachedFont? Font { get; set; }

        public OwnedImageData Texture { get; } =
            new OwnedImageData(64, 64, PixelFormat.RGBA8, default, ImageColorSpace.Linear);

        public string DefaultFontFamily => "Lig";

        public CachedFont? GetFont(float pixelHeight) => Font;

        public CachedFont? GetFont(string familyName, float pixelHeight) => Font;

        public ImageData? GetAtlasTexture(CachedFont? font) => Texture;

        public ImageData? GetAtlasTexture(string familyName, float pixelHeight) => Texture;

        public void ReleaseFont(CachedFont? font)
        {
        }

        public bool HasFamily(string familyName) => true;
    }
}
