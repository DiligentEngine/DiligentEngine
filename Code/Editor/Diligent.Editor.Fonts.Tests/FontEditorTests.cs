namespace Diligent.Editor.Fonts.Tests;

using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Fonts.Pipeline;
using Diligent.VFS;
using Xunit;

/// The font editor's registration, size list, the asset's snapshot and thumbnail.
public class FontEditorTests
{
    private const string Roboto = "Engine/Fonts/roboto/Roboto-Bold.ttf";

    [Fact]
    public void RegisteringRoutesFontAssetToTheFactory()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        FontEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(FontAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(FontAsset), found.PrimaryType);
    }

    [Fact]
    public void TheSizeListParsesAndFormatsAsThePageShowsIt()
    {
        List<float> sizes = [];
        Assert.True(FontSizes.Parse("12, 14.5; 24 32", sizes));
        Assert.Equal(4, sizes.Count);
        Assert.Equal(12.0f, sizes[0]);
        Assert.True(System.Math.Abs(sizes[1] - 14.5f) < 1e-4f);
        Assert.Equal(32.0f, sizes[3]);
        Assert.Equal("12, 14.5, 24, 32", FontSizes.Format(sizes));

        // Junk, an empty list, zero and an oversize entry are refused, leaving the list alone.
        Assert.False(FontSizes.Parse("12, abc", sizes));
        Assert.False(FontSizes.Parse(string.Empty, sizes));
        Assert.False(FontSizes.Parse("0, 12", sizes));
        Assert.False(FontSizes.Parse("600", sizes));
        Assert.Equal(4, sizes.Count);
    }

    [Fact]
    public void TheSnapshotRoundTripsTheBakeSettings()
    {
        FontsPipeline.RegisterAll();

        FontAsset a = new FontAsset
        {
            Mode = FontBakeMode.DistanceField,
            DistanceFieldSize = 64.0f,
            FirstCodepoint = 65,
            LastCodepoint = 90,
            AtlasWidth = 256,
            AtlasHeight = 128,
        };

        a.FileName.Set("Fonts/Roboto-Bold.ttf");
        a.Family = "Roboto";
        a.Sizes.Clear();
        a.Sizes.Add(18.0f);

        List<byte> blob = [];
        ObjectSnapshot.Take(a, blob);

        FontAsset b = new FontAsset();
        Assert.True(ObjectSnapshot.Restore(b, [.. blob]));
        Assert.Equal("Fonts/Roboto-Bold.ttf", b.FileName.Value);
        Assert.Equal("Roboto", b.Family);
        Assert.Equal(FontBakeMode.DistanceField, b.Mode);
        Assert.Equal(18.0f, Assert.Single(b.Sizes));
        Assert.Equal(64.0f, b.DistanceFieldSize);
        Assert.Equal(65, b.FirstCodepoint);
        Assert.Equal(90, b.LastCodepoint);
        Assert.Equal(256u, b.AtlasWidth);
        Assert.Equal(128u, b.AtlasHeight);
    }

    [Fact]
    public void TheThumbnailRasterizesAGlyphSampleFromTtfBytes()
    {
        string root = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, root);

        List<byte> ttf = [];
        Assert.True(FileSystem.ReadFile(DataRoot.DataPath(root, Roboto), ttf).IsOk);
        Assert.NotEmpty(ttf);

        FontThumbnailGenerator generator = new FontThumbnailGenerator();
        Diligent.Image.Image tile = new Diligent.Image.Image();
        Assert.True(generator.Generate([.. ttf], tile).IsOk);
        Assert.Equal(ThumbnailService.ThumbnailSize, tile.Width);

        System.Span<byte> px = tile.PixelData;
        int inked = 0;
        for (int p = 0; p < px.Length; p += 4)
        {
            if (px[p] > 60)
            {
                inked++;
            }
        }

        // "Ag" at 72px covers far more than noise.
        Assert.True(inked > 200);

        // A coverage bake through the page's path lands an atlas too.
        FontBakeRequest request = new FontBakeRequest
        {
            Valid = true,
            Path = DataRoot.DataPath(root, Roboto),
            Size = 24.0f,
            FirstCodepoint = 'A',
            LastCodepoint = 'Z',
            AtlasWidth = 256,
            AtlasHeight = 256,
        };

        FontBakeOutcome outcome = new FontBakeOutcome();
        FontBake.Run(request, outcome);
        Assert.NotNull(outcome.Image);
        Assert.Equal(26, outcome.Glyphs);
        Assert.Equal(24.0f, outcome.Size);
    }

    [Fact]
    public void TheThumbnailRejectsNonFontBytes()
    {
        byte[] junk = new byte[32];
        FontThumbnailGenerator generator = new FontThumbnailGenerator();
        Diligent.Image.Image tile = new Diligent.Image.Image();
        Assert.True(generator.Generate(junk, tile).IsError);

        // An invalid request bakes nothing, and keeps its generation.
        FontBakeRequest request = new FontBakeRequest
        {
            Generation = 7,
        };

        FontBakeOutcome outcome = new FontBakeOutcome();
        FontBake.Run(request, outcome);
        Assert.Null(outcome.Image);
        Assert.Equal(7u, outcome.Generation);
    }
}
