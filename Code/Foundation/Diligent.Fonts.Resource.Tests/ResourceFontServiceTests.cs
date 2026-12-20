using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts.Coverage;
using Diligent.Resource;
using Xunit;

namespace Diligent.Fonts.Resource.Tests;

/// Resolving (family, size) over bound products, which is what the UI actually asks of a font: a
/// name and a size, never a file.
public sealed class ResourceFontServiceTests
{
    [Fact]
    public void TheServiceResolvesAFamilyAndASize()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        Assert.NotNull(proxy.Get);

        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        Assert.Equal("TestFamily", service.DefaultFontFamily);

        // Exact.
        CachedFont? at12 = service.GetFont("TestFamily", 12.0f);
        Assert.NotNull(at12);
        Assert.Equal(12.0f, at12.Font.PixelHeight);
        Assert.NotNull(at12.Shaper);

        // Closest, through the default family, for a size within the ramp nothing was baked at.
        CachedFont? at20 = service.GetFont(20.0f);
        Assert.NotNull(at20);
        Assert.Equal(24.0f, at20.Font.PixelHeight);

        // A family nobody registered falls back to the default rather than returning null, so a
        // missing font renders in something rather than not at all.
        Assert.Same(at12, service.GetFont("NoSuchFamily", 12.0f));

        // So HasFamily is what tells them apart.
        Assert.True(service.HasFamily("TestFamily"));
        Assert.False(service.HasFamily("NoSuchFamily"));
    }

    [Fact]
    public void TheAtlasTextureResolvesBothWays()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_tex");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        CachedFont? at12 = service.GetFont("TestFamily", 12.0f);
        Assert.NotNull(service.GetAtlasTexture(at12));
        Assert.NotNull(service.GetAtlasTexture("TestFamily", 24.0f));

        // The two sizes are separate bakes, so separate textures.
        Assert.NotSame(service.GetAtlasTexture("TestFamily", 24.0f),
            service.GetAtlasTexture(at12));

        // An unregistered CachedFont has no texture rather than the first one that fits.
        //
        // The Beef passed three nulls; C#'s CachedFont takes a font and an atlas that are not
        // nullable, so this is an empty baked pair, which is the same thing for the lookup: a
        // CachedFont the service never handed out.
        using CachedFont stranger = new CachedFont(new BakedFont(), new BakedFontAtlas());
        Assert.Null(service.GetAtlasTexture(stranger));
    }

    /// End to end over the baked tables: the shaper reads only metrics and glyph info, so it
    /// works on a font that came off disk exactly as it does on a parsed one.
    [Fact]
    public void ShapingRunsOverTheBakedTables()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_shape");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        CachedFont? at12 = service.GetFont("TestFamily", 12.0f);
        Assert.NotNull(at12);

        List<GlyphPosition> positions = [];
        Result<float, FontLoadResult> shaped =
            at12.Shaper!.ShapeText(at12.Font, "A", positions);
        Assert.True(shaped.IsOk);
        Assert.Equal(6.0f, shaped.Value);
        Assert.Single(positions);
    }

    /// A distance field serves every size from ONE bake, so a size nothing was baked at gets a
    /// scaled view rather than the bake-size tables.
    [Fact]
    public void DistanceFieldFamiliesSynthesizeScaledViews()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_df");

        Guid id = fixture.Cook("font", FontResourcePixels.DistanceField,
            FontFixture.DistanceFieldPixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        // A baked size resolves to the product itself, with nothing wrapped.
        CachedFont? at12 = service.GetFont("TestFamily", 12.0f);
        Assert.NotNull(at12);
        Assert.Equal(12.0f, at12.Font.PixelHeight);

        // A size nothing was baked at gets a view over the nearest bake.
        CachedFont? at16 = service.GetFont("TestFamily", 16.0f);
        Assert.NotNull(at16);
        Assert.NotSame(at12, at16);
        Assert.Equal(16.0f, at16.Font.PixelHeight);
        Assert.Equal(AtlasMode.DistanceField, at16.Atlas.Mode);
        Assert.Equal(3.0f, at16.Atlas.DistanceFieldRange);

        // The metrics scale with it: a 6 unit advance at the 12 pixel bake is 8 at 16.
        Assert.Equal(8.0f, at16.Font.GetGlyphInfo('A').AdvanceWidth);

        // CACHED, so asking again returns the same one rather than building another.
        Assert.Same(at16, service.GetFont("TestFamily", 16.0f));

        // And it shares the base bake's texture, because it is the same atlas read at a
        // different scale.
        Assert.NotNull(service.GetAtlasTexture(at16));
        Assert.Same(service.GetAtlasTexture(at12), service.GetAtlasTexture(at16));

        // Shaping runs over the view too.
        List<GlyphPosition> positions = [];
        Result<float, FontLoadResult> shaped =
            at16.Shaper!.ShapeText(at16.Font, "A", positions);
        Assert.True(shaped.IsOk);
        Assert.Equal(8.0f, shaped.Value);
    }

    /// A coverage family gets no scaled view within its ramp: a coverage atlas is sharp only near
    /// the sizes it was baked at, so an unbaked size there resolves to the nearest bake as it is.
    [Fact]
    public void CoverageFamiliesDoNotSynthesizeWithinTheirRamp()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_nosynth");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        int before = service.EntryCount;
        CachedFont? at16 = service.GetFont("TestFamily", 16.0f);
        Assert.NotNull(at16);
        Assert.Equal(12.0f, at16.Font.PixelHeight);
        Assert.Equal(before, service.EntryCount);
    }

    /// Past a coverage family's largest bake, the size asked for is drawn scaled up from that bake
    /// (softer, but the size asked for), once per size: a title drew at the largest bake, far too
    /// small.
    [Fact]
    public void ACoverageSizePastTheLargestBakeIsScaledUpFromIt()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_coverage_up");

        Guid id = fixture.Cook("font", FontResourcePixels.Coverage,
            FontFixture.CoveragePixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        int before = service.EntryCount;
        CachedFont? at48 = service.GetFont("TestFamily", 48.0f);
        Assert.NotNull(at48);
        Assert.Equal(48.0f, at48.Font.PixelHeight);
        Assert.Equal(before + 1, service.EntryCount);

        // Its glyphs come from the largest bake's atlas texture, at twice its size.
        Assert.Same(service.GetAtlasTexture("TestFamily", 24.0f), service.GetAtlasTexture(at48));

        // Asked again: the same view, no new one.
        Assert.Same(at48, service.GetFont("TestFamily", 48.0f));
        Assert.Equal(before + 1, service.EntryCount);
    }

    /// A product registered under a name of the caller's (a sheet's face) answers to that name,
    /// and its own family stays the default's.
    [Fact]
    public void AFontRegisteredUnderANameAnswersToIt()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_named");

        Guid body = fixture.Cook("body", FontResourcePixels.Coverage, FontFixture.CoveragePixels());
        Guid face = fixture.Cook("face", FontResourcePixels.Coverage, FontFixture.CoveragePixels());

        using ResourceFontService service = new ResourceFontService();
        service.AddFont(fixture.Manager.Bind<Font>(body).Get);
        Font? named = fixture.Manager.Bind<Font>(face).Get;
        Assert.NotNull(named);
        service.AddFont(named, "Brand SemiBold");

        Assert.Equal("TestFamily", service.DefaultFontFamily);
        Assert.True(service.HasFamily("Brand SemiBold"));
        CachedFont? brand = service.GetFont("Brand SemiBold", 12.0f);
        Assert.NotNull(brand);
        Assert.NotSame(service.GetFont("TestFamily", 12.0f), brand);
    }

    /// A family with no bake is drawn in the default, and a size the default has no bake at is
    /// made once: asked again, under either name, the same view comes back. Each ask made another,
    /// a shaper with each, so a page naming such a family grew without end.
    [Fact]
    public void AFamilyWithNoBakeReusesTheDefaultsView()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_fallback");

        Guid id = fixture.Cook("font", FontResourcePixels.DistanceField,
            FontFixture.DistanceFieldPixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        using ResourceFontService service = new ResourceFontService();
        service.AddFont(proxy.Get);

        int before = service.EntryCount;
        CachedFont? at16 = service.GetFont("NoSuchFamily", 16.0f);
        Assert.NotNull(at16);
        Assert.Equal(16.0f, at16.Font.PixelHeight);
        Assert.Equal(before + 1, service.EntryCount);

        for (int i = 0; i < 3; i++)
        {
            Assert.Same(at16, service.GetFont("NoSuchFamily", 16.0f));
        }

        Assert.Same(at16, service.GetFont("TestFamily", 16.0f));
        Assert.Same(at16, service.GetFont("OtherMissing", 16.0f));
        Assert.Equal(before + 1, service.EntryCount);
    }

    /// Nothing registered resolves to nothing, rather than crashing on an empty table.
    [Fact]
    public void AnEmptyServiceResolvesToNothing()
    {
        using ResourceFontService service = new ResourceFontService();

        Assert.Null(service.GetFont(12.0f));
        Assert.Null(service.GetFont("Anything", 12.0f));
        Assert.Null(service.GetAtlasTexture("Anything", 12.0f));
        Assert.Empty(service.DefaultFontFamily);

        service.AddFont(null); // and a null registration is ignored
        Assert.Equal(0, service.EntryCount);
    }

    /// Clear releases the service's own wrappers and leaves the PRODUCT intact, which is what
    /// makes rebinding a font mid-session safe.
    [Fact]
    public void ClearReleasesTheWrappersAndNotTheProduct()
    {
        using FontFixture fixture = new FontFixture("scratch_fontsvc_clear");

        Guid id = fixture.Cook("font", FontResourcePixels.DistanceField,
            FontFixture.DistanceFieldPixels());

        Proxy<Font> proxy = fixture.Manager.Bind<Font>(id);
        Font? product = proxy.Get;
        Assert.NotNull(product);

        using ResourceFontService service = new ResourceFontService();
        service.AddFont(product);
        _ = service.GetFont("TestFamily", 16.0f); // a synthesized entry as well as the bases
        Assert.Equal(3, service.EntryCount);

        service.Clear();
        Assert.Equal(0, service.EntryCount);

        // The product still holds its own tables: the service owned only the wrappers.
        Assert.Equal(2, product.EntryCount);
        Assert.True(product.EntryAt(0).Font!.HasGlyph('A'));
        Assert.True(product.EntryAt(0).Atlas!
            .Contains(product.EntryAt(0).Atlas!.GlyphFor('A')));

        // And it can be registered again afterwards.
        service.AddFont(product);
        Assert.NotNull(service.GetFont("TestFamily", 12.0f));
    }
}
