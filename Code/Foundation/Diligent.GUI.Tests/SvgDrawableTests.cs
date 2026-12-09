using System;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The SVG drawable and picking a picture by its source.
///
/// NOT THE BEEF'S CASES. Its SvgDrawableTests has eleven, and every one of them reaches
/// MarkupFixtures, NodeFixtures, SceneFixtures or WidgetFixtures, which build a scene out of the
/// widget tree; they come when those do. What is here covers what landed: the document it holds,
/// its intrinsic size, the white and tinted draw paths with and without a picture baker, the file
/// ending test, and which drawable a source picks.
public class SvgDrawableTests
{
    private const string Square =
        "<svg width='20' height='10'><rect width='20' height='10' fill='red'/></svg>";

    /// A provider that answers for the paths it is given and counts what it was asked.
    private sealed class StubProvider : ResourceProvider
    {
        public SVGDocument? SvgAnswer { get; set; }

        public ImageData? ImageAnswer { get; set; }

        public int SvgAsks { get; private set; }

        public int ImageAsks { get; private set; }

        public override ImageData? LoadImage(ReadOnlySpan<char> path)
        {
            ImageAsks++;
            return ImageAnswer;
        }

        public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

        public override SVGDocument? LoadSvg(ReadOnlySpan<char> path)
        {
            SvgAsks++;
            return SvgAnswer;
        }
    }

    /// Bakes into a region once it is told to, and counts the askings.
    private sealed class StubBaker : IPictureBaker
    {
        public bool HasRegion { get; set; }

        public int Asked { get; private set; }

        public bool LastMask { get; private set; }

        public uint LastWidth { get; private set; }

        public ulong Generation => 1;

        public ImageData? Baked(SVGDocument document, uint width, uint height) => null;

        public PictureRegion? AtlasRegion(SVGDocument document, uint width, uint height, bool mask)
        {
            Asked++;
            LastMask = mask;
            LastWidth = width;
            if (!HasRegion)
            {
                return null;
            }

            return new PictureRegion
            {
                Page = null,
                Source = new Rectangle(0.0f, 0.0f, width, height),
            };
        }
    }

    private static SVGDocument Document()
    {
        Result<SVGDocument> loaded = SVGLoader.Load(Square);
        Assert.True(loaded.IsOk);
        return loaded.Value;
    }

    [Fact]
    public void FromTextHoldsItsDocumentAndRefusesWhatDoesNotParse()
    {
        SvgDrawable? made = SvgDrawable.FromText(Square);
        Assert.NotNull(made);
        Assert.NotNull(made!.Document);

        // The Beef took an `owns` flag here and deleted the document with itself; there is nothing
        // to own, so the only question left is whether it parsed.
        Assert.Null(SvgDrawable.FromText("not markup at all"));
        Assert.Null(SvgDrawable.FromText(string.Empty));
    }

    [Fact]
    public void ItsIntrinsicSizeIsTheDocumentsAndNothingWithoutOne()
    {
        SvgDrawable sized = new SvgDrawable(Document());
        Assert.True(sized.IntrinsicSize.HasValue);
        Assert.Equal(20.0f, sized.IntrinsicSize!.Value.X);
        Assert.Equal(10.0f, sized.IntrinsicSize.Value.Y);

        Assert.False(new SvgDrawable(null).IntrinsicSize.HasValue);
    }

    [Fact]
    public void WithNoBakerItDrawsAsPathsAndAnEmptyRectDrawsNothing()
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);

        new SvgDrawable(Document()).Draw(dc, new Rect(0.0f, 0.0f, 40.0f, 20.0f));
        Assert.NotEmpty(ctx.GetBatch().Vertices);

        // No document, or no room: nothing at all.
        VGContext empty = new VGContext();
        DrawContext edc = new DrawContext(empty);
        new SvgDrawable(null).Draw(edc, new Rect(0.0f, 0.0f, 40.0f, 20.0f));
        new SvgDrawable(Document()).Draw(edc, new Rect(0.0f, 0.0f, 0.0f, 20.0f));
        new SvgDrawable(Document()).Draw(edc, new Rect(0.0f, 0.0f, 40.0f, -1.0f));
        Assert.Empty(empty.GetBatch().Vertices);
    }

    [Fact]
    public void ABakerIsAskedForAMaskOnlyWhenTheTintIsNotWhite()
    {
        SvgDrawable d = new SvgDrawable(Document());
        StubBaker baker = new StubBaker();

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx)
        {
            PictureBaker = baker,
        };

        // White draws the picture as authored, so the bake is not a mask.
        d.DrawTinted(dc, new Rect(0.0f, 0.0f, 40.0f, 20.0f), Color.White);
        Assert.Equal(1, baker.Asked);
        Assert.False(baker.LastMask);

        // A tint recolours it whole, which needs a mask bake of its own.
        d.DrawTinted(dc, new Rect(0.0f, 0.0f, 40.0f, 20.0f), Color.Red);
        Assert.Equal(2, baker.Asked);
        Assert.True(baker.LastMask);

        // The size asked for is in device pixels, so the context's scale is applied. DeviceScale
        // is read FROM the VG transform rather than set, so the transform is what changes here.
        VGContext twice = new VGContext();
        twice.SetTransform(Float4x4.Scale(new Float3(2.0f, 2.0f, 1.0f)));
        DrawContext scaled = new DrawContext(twice)
        {
            PictureBaker = baker,
        };
        Assert.Equal(2.0f, scaled.DeviceScale);
        d.DrawTinted(scaled, new Rect(0.0f, 0.0f, 40.0f, 20.0f), Color.White);
        Assert.Equal(80u, baker.LastWidth);
    }

    [Fact]
    public void APictureTooLargeForAnAtlasIsNeverAskedFor()
    {
        SvgDrawable d = new SvgDrawable(Document());
        StubBaker baker = new StubBaker();

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx)
        {
            PictureBaker = baker,
        };

        // Past what an atlas keeps, it goes straight to paths.
        float past = PictureRegion.LargestAtlasPicture + 1;
        d.Draw(dc, new Rect(0.0f, 0.0f, past, past));
        Assert.Equal(0, baker.Asked);
        Assert.NotEmpty(ctx.GetBatch().Vertices);

        // And a picture under a pixel is not asked for either.
        d.Draw(dc, new Rect(0.0f, 0.0f, 0.4f, 0.4f));
        Assert.Equal(0, baker.Asked);
    }

    [Fact]
    public void AFileEndingIsTheLastNamesDotAndNotADirectorys()
    {
        Assert.True(Pictures.HasFileEnding("icon.svg"));
        Assert.True(Pictures.HasFileEnding("art/icons/rose.png"));

        // A dot in a directory's name is not the file's ending.
        Assert.False(Pictures.HasFileEnding("art.v2/rose"));
        Assert.False(Pictures.HasFileEnding("art.v2\\rose"));
        Assert.False(Pictures.HasFileEnding("rose"));
        Assert.False(Pictures.HasFileEnding(string.Empty));

        // An engine's id, which says nothing of its kind.
        Assert.False(Pictures.HasFileEnding("{2f8a1c}"));
    }

    [Fact]
    public void ASourcePicksItsDrawableAndAnIdAsksForBothKinds()
    {
        // An SVG source asks only for a document.
        StubProvider svg = new StubProvider { SvgAnswer = Document() };
        Assert.IsType<SvgDrawable>(Pictures.PictureDrawable(svg, "icon.svg"));
        Assert.Equal(1, svg.SvgAsks);
        Assert.Equal(0, svg.ImageAsks);

        // A raster source asks only for an image.
        StubProvider raster = new StubProvider
        {
            ImageAnswer = new OwnedImageData(1, 1, PixelFormat.RGBA8, new byte[] { 1, 2, 3, 4 }),
        };
        Assert.IsType<ImageDrawable>(Pictures.PictureDrawable(raster, "rose.png"));
        Assert.Equal(1, raster.ImageAsks);
        Assert.Equal(0, raster.SvgAsks);

        // An id with no ending: the image is tried first, then the document, so a vector named by
        // id is still found.
        StubProvider byId = new StubProvider { SvgAnswer = Document() };
        Assert.IsType<SvgDrawable>(Pictures.PictureDrawable(byId, "{2f8a1c}"));
        Assert.Equal(1, byId.ImageAsks);
        Assert.Equal(1, byId.SvgAsks);

        // A path WITH an ending is not asked for as a document, so a provider holding neither
        // gives nothing.
        StubProvider nothing = new StubProvider();
        Assert.Null(Pictures.PictureDrawable(nothing, "rose.png"));
        Assert.Equal(1, nothing.ImageAsks);
        Assert.Equal(0, nothing.SvgAsks);
    }
}
