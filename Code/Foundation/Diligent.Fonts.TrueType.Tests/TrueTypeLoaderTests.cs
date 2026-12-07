using System;
using Diligent.Core;
using Diligent.Core.IO;
using Xunit;

namespace Diligent.Fonts.TrueType.Tests;

/// The wiring: what this backend claims, and that bringing it up is enough for a .ttf to load
/// without anything naming this library.
///
/// The two factories are process global, so every case here EMPTIES them first and again on the
/// way out. In the Beef that was enough on its own, because its runner took one case at a time;
/// xunit runs classes in parallel, so the collection below is what keeps these and the service
/// suite off each other's registries.
[Collection("FontRegistries")]
public sealed class TrueTypeLoaderTests : IDisposable
{
    public TrueTypeLoaderTests() => ClearRegistries();

    public void Dispose() => ClearRegistries();

    [Fact]
    public void TheParserClaimsTheTrueTypeExtensions()
    {
        TrueTypeFontParser parser = new TrueTypeFontParser();
        Assert.True(parser.SupportsExtension(".ttf"));
        Assert.True(parser.SupportsExtension(".ttc"), "a TrueType collection");
        Assert.True(parser.SupportsExtension(".otf"),
            "and OpenType, which stb also reads");

        // Case comes from the filesystem, not from us.
        Assert.True(parser.SupportsExtension(".TTF"));
        Assert.True(parser.SupportsExtension(".Otf"));

        Assert.False(parser.SupportsExtension(".png"));
        Assert.False(parser.SupportsExtension(".fnt"), "a bitmap font is another backend's");
        Assert.False(parser.SupportsExtension("ttf"), "the dot is part of it");
        Assert.False(parser.SupportsExtension(string.Empty));
    }

    [Fact]
    public void TheBakerClaimsTheSameExtensions()
    {
        TrueTypeFontAtlasBaker baker = new TrueTypeFontAtlasBaker();
        Assert.True(baker.SupportsExtension(".ttf"));
        Assert.True(baker.SupportsExtension(".otf"));
        Assert.True(baker.SupportsExtension(".TTC"));
        Assert.False(baker.SupportsExtension(".png"));
    }

    /// Initialize puts BOTH in place, and Shutdown takes both back out. A backend that
    /// registered only its parser would parse a font and then fail to bake it.
    [Fact]
    public void InitializeWiresBothFactoriesAndShutdownEmptiesThem()
    {
        Assert.False(FontParserFactory.HasParsers, "starting empty");
        Assert.False(FontAtlasBakerFactory.HasBakers);

        TrueTypeFonts.Initialize();

        Assert.Equal(1, FontParserFactory.ParserCount);
        Assert.Equal(1, FontAtlasBakerFactory.BakerCount);
        Assert.NotNull(FontParserFactory.GetParserForExtension(".ttf"));
        Assert.NotNull(FontAtlasBakerFactory.GetBakerForExtension(".ttf"));
        Assert.Null(FontParserFactory.GetParserForExtension(".png"));

        TrueTypeFonts.Shutdown();

        Assert.Equal(0, FontParserFactory.ParserCount);
        Assert.Equal(0, FontAtlasBakerFactory.BakerCount);
    }

    /// Bringing the backend up twice leaves one of each, or a load would consult the same parser
    /// twice.
    [Fact]
    public void InitializingTwiceStillLeavesOneOfEach()
    {
        TrueTypeFonts.Initialize();
        TrueTypeFonts.Initialize();
        TrueTypeFonts.Initialize();

        Assert.Equal(1, FontParserFactory.ParserCount);
        Assert.Equal(1, FontAtlasBakerFactory.BakerCount);
        Assert.True(TrueTypeFonts.IsInitialized);

        TrueTypeFonts.Shutdown();
        Assert.Equal(0, FontParserFactory.ParserCount);
        Assert.Equal(0, FontAtlasBakerFactory.BakerCount);
        Assert.False(TrueTypeFonts.IsInitialized);
    }

    /// Shutdown takes out THIS backend and leaves the rest of the process alone. A host running
    /// several font backends must not lose the others when one goes down.
    [Fact]
    public void ShutdownLeavesAnotherBackendRegistered()
    {
        StubParser other = new StubParser();
        FontParserFactory.RegisterParser(other);
        TrueTypeFonts.Initialize();
        Assert.Equal(2, FontParserFactory.ParserCount);

        TrueTypeFonts.Shutdown();

        Assert.Equal(1, FontParserFactory.ParserCount);
        Assert.Same(other, FontParserFactory.GetParserForExtension(".stub"));
        Assert.Null(FontParserFactory.GetParserForExtension(".ttf"));
    }

    /// Somebody emptying the registry wholesale leaves this backend's slots pointing at entries
    /// the registry no longer holds. The Beef had to not free them a second time; here there is
    /// nothing to free, so what is left to check is that Shutdown still reports the backend down
    /// and that it comes back up cleanly.
    [Fact]
    public void ShutdownAfterTheRegistryWasEmptiedStillComesBackUp()
    {
        TrueTypeFonts.Initialize();
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();

        TrueTypeFonts.Shutdown();
        Assert.False(TrueTypeFonts.IsInitialized);

        TrueTypeFonts.Initialize();
        Assert.Equal(1, FontParserFactory.ParserCount);
    }

    /// Registering the SAME instance twice is what the registry does deduplicate, so a module
    /// brought up twice is not consulted twice.
    [Fact]
    public void RegisteringOneInstanceTwiceIsIgnored()
    {
        TrueTypeFontParser parser = new TrueTypeFontParser();
        FontParserFactory.RegisterParser(parser);
        FontParserFactory.RegisterParser(parser);
        Assert.Equal(1, FontParserFactory.ParserCount);

        FontParserFactory.RegisterParser(null);
        Assert.Equal(1, FontParserFactory.ParserCount);
    }

    /// With nothing registered a load is refused rather than crashing on an empty table.
    [Fact]
    public void WithNoParsersALoadIsRefused()
    {
        FontLoadOptions options = FontLoadOptions.Default();

        Result<IFont, FontLoadResult> fromFile =
            FontParserFactory.ParseFromFile("anything.ttf", options);
        Assert.True(fromFile.IsError);
        Assert.Equal(FontLoadResult.UnsupportedFormat, fromFile.Error);

        Result<IFont, FontLoadResult> fromMemory =
            FontParserFactory.ParseFromMemory((byte[])[0, 1, 0, 0], ".ttf", options);
        Assert.True(fromMemory.IsError);
        Assert.Equal(FontLoadResult.UnsupportedFormat, fromMemory.Error);
    }

    /// A format nobody claims is refused even with the backend up, and the extension is what
    /// decides: the file is never opened.
    [Fact]
    public void AnUnclaimedExtensionIsRefusedWithTheBackendUp()
    {
        TrueTypeFonts.Initialize();

        Result<IFont, FontLoadResult> parsed =
            FontParserFactory.ParseFromFile("nonexistent.png", FontLoadOptions.Default());
        Assert.True(parsed.IsError);
        Assert.Equal(FontLoadResult.UnsupportedFormat, parsed.Error);
    }

    /// The whole point of the seam: a real font loads through the factory, with the caller naming
    /// only a path.
    [Fact]
    public void ARealFontLoadsThroughTheFactoryAndBakesThroughIt()
    {
        string? path = TestFont.FindPath();
        Assert.NotNull(path);

        TrueTypeFonts.Initialize();

        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = 24.0f;

        Result<IFont, FontLoadResult> parsed = FontParserFactory.ParseFromFile(path, options);
        Assert.True(parsed.IsOk);
        IFont font = parsed.Value;
        try
        {
            Assert.Equal(TrueTypeCommon.BackendTypeId, font.BackendTypeId);
            Assert.True(font.Metrics.LineHeight > 0);

            // And the baker registered alongside it recognises what that parser produced.
            IFontAtlasBaker? baker = FontAtlasBakerFactory.GetBakerForFont(font, options);
            Assert.NotNull(baker);
            Assert.True(baker.CanBake(font, options));

            Result<IFontAtlas, FontLoadResult> baked =
                FontAtlasBakerFactory.Bake(font, options);
            Assert.True(baked.IsOk);
            try
            {
                Assert.True(baked.Value.Width > 0);
            }
            finally
            {
                (baked.Value as IDisposable)?.Dispose();
            }
        }
        finally
        {
            (font as IDisposable)?.Dispose();
        }
    }

    /// TrueTypeFonts first, so its slots are dropped and a later Initialize really does register
    /// again; then the registries, to take out anything a case added by hand.
    private static void ClearRegistries()
    {
        TrueTypeFonts.Shutdown();
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();
    }

    /// A stand in for another backend, claiming an extension this one never will.
    private sealed class StubParser : IFontParser
    {
        private static readonly string[] ExtensionList = [".stub"];

        public ReadOnlySpan<string> SupportedExtensions => ExtensionList;

        public bool SupportsExtension(ReadOnlySpan<char> fileExtension)
            => fileExtension.Equals(".stub", StringComparison.Ordinal);

        public Result<IFont, FontLoadResult> ParseFromFile(string filePath,
            FontLoadOptions options)
            => Result<IFont, FontLoadResult>.Fail(FontLoadResult.UnsupportedFormat);

        public Result<IFont, FontLoadResult> ParseFromMemory(ReadOnlySpan<byte> data,
            FontLoadOptions options)
            => Result<IFont, FontLoadResult>.Fail(FontLoadResult.UnsupportedFormat);

        public Result<IFont, FontLoadResult> ParseFromStream(IStream stream,
            FontLoadOptions options)
            => Result<IFont, FontLoadResult>.Fail(FontLoadResult.UnsupportedFormat);
    }
}

/// The font factories are process global, so everything that touches them runs in one
/// collection rather than in parallel.
[CollectionDefinition("FontRegistries", DisableParallelization = true)]
public sealed class FontRegistriesCollection;
