using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.Resource;
using Xunit;

namespace Diligent.Fonts.Resource.Tests;

/// Cooking a font record into a content database and loading it back as the runtime product, with
/// no rasterizer anywhere in the path.
public sealed class FontFactoryTests
{
    [Fact]
    public void ACoverageRecordLoadsAsARasterizerFreeProduct()
    {
        using FontFixture fixture = new FontFixture("scratch_font_coverage");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        Font? font = proxy.Get;
        Assert.NotNull(font);
        Assert.Equal("TestFamily", font.Family);
        Assert.Equal(2, font.EntryCount);

        // Closest, not exact: 13 is nearer the 12 bake, and 100 is nearer the 24.
        FontEntry? closest = font.ClosestEntry(13.0f);
        Assert.NotNull(closest);
        Assert.Equal(12.0f, closest.PixelHeight);
        Assert.Equal(24.0f, font.ClosestEntry(100.0f)!.PixelHeight);

        // The tables round tripped.
        Assert.NotNull(closest.Font);
        Assert.True(closest.Font.HasGlyph('A'));
        Assert.Equal(6.0f, closest.Font.GetGlyphInfo('A').AdvanceWidth);
        Assert.Equal(-1.5f, closest.Font.GetKerning('A', 'V'));
        Assert.Equal(12.0f * 0.8f, closest.Font.Metrics.Ascent);
        Assert.Equal(-12.0f * 0.2f, closest.Font.Metrics.Descent);

        Assert.NotNull(closest.Atlas);
        Assert.Equal(AtlasMode.Coverage, closest.Atlas.Mode);
        Assert.Equal(1, closest.Atlas.GlyphFor('A'));
        Assert.Equal(-1, closest.Atlas.GlyphFor('B'));
        Assert.True(closest.Atlas.TryGetRegion(closest.Atlas.GlyphFor('A'),
            out AtlasRegion region));
        Assert.Equal(2, region.Width);
        Assert.Equal(6.0f, region.AdvanceX);

        // Coverage expands to RGBA8, so a renderer sees one format whichever mode it was baked
        // in, and the coverage byte lands in ALPHA.
        Assert.NotNull(closest.AtlasImage);
        Assert.Equal(PixelFormat.RGBA8, closest.AtlasImage.Format);
        Assert.Equal(2 * 2 * 4, closest.AtlasImage.PixelData.Length);
        Assert.Equal(0x10, closest.AtlasImage.PixelData[3]);
    }

    /// Each entry reads ITS OWN slice of the shared pixel stream. Entry one starts where entry
    /// zero ended, and a factory that ignored the offset would give both the same atlas.
    [Fact]
    public void EachEntryReadsItsOwnSliceOfTheStream()
    {
        using FontFixture fixture = new FontFixture("scratch_font_slices");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Font? font = fixture.Manager.Bind<Font>(id).Get;
        Assert.NotNull(font);

        FontEntry first = font.EntryAt(0);
        FontEntry second = font.EntryAt(1);

        // Four alpha texels each, expanded to RGBA: the alpha of texel zero is the first byte of
        // that entry's slice.
        Assert.Equal(0x10, first.AtlasImage!.PixelData[3]);
        Assert.Equal(0x50, second.AtlasImage!.PixelData[3]);
    }

    [Fact]
    public void ADistanceFieldRecordKeepsItsRangeAndStaysLinear()
    {
        using FontFixture fixture = new FontFixture("scratch_font_df");

        Guid id = fixture.Cook("font", FontResourcePixels.DistanceField,
            FontFixture.DistanceFieldPixels());

        Font? font = fixture.Manager.Bind<Font>(id).Get;
        Assert.NotNull(font);
        Assert.Equal(2, font.EntryCount);

        FontEntry entry = font.EntryAt(1);
        Assert.NotNull(entry.Atlas);
        Assert.Equal(AtlasMode.DistanceField, entry.Atlas.Mode);
        Assert.Equal(3.0f, entry.Atlas.DistanceFieldRange);
        Assert.Equal(1, entry.Atlas.GlyphFor('A'));
        Assert.True(entry.Atlas.Contains(1));

        // LINEAR: these are distances, and gamma decoding them would bend the field.
        Assert.NotNull(entry.AtlasImage);
        Assert.Equal(ImageColorSpace.Linear, entry.AtlasImage.ColorSpace);
        Assert.Equal(PixelFormat.RGBA8, entry.AtlasImage.Format);
        Assert.Equal(16, entry.AtlasImage.PixelData[0]);

        // And no expansion happened: the payload was already four bytes per texel.
        Assert.Equal(2 * 2 * 4, entry.AtlasImage.PixelData.Length);
    }

    /// The async path builds the SAME product as the synchronous one. The whole build is a pure
    /// function of the stored bytes, which is the reason it is allowed on a worker at all, so the
    /// two must not be able to disagree.
    [Fact]
    public void AnAsyncLoadMatchesTheSyncProduct()
    {
        using TaskPool tasks = new TaskPool(2);
        using FontFixture fixture = new FontFixture("scratch_font_async", tasks);

        byte[] pixels = FontFixture.CoveragePixels();
        Guid id = fixture.Cook("font", FontResourcePixels.Coverage, pixels);

        Font? expected = fixture.Manager.Bind<Font>(id).Get;
        Assert.NotNull(expected);

        using FontFixture asyncFixture = new FontFixture("scratch_font_async2", tasks);
        Guid asyncId = asyncFixture.Cook("font", FontResourcePixels.Coverage, pixels);

        Proxy<Font> asyncProxy = asyncFixture.Manager.BindAsync<Font>(asyncId);

        // It really went ASYNC rather than falling back to a synchronous build: the load is
        // pending until something pumps it. Without this the test would still pass if the factory
        // quietly stopped supporting the two stage path.
        Assert.Equal(1, asyncFixture.Manager.PendingCount);
        Assert.Null(asyncProxy.Get);

        asyncFixture.Manager.WaitAll();
        Assert.Equal(0, asyncFixture.Manager.PendingCount);

        Font? actual = asyncProxy.Get;
        Assert.NotNull(actual);
        Assert.Equal(expected.EntryCount, actual.EntryCount);
        Assert.Equal(expected.Family, actual.Family);

        for (int i = 0; i < actual.EntryCount; i++)
        {
            FontEntry a = actual.EntryAt(i);
            FontEntry b = expected.EntryAt(i);
            Assert.Equal(b.PixelHeight, a.PixelHeight);
            Assert.Equal(b.Font!.GetGlyphInfo('A').AdvanceWidth,
                a.Font!.GetGlyphInfo('A').AdvanceWidth);
            Assert.Equal(b.Font.GetKerning('A', 'V'), a.Font.GetKerning('A', 'V'));
            Assert.True(a.AtlasImage!.PixelData.SequenceEqual(b.AtlasImage!.PixelData),
                $"entry {i} decoded differently");
        }
    }

    /// A record whose tables are shorter than the counts its entries claim is REFUSED. It is data
    /// from disk, so a truncated or hand edited one must not be read past the end of its own
    /// lists.
    [Fact]
    public void ATruncatedRecordIsRefused()
    {
        FontResource record = new FontResource();
        FontFixture.Author(record, FontResourcePixels.Coverage);
        Assert.True(record.IsWellFormed());

        // One glyph row short of what the entries claim.
        record.GlyphCodepoint.RemoveAt(record.GlyphCodepoint.Count - 1);
        Assert.False(record.IsWellFormed());

        // And an entry row short of the entry count.
        FontResource intact = new FontResource();
        FontFixture.Author(intact, FontResourcePixels.Coverage);
        intact.EntryAscent.RemoveAt(intact.EntryAscent.Count - 1);
        Assert.False(intact.IsWellFormed());
    }

    /// Every entry reads its OWN row of the flattened tables, not entry zero's. The rows sit in
    /// entry order and each entry names how many are its, so a factory that lost the running
    /// start would give every size the first size's glyphs.
    [Fact]
    public void EachEntryReadsItsOwnRowsOfTheTables()
    {
        using FontFixture fixture = new FontFixture("scratch_font_rows");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Font? font = fixture.Manager.Bind<Font>(id).Get;
        Assert.NotNull(font);

        // The two entries carry DIFFERENT advances, being half of 12 and half of 24, so reading
        // the wrong row is visible.
        Assert.Equal(6.0f, font.EntryAt(0).Font!.GetGlyphInfo('A').AdvanceWidth);
        Assert.Equal(12.0f, font.EntryAt(1).Font!.GetGlyphInfo('A').AdvanceWidth);

        // And so do the regions, through the advance the cursor steps by.
        Assert.True(font.EntryAt(0).Atlas!.TryGetRegion(font.EntryAt(0).Atlas!.GlyphFor('A'),
            out AtlasRegion first));
        Assert.True(font.EntryAt(1).Atlas!.TryGetRegion(font.EntryAt(1).Atlas!.GlyphFor('A'),
            out AtlasRegion second));
        Assert.Equal(6.0f, first.AdvanceX);
        Assert.Equal(12.0f, second.AdvanceX);
        Assert.NotEqual(second.OffsetY, first.OffsetY);
    }

    /// The oversampling travels with the record and reaches the atlas. Region spans are raw
    /// texels at that multiple of the logical glyph size, so a record that lost it draws every
    /// glyph oversized.
    [Fact]
    public void TheOversamplingReachesTheAtlas()
    {
        using FontFixture fixture = new FontFixture("scratch_font_oversample");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels(), 2.0f);

        Font? font = fixture.Manager.Bind<Font>(id).Get;
        Assert.NotNull(font);

        FontEntry entry = font.EntryAt(0);
        float cursorX = 0;
        Assert.True(entry.Atlas!.GetGlyphQuad(entry.Atlas.GlyphFor('A'), ref cursorX, 0,
            out GlyphQuad quad));

        // The region is two texels wide, packed at twice the logical size, so it draws one pixel
        // wide. Dropping the oversampling would draw it two.
        Assert.Equal(1.0f, quad.X1 - quad.X0);

        // The advance is NOT divided: it is a layout metric, not an atlas span.
        Assert.Equal(6.0f, cursorX);
    }

    /// The factory REFUSES a malformed record end to end, not merely somewhere it could have
    /// checked. This is data off disk, and reading past the end of a list is the failure mode the
    /// check exists to prevent.
    [Fact]
    public void AMalformedRecordIsRefusedByTheFactory()
    {
        using FontFixture fixture = new FontFixture("scratch_font_malformed");

        Instance instance = fixture.Database.RootGroup.CreateInstance("font",
            FontFixture.RecordTypeName)!;

        FontResource record = new FontResource();
        FontFixture.Author(record, FontResourcePixels.Coverage);

        // One glyph row short of what the two entries between them claim.
        record.GlyphCodepoint.RemoveAt(record.GlyphCodepoint.Count - 1);
        record.GlyphAdvanceWidth.RemoveAt(record.GlyphAdvanceWidth.Count - 1);
        _ = instance.WriteObject(record);
        _ = instance.WriteData("data", FontFixture.CoveragePixels());

        Assert.Null(fixture.Manager.Bind<Font>(instance.Id).Get);
    }

    /// An empty record produces NO product rather than an empty one: a font that exists but has
    /// no sizes would resolve to nothing at every request and look like a missing glyph.
    [Fact]
    public void ARecordWithNoEntriesProducesNoProduct()
    {
        using FontFixture fixture = new FontFixture("scratch_font_empty");

        Instance instance = fixture.Database.RootGroup.CreateInstance("font",
            FontFixture.RecordTypeName)!;
        FontResource record = new FontResource
        {
            Family = "Empty",
        };
        _ = instance.WriteObject(record);

        Assert.Null(fixture.Manager.Bind<Font>(instance.Id).Get);
    }

    /// Many decodes in flight at once, which is the case a single async load cannot reach.
    ///
    /// A factory that keeps any state between the decode and the finalize stage passes the
    /// one-at-a-time test and corrupts under load, because the second decode overwrites what the
    /// first had not yet finalised. Twelve fonts over four workers is enough contention for that
    /// to show, and each product is checked individually rather than by count.
    [Fact]
    public void ManyConcurrentDecodesEachProduceTheirOwnFont()
    {
        using TaskPool tasks = new TaskPool(4);
        using FontFixture fixture = new FontFixture("scratch_font_concurrent", tasks);

        byte[] pixels = FontFixture.CoveragePixels();

        List<Guid> ids = [];
        for (int i = 0; i < 12; i++)
        {
            ids.Add(fixture.Cook($"font{i:00}", FontResourcePixels.Coverage, pixels));
        }

        List<Proxy<Font>> fonts = [];
        foreach (Guid id in ids)
        {
            fonts.Add(fixture.Manager.BindAsync<Font>(id));
        }

        fixture.Manager.WaitAll();

        foreach (Proxy<Font> font in fonts)
        {
            Assert.NotNull(font.Get);
            Assert.Equal(ResourceState.Ready, font.State);

            // Its OWN tables, not a half finalised neighbour's: a factory holding state between
            // the decode and the finalize stage hands back the wrong entry here.
            Assert.Equal("TestFamily", font.Get.Family);
            Assert.Equal(2, font.Get.EntryCount);
            FontEntry? closest = font.Get.ClosestEntry(13.0f);
            Assert.NotNull(closest);
            Assert.Equal(12.0f, closest.PixelHeight);
            Assert.NotNull(closest.Font);
            Assert.True(closest.Font.HasGlyph('A'));
        }
    }
}
