using System;
using System.Collections.Generic;
using Diligent.Core;
using MsdfGen;
using Xunit;
using static MsdfGen.MsdfGenNative;

namespace Diligent.Fonts.DistanceField.Baker.Tests;

/// Baking a real typeface through msdfgen.
///
/// These are ORIENTATION and WINDING tests above all. Both mistakes produce an atlas that is full
/// of plausible looking data and renders as garbage, and neither shows up in a dimension or
/// region check.
public sealed class DistanceFieldBakerTests
{
    [Fact]
    public void TheBakerClaimsTrueTypeAndOnlyInDistanceFieldMode()
    {
        using TrueTypeFontProbe probe = new TrueTypeFontProbe();
        Assert.NotNull(probe.Font);

        DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
        Assert.True(baker.SupportsExtension(".ttf"));
        Assert.True(baker.SupportsExtension(".OTF"));
        Assert.False(baker.SupportsExtension(".png"));

        Assert.True(baker.CanBake(probe.Font, BakeOptions()));

        // A coverage request belongs to the raster baker, not this one.
        FontLoadOptions coverage = FontLoadOptions.Default();
        coverage.AtlasMode = AtlasMode.Coverage;
        Assert.False(baker.CanBake(probe.Font, coverage));

        // And without the options there is no mode to check, so it claims nothing: saying yes
        // here would take every coverage bake as well.
        Assert.False(baker.CanBake(probe.Font));
        Assert.False(baker.CanBake(null!, BakeOptions()));
    }

    /// The orientation test. 'F' is strongly TOP heavy, so a vertical flip inverts which half its
    /// ink sits in; and a reversed winding makes msdfgen fill the exterior, which floods nearly
    /// the whole cell.
    [Fact]
    public void GlyphsAreUprightAndNotInsideOut()
    {
        using Baked baked = Baked.Of(BakeOptions());
        Assert.NotNull(baked.Atlas);

        InkStats f = InkStats.Analyze(baked.Atlas, 'F');
        Assert.True(f.Total > 0, "'F' baked something");

        // 'F' is thin strokes: it fills a fraction of its cell. A reversed winding fills nearly
        // all of it, which this catches without needing to know the exact fraction.
        Assert.True(f.Total < (f.CellWidth * f.CellHeight) / 2,
            $"'F' filled {f.Total} of {f.CellWidth * f.CellHeight} texels, so it is inside out");

        // Top bar plus middle bar plus the stem: the top half carries more ink than the bottom.
        // Flipped, this reverses.
        Assert.True(f.TopHalf > f.BottomHalf,
            $"'F' has {f.TopHalf} above and {f.BottomHalf} below, so it is upside down");
    }

    /// A descender must keep its tail. If the projection mis-registers the glyph in its cell, the
    /// bottom comes out empty and 'g' renders like 'a'.
    [Fact]
    public void DescendersKeepTheirTail()
    {
        using Baked baked = Baked.Of(BakeOptions());
        Assert.NotNull(baked.Atlas);

        InkStats g = InkStats.Analyze(baked.Atlas, 'g');
        InkStats o = InkStats.Analyze(baked.Atlas, 'o');
        Assert.True(g.Total > 0);
        Assert.True(o.Total > 0);

        Assert.True(g.CellHeight > o.CellHeight,
            "'g' hangs below the baseline and 'o' does not");
        Assert.True(g.MaxRow > (g.CellHeight * 2) / 3,
            $"'g' has no ink below row {g.MaxRow} of {g.CellHeight}, so the tail was lost");
    }

    /// A space has no outline, so no cell is generated for it, but it MUST still carry its
    /// advance. The raster baker gets this free from stb's packer; here it is done by hand, which
    /// is exactly why it needs a test.
    [Fact]
    public void BlankGlyphsGetAnAdvanceOnlyRegion()
    {
        FontLoadOptions options = BakeOptions();
        options.FirstCodepoint = 32;
        options.LastCodepoint = 126;

        using Baked baked = Baked.Of(options);
        Assert.NotNull(baked.Atlas);
        Assert.NotNull(baked.Font);

        Assert.True(baked.Atlas.TryGetRegion(baked.Atlas.GlyphFor(' '),
            out AtlasRegion space));
        Assert.True(space.IsEmpty, "nothing to draw");
        Assert.True(space.AdvanceX > 0, "but the cursor steps");

        float cursorX = 10.0f;
        Assert.False(baked.Atlas.GetGlyphQuad(baked.Atlas.GlyphFor(' '), ref cursorX, 20.0f,
            out _));
        Assert.True(System.Math.Abs(cursorX - (10.0f + space.AdvanceX)) < 0.001f);

        // The advance is the font's own, rescaled from the size it was parsed at to the size it
        // was baked at.
        float toBakeScale = options.PixelHeight / baked.Font.PixelHeight;
        float expected = baked.Font.GetGlyphInfo(' ').AdvanceWidth * toBakeScale;
        Assert.True(System.Math.Abs(space.AdvanceX - expected) < (expected * 0.02f),
            $"space advance {space.AdvanceX}, expected about {expected}");
    }

    /// Alpha holds the true distance, round where the multi-channel field is square: an outline
    /// or a glow past the edge reads it, where the median of the three channels keeps a corner
    /// square.
    [Fact]
    public void AlphaHoldsTheTrueDistance()
    {
        using Baked baked = Baked.Of(BakeOptions());
        Assert.NotNull(baked.Atlas);

        // 'I' is one rectangle: four outer corners and nothing else.
        Assert.True(baked.Atlas.TryGetRegion(baked.Atlas.GlyphFor('I'),
            out AtlasRegion region));
        Span<byte> pixels = baked.Atlas.PixelData;
        int width = (int)baked.Atlas.Width;
        int medianInside = 0;
        int alphaInside = 0;
        int agree = 0;
        int medianGrown = 0;
        int alphaGrown = 0;

        // 0.5 is the edge; 0.15 is 1.4 texels out with the baker's four texel range.
        byte grownAt = (byte)(0.15f * 255.0f);
        for (int row = 0; row < region.Height; row++)
        {
            for (int column = 0; column < region.Width; column++)
            {
                int at = (((region.Y + row) * width) + region.X + column) * 4;
                int median = InkStats.Median(pixels[at], pixels[at + 1], pixels[at + 2]);
                byte alpha = pixels[at + 3];
                bool inMedian = median > 127;
                bool inAlpha = alpha > 127;
                medianInside += inMedian ? 1 : 0;
                alphaInside += inAlpha ? 1 : 0;
                agree += (inMedian == inAlpha) ? 1 : 0;
                medianGrown += (median > grownAt) ? 1 : 0;
                alphaGrown += (alpha > grownAt) ? 1 : 0;
            }
        }

        int cells = region.Width * region.Height;
        Assert.True(medianInside > 0);

        // The same glyph: the two edges agree but for antialiasing along the outline.
        Assert.True(agree >= cells * 98 / 100, $"agree {agree} of {cells}");

        // Alpha is a field, not a constant 255: the cell's margin reads outside.
        Assert.True(alphaInside < cells / 2, $"alpha inside {alphaInside} of {cells}");

        // Grown past the edge, both cover more than the glyph; the round corners cover less.
        Assert.True(alphaGrown > alphaInside);
        Assert.True(alphaGrown < medianGrown,
            $"grown: alpha {alphaGrown}, median {medianGrown}");
    }

    /// An effects font bakes a wider field, so an outline or a glow reaches further past the
    /// edge; the cells are padded to half the range so the field is not cut at their edge.
    [Fact]
    public void AWiderDistanceRangeSpreadsTheFieldFurtherAndPadsTheCellsForIt()
    {
        FontLoadOptions narrowOptions = BakeOptions();
        narrowOptions.DistanceFieldRange = 4.0f;
        FontLoadOptions wideOptions = BakeOptions();
        wideOptions.DistanceFieldRange = 12.0f;

        using Baked narrow = Baked.Of(narrowOptions);
        using Baked wide = Baked.Of(wideOptions);
        Assert.NotNull(narrow.Atlas);
        Assert.NotNull(wide.Atlas);

        Assert.True(System.Math.Abs(narrow.Atlas.DistanceFieldRange - 4.0f) < 0.001f);
        Assert.True(System.Math.Abs(wide.Atlas.DistanceFieldRange - 12.0f) < 0.001f);

        Assert.True(narrow.Atlas.TryGetRegion(narrow.Atlas.GlyphFor('I'),
            out AtlasRegion narrowI));
        Assert.True(wide.Atlas.TryGetRegion(wide.Atlas.GlyphFor('I'), out AtlasRegion wideI));

        // Half the range is 6 texels, past the default padding of 4: two more each side.
        Assert.Equal(narrowI.Width + 4, wideI.Width);
        Assert.True(System.Math.Abs(wideI.OffsetX - (narrowI.OffsetX - 2.0f)) < 0.001f);

        // Along the middle row, from the stem out, alpha falls a third as fast: the texels still
        // reading above zero past the edge are about three times as many.
        int narrowReach = Reach(narrow.Atlas, narrowI);
        int wideReach = Reach(wide.Atlas, wideI);
        Assert.True(wideReach >= narrowReach * 5 / 2,
            $"outside texels reading the field: {narrowReach} and {wideReach}");

        static int Reach(IFontAtlas atlas, AtlasRegion region)
        {
            Span<byte> pixels = atlas.PixelData;
            int row = region.Y + (region.Height / 2);
            int count = 0;
            for (int column = 0; column < region.Width; column++)
            {
                byte alpha = pixels[(((row * (int)atlas.Width) + region.X + column) * 4) + 3];
                if ((alpha > 0) && (alpha < 128))
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// The generation fans out across workers, so the pack order and every baked byte have to be
    /// scheduling independent. Two bakes of the same font must agree exactly.
    [Fact]
    public void BakingIsDeterministic()
    {
        using Baked first = Baked.Of(BakeOptions());
        using Baked second = Baked.Of(BakeOptions());
        Assert.NotNull(first.Atlas);
        Assert.NotNull(second.Atlas);

        Assert.Equal(first.Atlas.Width, second.Atlas.Width);
        Assert.Equal(first.Atlas.Height, second.Atlas.Height);

        // Every region in the same place.
        for (int codepoint = 32; codepoint <= 126; codepoint++)
        {
            Assert.Equal(first.Atlas.GlyphFor(codepoint), second.Atlas.GlyphFor(codepoint));
            bool hasFirst = first.Atlas.TryGetRegion(first.Atlas.GlyphFor(codepoint),
                out AtlasRegion a);
            bool hasSecond = second.Atlas.TryGetRegion(second.Atlas.GlyphFor(codepoint),
                out AtlasRegion b);
            Assert.Equal(hasFirst, hasSecond);
            if (!hasFirst)
            {
                continue;
            }

            Assert.Equal(a.X, b.X);
            Assert.Equal(a.Y, b.Y);
            Assert.Equal(a.Width, b.Width);
            Assert.Equal(a.Height, b.Height);
            Assert.Equal(a.AdvanceX, b.AdvanceX);
        }

        // And every byte the same.
        Assert.True(first.Atlas.PixelData.SequenceEqual(second.Atlas.PixelData),
            "the two bakes differ byte for byte");
    }

    [Fact]
    public void TheAtlasCarriesItsRangeAndAWhiteTexel()
    {
        using Baked baked = Baked.Of(BakeOptions());
        Assert.NotNull(baked.Atlas);

        // The shader divides by the range to recover a screen-space edge, so it has to travel
        // with the pixels rather than being assumed.
        Assert.True(baked.Atlas.DistanceFieldRange > 0);
        Assert.Equal(AtlasMode.DistanceField, baked.Atlas.Mode);
        Assert.Equal((int)baked.Atlas.Width * (int)baked.Atlas.Height * 4,
            baked.Atlas.PixelData.Length);

        Float2 uv = baked.Atlas.WhitePixelUV;
        Assert.True((uv.X > 0) && (uv.X < 1));
        Assert.True((uv.Y > 0) && (uv.Y < 1));

        int x = (int)(uv.X * baked.Atlas.Width);
        int y = (int)(uv.Y * baked.Atlas.Height);
        int index = ((y * (int)baked.Atlas.Width) + x) * 4;
        Span<byte> pixels = baked.Atlas.PixelData;
        Assert.Equal(255, pixels[index]);
        Assert.Equal(255, pixels[index + 1]);
        Assert.Equal(255, pixels[index + 2]);
        Assert.Equal(255, pixels[index + 3]);
    }

    /// An atlas too small for a single cell has nowhere to pack, and must say so rather than
    /// returning an empty atlas that every later lookup misses on. It is a packing failure: the
    /// font has glyphs, the atlas has no room for them.
    [Fact]
    public void AnAtlasWithNoRoomIsRefused()
    {
        using TrueTypeFontProbe probe = new TrueTypeFontProbe();
        Assert.NotNull(probe.Font);

        FontLoadOptions options = BakeOptions();
        options.AtlasWidth = 8;
        options.AtlasHeight = 8;

        DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
        Result<IFontAtlas, FontLoadResult> baked = baker.Bake(probe.Font, options);
        Assert.True(baked.IsError);
        Assert.Equal(FontLoadResult.AtlasPackingFailed, baked.Error);
    }

    /// The range is in SHAPE units, not pixels. It is the pixel spread divided by the scale that
    /// takes font units to pixels, and getting that wrong leaves the interior correct while
    /// collapsing the soft edge the shader antialiases with, so only the width of the transition
    /// band shows it.
    [Fact]
    public void TheFieldHasASoftEdgeOfAboutTheRequestedRange()
    {
        using Baked baked = Baked.Of(BakeOptions());
        Assert.NotNull(baked.Atlas);

        InkStats ink = InkStats.Analyze(baked.Atlas, 'F');
        int band = InkStats.CountTransitionTexels(baked.Atlas, 'F');
        Assert.True(ink.Total > 0);

        // The band traces the glyph's outline a few texels thick, so it is a substantial share of
        // the ink. A range in the wrong units makes the field step from outside to inside almost
        // at once and the band all but disappears.
        Assert.True(band > (ink.Total / 4),
            $"only {band} transition texels against {ink.Total} inside, so the edge is too hard");

        // And it does not swallow the cell either, which is what too WIDE a range would do.
        Assert.True(band < (ink.CellWidth * ink.CellHeight),
            $"{band} transition texels fills the whole {ink.CellWidth}x{ink.CellHeight} cell");
    }

    /// Every glyph sits CENTRED in its cell, inset by the padding plus the one texel of safety.
    /// The projection is what puts it there, and a projection that is off by even a few texels
    /// leaves the glyph legible but mis-registered against its own region.
    [Fact]
    public void EachGlyphIsRegisteredInsideItsCell()
    {
        FontLoadOptions options = BakeOptions();
        using Baked baked = Baked.Of(options);
        Assert.NotNull(baked.Atlas);

        // The cell is the glyph plus `padding` on each side plus one texel of safety, so the ink
        // starts about that far in and ends about that far from the far edge.
        int margin = options.Padding + 1;

        foreach (int codepoint in (int[])['F', 'o', 'g', 'M', '1'])
        {
            InkStats ink = InkStats.Analyze(baked.Atlas, codepoint);
            Assert.True(ink.Total > 0, $"'{(char)codepoint}' baked nothing");

            // One texel of slack each way: the field's own falloff can light a texel just
            // outside the outline.
            Assert.True(ink.MinRow >= (margin - 1),
                $"'{(char)codepoint}' ink starts at row {ink.MinRow}, expected about {margin}");
            Assert.True(ink.MaxRow <= (ink.CellHeight - margin),
                $"'{(char)codepoint}' ink ends at row {ink.MaxRow} of {ink.CellHeight}");

            // Horizontally too. The two translates are computed separately, so a mistake in one
            // of them is invisible to a check on the other axis alone.
            Assert.True(ink.MinColumn >= (margin - 1),
                $"'{(char)codepoint}' ink starts at column {ink.MinColumn}, expected about {margin}");
            Assert.True(ink.MaxColumn <= (ink.CellWidth - margin),
                $"'{(char)codepoint}' ink ends at column {ink.MaxColumn} of {ink.CellWidth}");
        }
    }

    /// The region's offsets place the cell against the baseline, and they have to account for the
    /// margin the cell added around the glyph. Dropping it draws every glyph a few pixels off,
    /// consistently, which looks like a font that simply sits wrong.
    [Fact]
    public void TheRegionOffsetsAccountForTheCellMargin()
    {
        using TrueTypeFontProbe probe = new TrueTypeFontProbe();
        Assert.NotNull(probe.Font);

        FontLoadOptions options = BakeOptions();
        options.PixelHeight = probe.Font.PixelHeight; // so the font's own metrics compare
        DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
        Result<IFontAtlas, FontLoadResult> result = baker.Bake(probe.Font, options);
        Assert.True(result.IsOk);
        IFontAtlas atlas = result.Value;

        float margin = options.Padding + 1.0f;

        foreach (int codepoint in (int[])['F', 'o', 'g'])
        {
            Assert.True(atlas.TryGetRegion(atlas.GlyphFor(codepoint),
                out AtlasRegion region));
            FontRect bounds = probe.Font.GetGlyphInfo(codepoint).BoundingBox;

            // The cell's top left is the glyph's own bounding box pushed out by the margin.
            Assert.True(System.Math.Abs(region.OffsetX - (bounds.X - margin)) < 1.0f,
                $"'{(char)codepoint}' offsetX {region.OffsetX}, expected about {bounds.X - margin}");
            Assert.True(System.Math.Abs(region.OffsetY - (bounds.Y - margin)) < 1.0f,
                $"'{(char)codepoint}' offsetY {region.OffsetY}, expected about {bounds.Y - margin}");

            // And the cell is the glyph plus a margin on each side.
            Assert.True(System.Math.Abs(region.Width - (bounds.Width + (margin * 2))) < 1.5f);
            Assert.True(System.Math.Abs(region.Height - (bounds.Height + (margin * 2))) < 1.5f);
        }
    }

    /// Cells are packed with a gutter between them. The atlas starts zeroed, which reads as
    /// outside, so the gutter is what stops bilinear sampling at a cell's edge from pulling in
    /// the neighbour and showing as flickering seams under magnification.
    [Fact]
    public void PackedCellsNeverTouch()
    {
        FontLoadOptions options = BakeOptions();
        options.FirstCodepoint = 32;
        options.LastCodepoint = 126;

        using Baked baked = Baked.Of(options);
        Assert.NotNull(baked.Atlas);

        // The separation is stated HERE rather than read from RowPacker.CellGutter: a test that
        // took its expectation from the constant it is checking would follow that constant to
        // zero and still pass.
        const int RequiredGap = 2;

        List<AtlasRegion> regions = [];
        for (int codepoint = options.FirstCodepoint; codepoint <= options.LastCodepoint;
            codepoint++)
        {
            if (baked.Atlas.TryGetRegion(baked.Atlas.GlyphFor(codepoint),
                out AtlasRegion region) && !region.IsEmpty)
            {
                regions.Add(region);
            }
        }

        Assert.True(regions.Count > 50, $"only {regions.Count} cells to compare");

        for (int i = 0; i < regions.Count; i++)
        {
            for (int j = i + 1; j < regions.Count; j++)
            {
                AtlasRegion a = regions[i];
                AtlasRegion b = regions[j];

                // Grown by the gutter, the two must still not overlap. That is the same as
                // saying there is at least a gutter's worth of space between them.
                bool separated =
                    (a.X + a.Width + RequiredGap <= b.X)
                    || (b.X + b.Width + RequiredGap <= a.X)
                    || (a.Y + a.Height + RequiredGap <= b.Y)
                    || (b.Y + b.Height + RequiredGap <= a.Y);

                Assert.True(separated,
                    $"cells ({a.X},{a.Y},{a.Width}x{a.Height}) and ({b.X},{b.Y},{b.Width}x{b.Height}) crowd each other");
            }
        }
    }

    /// The asset's atlas size is a maximum. A Latin set at 48 px fills a fraction of 1024 x 1024,
    /// and every texel of the atlas ships in the cooked font, so the baker crops to what it packs.
    [Fact]
    public void TheAtlasIsSizedToItsGlyphsEveryGlyphInsideItAndNoneOverlapping()
    {
        FontLoadOptions options = BakeOptions();
        options.FirstCodepoint = 32;
        options.LastCodepoint = 255;

        using Baked baked = Baked.Of(options);
        Assert.NotNull(baked.Atlas);

        uint w = baked.Atlas.Width;
        uint h = baked.Atlas.Height;
        Assert.True((w <= options.AtlasWidth) && (h <= options.AtlasHeight));
        Assert.True((ulong)w * h * 2 <= (ulong)options.AtlasWidth * options.AtlasHeight,
            $"{w} x {h}");
        Assert.True((w % 4 == 0) && (h % 4 == 0), "block compressible later");
        Assert.Equal((int)w * (int)h * 4, baked.Atlas.PixelData.Length);

        // Every printable ASCII glyph with an outline is in the atlas (none dropped), and no two
        // glyphs share a texel.
        List<AtlasRegion> drawn = [];
        for (int cp = options.FirstCodepoint; cp <= options.LastCodepoint; cp++)
        {
            bool has = baked.Atlas.TryGetRegion(baked.Atlas.GlyphFor(cp), out AtlasRegion r);
            if ((cp >= 33) && (cp <= 126))
            {
                Assert.True(has, $"codepoint {cp}");
            }

            if (!has || r.IsEmpty)
            {
                continue;
            }

            Assert.True((r.X + r.Width <= w) && (r.Y + r.Height <= h));
            drawn.Add(r);
        }

        Assert.True(drawn.Count > 90);
        int overlaps = 0;
        for (int i = 0; i < drawn.Count; i++)
        {
            for (int j = i + 1; j < drawn.Count; j++)
            {
                AtlasRegion a = drawn[i];
                AtlasRegion b = drawn[j];
                if ((a.X < b.X + b.Width) && (b.X < a.X + a.Width) && (a.Y < b.Y + b.Height)
                    && (b.Y < a.Y + a.Height))
                {
                    overlaps++;
                }
            }
        }

        Assert.Equal(0, overlaps);

        // The white texel solid colour draws sample is white, in its own cell clear of every
        // glyph.
        Float2 uv = baked.Atlas.WhitePixelUV;
        uint wx = (uint)(uv.X * w);
        uint wy = (uint)(uv.Y * h);
        Assert.True((wx < w) && (wy < h));
        int at = (((int)wy * (int)w) + (int)wx) * 4;
        Span<byte> pixels = baked.Atlas.PixelData;
        Assert.Equal(255, pixels[at]);
        Assert.Equal(255, pixels[at + 1]);
        Assert.Equal(255, pixels[at + 2]);
        Assert.Equal(255, pixels[at + 3]);
        foreach (AtlasRegion r in drawn)
        {
            Assert.False((wx >= r.X) && (wx < (uint)(r.X + r.Width)) && (wy >= r.Y)
                && (wy < (uint)(r.Y + r.Height)));
        }
    }

    /// Dropping a glyph draws that character as nothing, with no word why; the cook must say so.
    [Fact]
    public void GlyphsThatCannotFitTheMaximumFailTheBakeInsteadOfVanishing()
    {
        using TrueTypeFontProbe probe = new TrueTypeFontProbe();
        Assert.NotNull(probe.Font);
        DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();

        FontLoadOptions tooSmall = BakeOptions();
        tooSmall.FirstCodepoint = 32;
        tooSmall.LastCodepoint = 126;
        tooSmall.AtlasWidth = 128; // room for a handful of 48 px cells
        tooSmall.AtlasHeight = 128;
        Result<IFontAtlas, FontLoadResult> small = baker.Bake(probe.Font, tooSmall);
        Assert.True(small.IsError);
        Assert.Equal(FontLoadResult.AtlasPackingFailed, small.Error);

        FontLoadOptions tooNarrow = tooSmall;
        tooNarrow.AtlasWidth = 16; // narrower than one cell
        tooNarrow.AtlasHeight = 4096;
        Result<IFontAtlas, FontLoadResult> narrow = baker.Bake(probe.Font, tooNarrow);
        Assert.True(narrow.IsError);
        Assert.Equal(FontLoadResult.AtlasPackingFailed, narrow.Error);
    }

    /// A stem and an arch drawn as one contour that doubles back on itself where they meet, as a
    /// font's r or n can be. Its little loop is filled by the nonzero rule, as the coverage bake
    /// fills it, but msdfgen's own overlap support covers separate contours only: without the
    /// scanline sign pass the field decodes specks of outside inside the glyph.
    [Fact]
    public void AContourThatCrossesItselfDecodesInsideWhereItsOutlineFills()
    {
        double[][] points =
        [
            [0, 0], [0, 500], [200, 500], [200, 440], [180, 446], [190, 455], [250, 500],
            [420, 500], [420, 320], [220, 320], [220, 0],
        ];

        // 52 pixels to a 1000 unit em, a 4 pixel range, and the range's margin round the outline.
        const double scale = 52.0 / 1000.0;
        const double range = 4.0;
        const double margin = (range + 1.0) / scale;
        int width = (int)((420.0 * scale) + (2.0 * (range + 1.0))) + 1;
        int height = (int)((500.0 * scale) + (2.0 * (range + 1.0))) + 1;
        byte[] rgba = new byte[width * height * 4];
        msdf_Shape shape = msdf_shape_create();
        try
        {
            msdf_Contour contour = msdf_shape_add_contour(shape);
            for (int i = 0; i < points.Length; i++)
            {
                double[] a = points[i];
                double[] b = points[(i + 1) % points.Length];
                msdf_contour_add_linear_edge(contour, a[0], a[1], b[0], b[1],
                    msdf_EdgeColor.White);
            }

            Assert.True(DistanceFieldFontAtlasBaker.GenerateShape(shape, width, height, scale,
                range, margin, margin, rgba));
        }
        finally
        {
            msdf_shape_destroy(shape);
        }

        // The outline's own nonzero fill at a pixel's centre: its winding number, from the edges
        // a ray to the right crosses. Rows are top-down, the outline Y up.
        bool Filled(int x, int row)
        {
            double px = ((x + 0.5) / scale) - margin;
            double py = ((height - 1 - row + 0.5) / scale) - margin;
            int winding = 0;
            for (int i = 0; i < points.Length; i++)
            {
                double[] a = points[i];
                double[] b = points[(i + 1) % points.Length];
                if ((a[1] <= py) != (b[1] <= py))
                {
                    double crossX = a[0] + ((py - a[1]) * (b[0] - a[0]) / (b[1] - a[1]));
                    if (crossX > px)
                    {
                        winding += (b[1] > a[1]) ? 1 : -1;
                    }
                }
            }

            return winding != 0;
        }

        // Every pixel whose neighbours all agree with it (so not on an edge, where the field and
        // the fill may round either way) decodes as the outline fills it.
        int specks = 0;
        int insidePixels = 0;
        for (int row = 1; row < height - 1; row++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                bool inside = Filled(x, row);
                bool edge = false;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        edge |= Filled(x + dx, row + dy) != inside;
                    }
                }

                if (edge)
                {
                    continue;
                }

                int index = ((row * width) + x) * 4;
                byte r = rgba[index];
                byte g = rgba[index + 1];
                byte b = rgba[index + 2];
                byte median = System.Math.Max(System.Math.Min(r, g),
                    System.Math.Min(System.Math.Max(r, g), b));
                insidePixels += inside ? 1 : 0;
                specks += ((median > 127) != inside) ? 1 : 0;
            }
        }

        Assert.True(insidePixels > 100);
        Assert.Equal(0, specks);
    }

    private static FontLoadOptions BakeOptions()
    {
        FontLoadOptions options = FontLoadOptions.DistanceField();
        options.PixelHeight = 48.0f;
        options.AtlasWidth = 1024;
        options.AtlasHeight = 1024;
        return options;
    }

    /// The fixture font, held so a case can read its metrics beside the bake.
    private sealed class TrueTypeFontProbe : IDisposable
    {
        public TrueTypeFontProbe() => Font = TestFont.Load();

        public TrueType.TrueTypeFont? Font { get; }

        public void Dispose() => Font?.Dispose();
    }

    /// A bake and the font it came from, disposed together.
    private sealed class Baked : IDisposable
    {
        private Baked(TrueType.TrueTypeFont? font, IFontAtlas? atlas)
        {
            Font = font;
            Atlas = atlas;
        }

        public TrueType.TrueTypeFont? Font { get; }

        public IFontAtlas? Atlas { get; }

        public static Baked Of(FontLoadOptions options)
        {
            TrueType.TrueTypeFont? font = TestFont.Load();
            if (font is null)
            {
                return new Baked(null, null);
            }

            DistanceFieldFontAtlasBaker baker = new DistanceFieldFontAtlasBaker();
            Result<IFontAtlas, FontLoadResult> result = baker.Bake(font, options);
            return new Baked(font, result.IsOk ? result.Value : null);
        }

        public void Dispose()
        {
            (Atlas as IDisposable)?.Dispose();
            Font?.Dispose();
        }
    }
}
