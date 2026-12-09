using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The seam the GUI asks a vector picture through, and the region an atlas answers with.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef reaches this through DrawingTests, BorderImageTests and
/// SvgDrawableTests, all of which build a scene and so sit inside the module's cycle. What can be
/// checked here without one is the shape of the seam: that the size an atlas stops at is the
/// number the Beef pinned, and that a baker can be written against the interface as declared,
/// which is what every host renderer will have to do.
public class PictureBakerTests
{
    /// A baker that bakes nothing, which is the state the GUI draws paths in.
    private sealed class PendingBaker : IPictureBaker
    {
        public ulong Generation => 0;

        public PictureRegion? AtlasRegion(SVGDocument document, uint width, uint height,
            bool mask) => null;

        public ImageData? Baked(SVGDocument document, uint width, uint height) => null;
    }

    /// And one that answers at once, out of a page it keeps.
    private sealed class ReadyBaker : IPictureBaker
    {
        private readonly ImageData m_page;

        public ReadyBaker(ImageData page) => m_page = page;

        public ulong Generation => 7;

        public PictureRegion? AtlasRegion(SVGDocument document, uint width, uint height,
            bool mask) => (width > PictureRegion.LargestAtlasPicture)
                || (height > PictureRegion.LargestAtlasPicture)
            ? null
            : new PictureRegion(m_page, new Rectangle(0.0f, 0.0f, width, height));

        public ImageData? Baked(SVGDocument document, uint width, uint height) => m_page;
    }

    [Fact]
    public void TheLargestPictureAnAtlasKeepsIsTheBeefsNumber()
    {
        // A sheet's nine piece border and an icon are sized against this, so it is not free to
        // move: the Beef pinned it at 128.
        Assert.Equal(128u, PictureRegion.LargestAtlasPicture);
    }

    [Fact]
    public void ARegionCarriesThePageAndTheRectangle()
    {
        ImageData page = new ImageDataRef();
        Rectangle source = new Rectangle(4.0f, 8.0f, 16.0f, 32.0f);

        PictureRegion region = new PictureRegion(page, source);
        Assert.Same(page, region.Page);
        Assert.Equal(source, region.Source);

        // A default region borrows nothing, which is what the Beef's field initialisers gave and
        // what the GUI reads as "no page yet".
        PictureRegion empty = default;
        Assert.Null(empty.Page);
        Assert.Equal(default, empty.Source);
    }

    [Fact]
    public void ABakerThatHasNotBakedAnswersNothing()
    {
        // The state the GUI draws a picture as paths in, waiting for Generation to move.
        IPictureBaker baker = new PendingBaker();
        SVGDocument document = new SVGDocument();

        Assert.Null(baker.AtlasRegion(document, 16, 16, mask: false));
        Assert.Null(baker.Baked(document, 16, 16));
        Assert.Equal(0ul, baker.Generation);
    }

    [Fact]
    public void ABakerAnswersFromItsAtlasUntilThePictureIsTooLarge()
    {
        ImageData page = new ImageDataRef();
        IPictureBaker baker = new ReadyBaker(page);
        SVGDocument document = new SVGDocument();

        PictureRegion? small = baker.AtlasRegion(document, 64, 64, mask: false);
        Assert.NotNull(small);
        Assert.Same(page, small.Value.Page);
        Assert.Equal(new Rectangle(0.0f, 0.0f, 64.0f, 64.0f), small.Value.Source);

        // At the limit it still fits; past it the picture is baked alone instead.
        Assert.NotNull(baker.AtlasRegion(document, 128, 128, mask: false));
        Assert.Null(baker.AtlasRegion(document, 129, 64, mask: false));
        Assert.Null(baker.AtlasRegion(document, 64, 129, mask: false));

        // Baked answers whatever the size, which is the whole point of it.
        Assert.Same(page, baker.Baked(document, 1024, 1024));
        Assert.Equal(7ul, baker.Generation);
    }
}
