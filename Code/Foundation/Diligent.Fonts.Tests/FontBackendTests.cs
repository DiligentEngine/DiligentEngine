using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Fonts.Tests;

/// The backend seam: the registries that route a load to a format's parser and baker, and the
/// manager that caches the result.
///
/// The registries are process global, so these cases run one at a time: xunit serialises the
/// methods of one class, and this is the only class that touches them.
public class FontBackendTests
{
    [Fact]
    public void ParsersRegisterOnceAndRouteByExtension()
    {
        FontParserFactory.Shutdown();
        Assert.False(FontParserFactory.HasParsers);

        FakeParser parser = new FakeParser();
        FontParserFactory.RegisterParser(parser);
        FontParserFactory.RegisterParser(parser); // The same one again is ignored.
        FontParserFactory.RegisterParser(null);
        Assert.Equal(1, FontParserFactory.ParserCount); // registering twice would dispose twice

        Assert.Same(parser, FontParserFactory.GetParserForExtension(".fake"));
        Assert.Null(FontParserFactory.GetParserForExtension(".nope"));

        FontParserFactory.Shutdown();
        Assert.Equal(0, FontParserFactory.ParserCount);
        Assert.Equal(1, parser.Disposals); // once, which is what registering twice would break
    }

    [Fact]
    public void AnUnclaimedExtensionIsRefusedRatherThanGuessed()
    {
        FontParserFactory.Shutdown();
        FontParserFactory.RegisterParser(new FakeParser());

        Result<IFont, FontLoadResult> miss =
            FontParserFactory.ParseFromMemory(default, ".nope", FontLoadOptions.Default());
        Assert.True(miss.IsError);
        Assert.Equal(FontLoadResult.UnsupportedFormat, miss.Error);

        Result<IFont, FontLoadResult> hit =
            FontParserFactory.ParseFromMemory(default, ".fake", FontLoadOptions.Default());
        Assert.True(hit.IsOk);
        Assert.True(hit.Value.HasGlyph('A'));

        FontParserFactory.Shutdown();
    }

    /// The routing is by extension, and the path is what the extension comes from.
    [Fact]
    public void LoadingFromAPathTakesTheExtensionFromIt()
    {
        FontParserFactory.Shutdown();
        FontParserFactory.RegisterParser(new FakeParser());

        Assert.True(FontParserFactory
            .ParseFromFile("fonts/Something.fake", FontLoadOptions.Default()).IsOk);

        Assert.Equal(FontLoadResult.UnsupportedFormat, FontParserFactory
            .ParseFromFile("fonts/Something.ttf", FontLoadOptions.Default()).Error);

        // No extension at all is not the same as an unknown one, but it routes the same way.
        Assert.Equal(FontLoadResult.UnsupportedFormat, FontParserFactory
            .ParseFromFile("fonts/Something", FontLoadOptions.Default()).Error);

        FontParserFactory.Shutdown();
    }

    [Fact]
    public void BakersDispatchByFontAndByExtension()
    {
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.SetAtlasCache(null);
        FakeBaker baker = new FakeBaker();
        FontAtlasBakerFactory.RegisterBaker(baker);
        FontAtlasBakerFactory.RegisterBaker(baker);
        Assert.Equal(1, FontAtlasBakerFactory.BakerCount);

        StubFont font = new StubFont();
        Assert.Same(baker, FontAtlasBakerFactory.GetBakerForFont(font));

        Assert.True(FontAtlasBakerFactory.Bake(font, FontLoadOptions.Default()).IsOk);
        Assert.True(FontAtlasBakerFactory
            .BakeFromExtension(".fake", font, FontLoadOptions.Default()).IsOk);

        Assert.Equal(FontLoadResult.UnsupportedFormat, FontAtlasBakerFactory
            .BakeFromExtension(".nope", font, FontLoadOptions.Default()).Error);

        FontAtlasBakerFactory.Shutdown();
    }

    /// A hit skips the bake entirely; a miss bakes and offers the result back.
    [Fact]
    public void TheAtlasCacheIsConsultedAndFed()
    {
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.RegisterBaker(new FakeBaker());

        CountingAtlasCache cache = new CountingAtlasCache();
        FontAtlasBakerFactory.SetAtlasCache(cache);
        try
        {
            StubFont font = new StubFont();

            // A miss: the bake runs and the fresh atlas is offered for storage.
            Assert.True(FontAtlasBakerFactory.Bake(font, FontLoadOptions.Default()).IsOk);
            Assert.Equal(1, cache.LoadAttempts);
            Assert.Equal(1, cache.Stores);

            // A hit: the cached atlas comes straight back and nothing is stored.
            StubAtlas preloaded = new StubAtlas();
            cache.Preloaded = preloaded;
            Result<IFontAtlas, FontLoadResult> fromCache =
                FontAtlasBakerFactory.Bake(font, FontLoadOptions.Default());
            Assert.True(fromCache.IsOk);
            Assert.Same(preloaded, fromCache.Value);
            Assert.Equal(1, cache.Stores); // a hit stores nothing
        }
        finally
        {
            FontAtlasBakerFactory.SetAtlasCache(null);
            FontAtlasBakerFactory.Shutdown();
        }
    }

    /// A font nothing can bake is refused BEFORE the cache is asked, so a stale entry cannot
    /// answer for a format the process can no longer render.
    [Fact]
    public void AnUnbakeableFontIsRefusedWithoutAskingTheCache()
    {
        FontAtlasBakerFactory.Shutdown();

        CountingAtlasCache cache = new CountingAtlasCache();
        FontAtlasBakerFactory.SetAtlasCache(cache);
        try
        {
            StubFont font = new StubFont();
            Result<IFontAtlas, FontLoadResult> refused =
                FontAtlasBakerFactory.Bake(font, FontLoadOptions.Default());
            Assert.True(refused.IsError);
            Assert.Equal(FontLoadResult.UnsupportedFormat, refused.Error);
            Assert.Equal(0, cache.LoadAttempts);
        }
        finally
        {
            FontAtlasBakerFactory.SetAtlasCache(null);
        }
    }

    /// Unregistering hands ownership back, so Shutdown must not dispose what was taken out. The
    /// Beef said the same thing about a double free.
    [Fact]
    public void UnregisteringTakesOwnershipBack()
    {
        FontParserFactory.Shutdown();
        FakeParser parser = new FakeParser();
        FontParserFactory.RegisterParser(parser);
        Assert.True(FontParserFactory.UnregisterParser(parser));
        Assert.Equal(0, FontParserFactory.ParserCount);

        // Already out, so the registry says it had nothing to give back.
        Assert.False(FontParserFactory.UnregisterParser(parser));

        FontParserFactory.Shutdown();
        Assert.Equal(0, parser.Disposals); // ours again, and untouched

        FakeBaker baker = new FakeBaker();
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.RegisterBaker(baker);
        Assert.True(FontAtlasBakerFactory.UnregisterBaker(baker));
        Assert.False(FontAtlasBakerFactory.UnregisterBaker(baker));
        FontAtlasBakerFactory.Shutdown();
        Assert.Equal(0, baker.Disposals);
    }

    [Fact]
    public void TheManagerCachesByPathAndSize()
    {
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.SetAtlasCache(null);
        FontParserFactory.RegisterParser(new FakeParser());
        FontAtlasBakerFactory.RegisterBaker(new FakeBaker());

        try
        {
            using FontManager manager = new FontManager();
            Assert.Equal(0, manager.CacheCount);
            Assert.False(manager.IsCached("font.fake", 16));

            CachedFont? first = manager.GetFont("font.fake", 16);
            Assert.NotNull(first);
            Assert.Equal(1, manager.CacheCount);
            Assert.True(manager.IsCached("font.fake", 16));
            Assert.Equal(1, first.RefCount);
            Assert.NotNull(first.Font);
            Assert.NotNull(first.Atlas);

            // The same key hands back the SAME instance, with another reference on it.
            CachedFont? again = manager.GetFont("font.fake", 16);
            Assert.Same(first, again);
            Assert.Equal(2, first.RefCount);

            // A different size is a different bake and so a different entry.
            CachedFont? larger = manager.GetFont("font.fake", 32);
            Assert.NotSame(first, larger);
            Assert.Equal(2, manager.CacheCount);
        }
        finally
        {
            FontParserFactory.Shutdown();
            FontAtlasBakerFactory.Shutdown();
        }
    }

    /// Releasing does not free: the next frame will very likely want the font again. ClearUnused
    /// is what actually evicts, and only what nothing holds.
    [Fact]
    public void ReleasingKeepsTheFontUntilClearUnused()
    {
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.SetAtlasCache(null);
        FontParserFactory.RegisterParser(new FakeParser());
        FontAtlasBakerFactory.RegisterBaker(new FakeBaker());

        try
        {
            using FontManager manager = new FontManager();
            CachedFont? small = manager.GetFont("font.fake", 16);
            Assert.NotNull(small);
            manager.GetFont("font.fake", 16); // A second reference on the same entry.
            manager.GetFont("font.fake", 32);

            manager.ReleaseFont(small);
            manager.ClearUnused();

            // One reference still outstanding, so nothing goes.
            Assert.Equal(2, manager.CacheCount);
            Assert.False(small.IsDisposed);

            manager.ReleaseFont(small);
            manager.ClearUnused();

            // Only the 16px entry, which is now unreferenced.
            Assert.Equal(1, manager.CacheCount);
            Assert.False(manager.IsCached("font.fake", 16));
            Assert.True(manager.IsCached("font.fake", 32));

            // And it was released rather than merely dropped, which is what a destructor did.
            Assert.True(small.IsDisposed);

            manager.ClearAll();
            Assert.Equal(0, manager.CacheCount);
        }
        finally
        {
            FontParserFactory.Shutdown();
            FontAtlasBakerFactory.Shutdown();
        }
    }

    /// A load that cannot happen answers null rather than caching a broken entry, so the next
    /// attempt tries again instead of returning the same failure forever.
    [Fact]
    public void AFailedLoadCachesNothing()
    {
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.SetAtlasCache(null);

        using FontManager manager = new FontManager();

        // No parser registered at all.
        Assert.Null(manager.GetFont("font.fake", 16));
        Assert.Equal(0, manager.CacheCount);

        // A parser but no baker: parsed, then nothing can bake it.
        FontParserFactory.RegisterParser(new FakeParser());
        Assert.Null(manager.GetFont("font.fake", 16));
        Assert.Equal(0, manager.CacheCount);

        FontParserFactory.Shutdown();
    }

    /// The shaper each loaded font gets comes from the factory the manager was given, and a
    /// manager without one loads a font that has no shaper rather than refusing.
    [Fact]
    public void TheManagerGivesEachFontTheShaperItsFactoryMakes()
    {
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();
        FontAtlasBakerFactory.SetAtlasCache(null);
        FontParserFactory.RegisterParser(new FakeParser());
        FontAtlasBakerFactory.RegisterBaker(new FakeBaker());

        try
        {
            using FontManager without = new FontManager();
            CachedFont? plain = without.GetFont("font.fake", 16);
            Assert.NotNull(plain);
            Assert.Null(plain.Shaper);

            using FontManager with = new FontManager();
            with.SetShaperFactory(() => new CountingShaper());
            CachedFont? shaped = with.GetFont("font.fake", 16);
            Assert.NotNull(shaped);
            Assert.IsType<CountingShaper>(shaped.Shaper);

            // And the whole unit is released together: the shaper goes with the font and atlas.
            with.ClearAll();
            Assert.True(shaped.IsDisposed);
            Assert.True(((CountingShaper)shaped.Shaper!).Disposed);
        }
        finally
        {
            FontParserFactory.Shutdown();
            FontAtlasBakerFactory.Shutdown();
        }
    }

    /// The process wide shaper choice: the one registered last wins, and with none registered a
    /// service is left to its own default.
    [Fact]
    public void TheLastRegisteredShaperWins()
    {
        Assert.Equal(0, TextShaperFactory.Count);
        Assert.Null(TextShaperFactory.Create());

        TextShaperFactory.Register(First);
        TextShaperFactory.Register(Second);
        Assert.Equal(2, TextShaperFactory.Count);
        Assert.IsType<CountingShaper>(TextShaperFactory.Create());

        // Registering the newest again changes nothing, rather than adding a duplicate.
        TextShaperFactory.Register(Second);
        Assert.Equal(2, TextShaperFactory.Count);

        // An earlier one registered again moves to the front of the queue.
        TextShaperFactory.Register(First);
        Assert.Equal(2, TextShaperFactory.Count);
        Assert.IsType<OtherShaper>(TextShaperFactory.Create());

        TextShaperFactory.Unregister(First);
        TextShaperFactory.Unregister(Second);
        Assert.Equal(0, TextShaperFactory.Count);
        Assert.Null(TextShaperFactory.Create());

        static ITextShaper First() => new OtherShaper();
        static ITextShaper Second() => new CountingShaper();
    }

    /// A one to one shaper reaches no glyphs beyond the codepoints' own, and a process with no
    /// shaper registered reaches none either.
    [Fact]
    public void ReachableGlyphsAsksTheRegisteredShaper()
    {
        List<int> glyphs = [42];
        StubFont font = new StubFont();

        TextShaperFactory.ReachableGlyphs(font, FontLoadOptions.Default(), glyphs);
        Assert.Empty(glyphs); // cleared, and nothing added with no shaper registered

        TextShaperFactory.Register(Make);
        try
        {
            TextShaperFactory.ReachableGlyphs(font, FontLoadOptions.Small(), glyphs);

            // The shaper was handed the whole range it was asked about, and let go of afterwards.
            Assert.Equal([FontLoadOptions.Small().CharacterCount], glyphs);
        }
        finally
        {
            TextShaperFactory.Unregister(Make);
        }

        static ITextShaper Make() => new CountingShaper();
    }

}
