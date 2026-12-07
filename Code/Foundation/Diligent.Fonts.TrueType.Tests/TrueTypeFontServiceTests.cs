using System;
using System.IO;
using Diligent.Imaging;
using Xunit;

namespace Diligent.Fonts.TrueType.Tests;

/// Resolving a family and a size against loaded faces.
///
/// In the same collection as the loader suite: a service registers the backend when it is built,
/// and two of these cases add a baker or a shaper to the process wide factories.
[Collection("FontRegistries")]
public sealed class TrueTypeFontServiceTests
{
    [Fact]
    public void TheFirstFamilyLoadedBecomesTheDefault()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Second", path, Options(16.0f)));

        Assert.Equal("Roboto", service.DefaultFontFamily);
        Assert.Same(service.GetFont("Roboto", 16.0f), service.GetFont(16.0f));
    }

    /// Before anything is loaded there is nothing to hand back, and asking is not a crash.
    [Fact]
    public void AnEmptyServiceAnswersWithNothing()
    {
        using TrueTypeFontService service = new TrueTypeFontService();

        Assert.Null(service.GetFont(16.0f));
        Assert.Null(service.GetFont("Roboto", 16.0f));
        Assert.Null(service.GetAtlasTexture("Roboto", 16.0f));
        Assert.Equal("Default", service.DefaultFontFamily);
    }

    [Fact]
    public void AMissingFileIsRefused()
    {
        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.NotEqual(FontLoadResult.Success,
            service.LoadFont("Nothing", "no-such-font.ttf", Options(16.0f)));
        Assert.Equal(0, service.FontCount);
    }

    /// A family is written however the caller felt like writing it.
    [Fact]
    public void TheFamilyMatchIsCaseInsensitive()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));
        Assert.NotNull(service.GetFont("ROBOTO", 16.0f));
        Assert.Same(service.GetFont("Roboto", 16.0f), service.GetFont("roboto", 16.0f));
    }

    /// A coverage family answers each size with its own bake, cached: drawn from one bake, every
    /// label in a game without a UI font came out at the bake's size whatever its font size. A
    /// fraction rounds to the whole pixel, and a size past the first atlas grows it.
    [Fact]
    public void ACoverageFamilyAnswersEachSizeWithItsOwnBake()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));

        CachedFont? small = service.GetFont("Roboto", 16.0f);
        CachedFont? large = service.GetFont("Roboto", 40.0f);
        CachedFont? huge = service.GetFont("Roboto", 72.0f);
        Assert.NotNull(small);
        Assert.NotNull(large);
        Assert.NotNull(huge);
        Assert.True(System.Math.Abs(small.Font.PixelHeight - 16.0f) < 0.01f);
        Assert.True(System.Math.Abs(large.Font.PixelHeight - 40.0f) < 0.01f);
        Assert.True(System.Math.Abs(huge.Font.PixelHeight - 72.0f) < 0.01f);
        Assert.True(huge.Font.Metrics.Ascent > large.Font.Metrics.Ascent);
        Assert.True(large.Font.Metrics.Ascent > small.Font.Metrics.Ascent);

        // Cached: the same size again is the same font, a fraction rounds to the whole pixel.
        Assert.Same(large, service.GetFont("Roboto", 40.0f));
        Assert.Same(large, service.GetFont("Roboto", 40.3f));
        Assert.Equal(3, service.FontCount);
        Assert.Same(service.GetAtlasTexture(large), service.GetAtlasTexture("Roboto", 40.0f));

        // An unknown family falls back to the default family's first bake, as before.
        CachedFont? fallback = service.GetFont("Nope", 24.0f);
        Assert.NotNull(fallback);
        Assert.True(System.Math.Abs(fallback.Font.PixelHeight - 16.0f) < 0.01f);

        // Which is why HasFamily is asked, not GetFont.
        Assert.True(service.HasFamily("Roboto"));
        Assert.False(service.HasFamily("Nope"));
    }

    /// A family loaded from memory bakes its other sizes from the bytes the service kept.
    [Fact]
    public void AFamilyLoadedFromMemoryBakesItsOtherSizesFromTheKeptBytes()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        byte[] bytes = File.ReadAllBytes(path);
        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success, service.LoadFontFromMemory("Roboto", bytes));

        // The service keeps its own copy, so scribbling over the caller's changes nothing.
        Array.Clear(bytes);

        CachedFont? big = service.GetFont("Roboto", 30.0f);
        Assert.NotNull(big);
        Assert.True(System.Math.Abs(big.Font.PixelHeight - 30.0f) < 0.01f);
    }

    /// An unknown family falls to the DEFAULT face, so text still draws.
    [Fact]
    public void AnUnknownFamilyFallsToTheDefault()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));
        Assert.Same(service.GetFont("Roboto", 16.0f),
            service.GetFont("Nothing At All", 16.0f));
    }

    /// The atlas comes back as an image a renderer can upload, found either by the font it
    /// belongs to or by family and size.
    [Fact]
    public void TheAtlasTextureIsReachableBothWays()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));

        CachedFont? font = service.GetFont("Roboto", 16.0f);
        ImageData? texture = service.GetAtlasTexture(font);
        Assert.NotNull(texture);
        Assert.True((texture.Width > 0) && (texture.Height > 0));
        Assert.Equal(PixelFormat.RGBA8, texture.Format);
        Assert.Same(texture, service.GetAtlasTexture("Roboto", 16.0f));
    }

    /// A font the service never handed out has no texture here.
    [Fact]
    public void AnUnknownFontHasNoTexture()
    {
        using TrueTypeFontService service = new TrueTypeFontService();
        using TrueTypeFont font = new TrueTypeFont();
        using TrueTypeFontAtlas atlas = new TrueTypeFontAtlas();
        using CachedFont stranger = new CachedFont(font, atlas);
        Assert.Null(service.GetAtlasTexture(stranger));
    }

    /// A distance field family serves EVERY size from one bake: a size it was not baked at gets
    /// a scaled view, cached so the next request finds it exactly, and sharing the base's
    /// texture rather than baking a second one.
    [Fact]
    public void ADistanceFieldFamilySynthesizesEverySize()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        FakeDistanceFieldBaker baker = new FakeDistanceFieldBaker();
        FontAtlasBakerFactory.RegisterBaker(baker);
        try
        {
            using TrueTypeFontService service = new TrueTypeFontService();
            Assert.Equal(FontLoadResult.Success, service.LoadFont("RobotoDF", path,
                Options(48.0f, AtlasMode.DistanceField)));

            CachedFont? baked = service.GetFont("RobotoDF", 48.0f);
            Assert.NotNull(baked);
            Assert.Equal(AtlasMode.DistanceField, baked.Atlas.Mode);

            CachedFont? scaled = service.GetFont("RobotoDF", 12.0f);
            Assert.NotNull(scaled);
            Assert.NotSame(baked, scaled);
            Assert.Equal(12.0f, scaled.Font.PixelHeight);
            Assert.Equal(2, service.FontCount);

            Assert.Same(scaled, service.GetFont("RobotoDF", 12.0f));
            Assert.Equal(2, service.FontCount);

            // The view shares the base's texture, which is the point of one bake per family.
            Assert.Same(service.GetAtlasTexture(baked), service.GetAtlasTexture(scaled));
        }
        finally
        {
            FontAtlasBakerFactory.UnregisterBaker(baker);
        }
    }

    /// A coverage family does NOT synthesize: its glyphs were rasterised at one size, and
    /// scaling those is exactly the blur a distance field exists to avoid. Another size is a
    /// bake of its own, with its own texture.
    [Fact]
    public void ACoverageFamilyDoesNotSynthesize()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));

        CachedFont? twelve = service.GetFont("Roboto", 12.0f);
        CachedFont? sixteen = service.GetFont("Roboto", 16.0f);
        Assert.NotNull(twelve);
        Assert.NotSame(sixteen, twelve);
        Assert.IsNotType<ScaledFontView>(twelve.Font);
        Assert.Equal(12.0f, twelve.Font.PixelHeight);
        Assert.NotSame(service.GetAtlasTexture(sixteen), service.GetAtlasTexture(twelve));
        Assert.Equal(2, service.FontCount);
    }

    /// The default family can be pointed at another loaded face.
    [Fact]
    public void TheDefaultFamilyCanBeMoved()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Second", path, Options(20.0f)));

        service.SetDefaultFamily("Second");
        Assert.Same(service.GetFont("Second", 20.0f), service.GetFont(20.0f));
    }

    /// Bytes already in memory load the same way a file does: the embedded fallback a relocated
    /// build falls back on.
    [Fact]
    public void AFaceLoadsFromMemory()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        byte[] bytes = File.ReadAllBytes(path);
        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFontFromMemory("Embedded", bytes, Options(16.0f)));
        Assert.NotNull(service.GetFont("Embedded", 16.0f));
    }

    /// Releasing is a no op: the service owns its faces, and the next frame will ask again.
    [Fact]
    public void ReleasingKeepsTheFont()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using TrueTypeFontService service = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            service.LoadFont("Roboto", path, Options(16.0f)));

        CachedFont? font = service.GetFont("Roboto", 16.0f);
        service.ReleaseFont(font);
        Assert.Same(font, service.GetFont("Roboto", 16.0f));
    }

    /// A font takes the shaper of the backend registered last, when it loads; with none
    /// registered, the basic shaper.
    [Fact]
    public void AFontTakesTheRegisteredShaper()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        Func<ITextShaper> creator = () => new RegisteredShaper();
        TextShaperFactory.Register(creator);
        try
        {
            using TrueTypeFontService service = new TrueTypeFontService();
            Assert.Equal(FontLoadResult.Success,
                service.LoadFont("Roboto", path, Options(16.0f)));
            Assert.IsType<RegisteredShaper>(service.GetFont("Roboto", 16.0f)!.Shaper);

            // Another size, baked when asked for, asks again.
            Assert.IsType<RegisteredShaper>(service.GetFont("Roboto", 13.0f)!.Shaper);
        }
        finally
        {
            TextShaperFactory.Unregister(creator);
        }

        Assert.Equal(0, TextShaperFactory.Count);

        using TrueTypeFontService plain = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success,
            plain.LoadFont("Roboto", path, Options(16.0f)));
        ITextShaper? shaper = plain.GetFont("Roboto", 16.0f)!.Shaper;
        Assert.IsType<TrueTypeTextShaper>(shaper);
    }

    /// Every size asked for baked an atlas that was never freed, and a size that failed to bake
    /// was baked again (opening and parsing the font) on every request for it.
    [Fact]
    public void AFamilyBakesSoManySizesAndASizeThatWillNotBakeIsNotTriedAgain()
    {
        string? path = TestFont.FindPath();
        if (path is null)
        {
            return;
        }

        using (TrueTypeFontService service = new TrueTypeFontService())
        {
            Assert.Equal(FontLoadResult.Success,
                service.LoadFont("Roboto", path, Options(16.0f)));
            int loaded = service.FontCount;
            for (int size = 10; size < 70; size++)
            {
                // Past the cap: the closest answers.
                Assert.NotNull(service.GetFont("Roboto", size));
            }

            Assert.True(service.FontCount <= loaded + 24, $"{service.FontCount} fonts");
        }

        // A family whose file is gone after it loaded cannot bake another size: tried once.
        string scratch = Path.Combine(Path.GetTempPath(),
            $"scratch_ttf_failed_bake_{Guid.NewGuid():N}.ttf");
        File.Copy(path, scratch, true);

        using TrueTypeFontService gone = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success, gone.LoadFont("Gone", scratch, Options(16.0f)));
        File.Delete(scratch);

        CachedFont? first = gone.GetFont("Gone", 33.0f);
        CachedFont? second = gone.GetFont("Gone", 33.0f);
        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.Equal(1, gone.FailedBakeCount);
    }

    private static FontLoadOptions Options(float pixelHeight,
        AtlasMode mode = AtlasMode.Coverage)
    {
        // The default 512 square atlas: the small preset's 256 cannot hold ASCII at 24px with
        // oversampling, and a packing failure would look like a service defect.
        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = pixelHeight;
        options.AtlasMode = mode;
        return options;
    }

    /// A shaper a backend registered, to tell it from the basic one.
    private sealed class RegisteredShaper : TrueTypeTextShaper;
}
