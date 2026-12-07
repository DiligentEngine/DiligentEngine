using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.Fonts.DistanceField.Baker.Tests;

/// Bringing the distance-field baker up alongside the TrueType backend.
///
/// These two are meant to COEXIST: the distance-field side registers only a baker, and relies on
/// the TrueType parser to have produced the font. So the interesting property is that both are
/// registered at once and each request reaches the right one.
///
/// The factories are process global, so this runs in a collection of its own rather than beside
/// the bake cases, which construct bakers directly and never register them.
[Collection("FontRegistries")]
public sealed class DistanceFieldFontsTests : System.IDisposable
{
    public DistanceFieldFontsTests() => ClearRegistries();

    public void Dispose() => ClearRegistries();

    [Fact]
    public void InitializeRegistersOnlyABaker()
    {
        DistanceFieldFonts.Initialize();

        Assert.Equal(1, FontAtlasBakerFactory.BakerCount);
        Assert.Equal(0, FontParserFactory.ParserCount);
        Assert.True(DistanceFieldFonts.IsInitialized);

        // Idempotent, so a host bringing it up twice is not consulted twice.
        DistanceFieldFonts.Initialize();
        Assert.Equal(1, FontAtlasBakerFactory.BakerCount);

        DistanceFieldFonts.Shutdown();
        Assert.Equal(0, FontAtlasBakerFactory.BakerCount);
        Assert.False(DistanceFieldFonts.IsInitialized);
    }

    /// With both backends up, the atlas MODE is what picks the baker. This is the whole reason
    /// the two register side by side: the same .ttf bakes either way.
    [Fact]
    public void TheModeChoosesBetweenTheTwoBakers()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeFonts.Initialize();
        DistanceFieldFonts.Initialize();
        Assert.Equal(2, FontAtlasBakerFactory.BakerCount);

        FontLoadOptions coverage = FontLoadOptions.Default();
        coverage.AtlasMode = AtlasMode.Coverage;
        IFontAtlasBaker? coverageBaker = FontAtlasBakerFactory.GetBakerForFont(font, coverage);
        Assert.NotNull(coverageBaker);
        Assert.IsNotType<DistanceFieldFontAtlasBaker>(coverageBaker);

        FontLoadOptions distanceField = FontLoadOptions.DistanceField();
        IFontAtlasBaker? distanceFieldBaker =
            FontAtlasBakerFactory.GetBakerForFont(font, distanceField);
        Assert.NotNull(distanceFieldBaker);
        Assert.IsType<DistanceFieldFontAtlasBaker>(distanceFieldBaker);
    }

    /// Shutting one down leaves the other registered, which is what a host switching a single
    /// backend off depends on.
    [Fact]
    public void ShuttingOneDownLeavesTheOther()
    {
        TrueTypeFonts.Initialize();
        DistanceFieldFonts.Initialize();

        DistanceFieldFonts.Shutdown();

        Assert.Equal(1, FontAtlasBakerFactory.BakerCount);
        Assert.Equal(1, FontParserFactory.ParserCount);
        Assert.NotNull(FontAtlasBakerFactory.GetBakerForExtension(".ttf"));
    }

    private static void ClearRegistries()
    {
        DistanceFieldFonts.Shutdown();
        TrueTypeFonts.Shutdown();
        FontParserFactory.Shutdown();
        FontAtlasBakerFactory.Shutdown();
    }
}

/// The font factories are process global, so everything that touches them runs in one collection
/// rather than in parallel.
[CollectionDefinition("FontRegistries", DisableParallelization = true)]
public sealed class FontRegistriesCollection;
