using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;

namespace Diligent.Imaging.Tests;

/// The atlas packer and the nine slice insets.
public class AtlasTests
{
    [Fact]
    public void NineSliceInsetsAddUp()
    {
        NineSlice none = new NineSlice();
        Assert.False(none.IsValid); // no border is not a nine slice
        Assert.Equal(0.0f, none.HorizontalBorder);

        NineSlice uniform = new NineSlice(4.0f);
        Assert.Equal(4.0f, uniform.Left);
        Assert.Equal(4.0f, uniform.Right);
        Assert.Equal(8.0f, uniform.HorizontalBorder);
        Assert.Equal(8.0f, uniform.VerticalBorder);
        Assert.True(uniform.IsValid);

        NineSlice axes = new NineSlice(3.0f, 5.0f);
        Assert.Equal(3.0f, axes.Left); // horizontal on both sides
        Assert.Equal(3.0f, axes.Right);
        Assert.Equal(5.0f, axes.Top);
        Assert.Equal(5.0f, axes.Bottom);

        NineSlice each = new NineSlice(1.0f, 2.0f, 3.0f, 4.0f);
        Assert.Equal(4.0f, each.HorizontalBorder);
        Assert.Equal(6.0f, each.VerticalBorder);

        // One border alone is still a nine slice.
        Assert.True(new NineSlice(0.0f, 0.0f, 0.0f, 1.0f).IsValid);
    }

    [Fact]
    public void AnEmptyAtlasStillBuildsSomethingBindable()
    {
        ImageAtlasBuilder builder = new ImageAtlasBuilder(64, 256, 1);
        Assert.Equal(0, builder.EntryCount);
        Assert.Null(builder.Atlas); // nothing until it is built

        Assert.True(builder.Build());

        Image? atlas = builder.Atlas;
        Assert.NotNull(atlas); // a valid one by one, not null
        Assert.Equal(1u, atlas.Width);
        Assert.Equal(Color32.Transparent, atlas.GetPixel(0, 0));
    }

    [Fact]
    public void PackedImagesGetDistinctNonOverlappingRegions()
    {
        Image a = Image.CreateSolidColor(8, 8, Color32.Red);
        Image b = Image.CreateSolidColor(16, 4, Color32.Green);
        Image c = Image.CreateSolidColor(4, 16, Color32.Blue);

        ImageAtlasBuilder builder = new ImageAtlasBuilder(64, 256, 1);
        builder.AddImage("a", a);
        builder.AddImage("b", b);
        builder.AddImage("c", c);
        Assert.Equal(3, builder.EntryCount);

        Assert.True(builder.Build());

        Image? atlas = builder.Atlas;
        Assert.NotNull(atlas);
        Assert.Equal(PixelFormat.RGBA8, atlas.Format);

        Assert.True(builder.GetRegion("a", out RectI ra));
        Assert.True(builder.GetRegion("b", out RectI rb));
        Assert.True(builder.GetRegion("c", out RectI rc));

        Assert.Equal(8, ra.Width); // the region is the image's own size
        Assert.Equal(8, ra.Height);
        Assert.Equal(16, rb.Width);
        Assert.Equal(4, rb.Height);
        Assert.Equal(4, rc.Width);
        Assert.Equal(16, rc.Height);

        List<RectI> regions = [ra, rb, rc];
        for (int i = 0; i < regions.Count; i++)
        {
            for (int j = i + 1; j < regions.Count; j++)
            {
                Assert.False(Overlaps(regions[i], regions[j]), string.Create(
                    CultureInfo.InvariantCulture, $"regions {i} and {j} overlap"));
            }
        }

        // A name that was never added.
        Assert.False(builder.GetRegion("missing", out RectI _));
    }

    /// The packed pixels really are in the atlas, at the region reported for them. A packer that
    /// reported plausible rectangles but copied nothing would pass everything above.
    [Fact]
    public void ThePackedPixelsLandAtTheirReportedRegion()
    {
        Image red = Image.CreateSolidColor(8, 8, Color32.Red);
        Image green = Image.CreateSolidColor(8, 8, Color32.Green);

        ImageAtlasBuilder builder = new ImageAtlasBuilder(64, 256, 1);
        builder.AddImage("red", red);
        builder.AddImage("green", green);
        Assert.True(builder.Build());

        Assert.True(builder.GetRegion("red", out RectI redRegion));
        Assert.True(builder.GetRegion("green", out RectI greenRegion));

        Image? atlas = builder.Atlas;
        Assert.NotNull(atlas);
        Assert.Equal(Color32.Red, atlas.GetPixel((uint)redRegion.X, (uint)redRegion.Y));

        // The far corner too, so the whole image was copied.
        Assert.Equal(Color32.Red,
            atlas.GetPixel((uint)redRegion.X + 7, (uint)redRegion.Y + 7));
        Assert.Equal(Color32.Green, atlas.GetPixel((uint)greenRegion.X, (uint)greenRegion.Y));
    }

    /// Images that do not fit across the atlas start a new shelf, which is the whole idea of shelf
    /// packing. Without the wrap they would march off the right edge and either overlap or spill.
    [Fact]
    public void ARowThatIsFullWrapsToTheNextShelf()
    {
        List<Image> images = [];
        for (int i = 0; i < 4; i++)
        {
            images.Add(Image.CreateSolidColor(16, 8, new Color32((byte)(i * 60), 0, 0, 255)));
        }

        // Four 16 wide images cannot sit side by side in 32 pixels, so the packer has to use more
        // than one row.
        ImageAtlasBuilder builder = new ImageAtlasBuilder(32, 256, 1);
        for (int i = 0; i < 4; i++)
        {
            builder.AddImage(Name(i), images[i]);
        }

        Assert.True(builder.Build());

        List<RectI> regions = [];
        for (int i = 0; i < 4; i++)
        {
            Assert.True(builder.GetRegion(Name(i), out RectI region), string.Create(
                CultureInfo.InvariantCulture, $"image{i} was packed"));
            regions.Add(region);
        }

        List<int> rows = [];
        foreach (RectI region in regions)
        {
            if (!rows.Contains(region.Y))
            {
                rows.Add(region.Y);
            }
        }

        Assert.True(rows.Count >= 2, string.Create(CultureInfo.InvariantCulture,
            $"everything landed on {rows.Count} row"));

        // And wrapping did not make anything overlap.
        for (int i = 0; i < regions.Count; i++)
        {
            for (int j = i + 1; j < regions.Count; j++)
            {
                Assert.False(Overlaps(regions[i], regions[j]), string.Create(
                    CultureInfo.InvariantCulture, $"regions {i} and {j} overlap"));
            }
        }

        // Everything is inside the atlas.
        Image? atlas = builder.Atlas;
        Assert.NotNull(atlas);
        foreach (RectI region in regions)
        {
            Assert.True(region.X + region.Width <= (int)atlas.Width, "within the width");
            Assert.True(region.Y + region.Height <= (int)atlas.Height, "and the height");
        }
    }

    /// Padding keeps a gap between packed images, so a linear sampler at the edge of one does not
    /// pick up its neighbour.
    [Fact]
    public void PaddingLeavesAGapBetweenImages()
    {
        Image a = Image.CreateSolidColor(8, 8, Color32.Red);
        Image b = Image.CreateSolidColor(8, 8, Color32.Green);

        ImageAtlasBuilder builder = new ImageAtlasBuilder(64, 256, 2);
        builder.AddImage("a", a);
        builder.AddImage("b", b);
        Assert.True(builder.Build());

        Assert.True(builder.GetRegion("a", out RectI ra));
        Assert.True(builder.GetRegion("b", out RectI rb));

        int gap = (rb.X > ra.X) ? (rb.X - (ra.X + ra.Width)) : (ra.X - (rb.X + rb.Width));
        Assert.True(gap >= 2,
            string.Create(CultureInfo.InvariantCulture, $"only {gap} pixels between them"));
    }

    /// Too much to fit, even at the largest size allowed, is a real answer rather than a silently
    /// truncated atlas.
    [Fact]
    public void MoreThanFitsFailsRatherThanTruncating()
    {
        Image big = Image.CreateSolidColor(64, 64, Color32.White);

        // A maximum of 32 cannot hold a 64 pixel image at any size it is allowed to try.
        ImageAtlasBuilder builder = new ImageAtlasBuilder(16, 32, 1);
        builder.AddImage("big", big);

        Assert.False(builder.Build()); // it said so instead of packing part of it
        Assert.Null(builder.Atlas); // and produced no atlas to mistake for a good one
    }

    /// The atlas grows to the first power of two that fits, rather than starting at the maximum.
    [Fact]
    public void TheAtlasGrowsOnlyAsFarAsItNeedsTo()
    {
        Image small = Image.CreateSolidColor(8, 8, Color32.White);

        ImageAtlasBuilder builder = new ImageAtlasBuilder(16, 512, 1);
        builder.AddImage("small", small);
        Assert.True(builder.Build());

        Image? atlas = builder.Atlas;
        Assert.NotNull(atlas);
        Assert.Equal(16u, atlas.Width);
        Assert.Equal(16u, atlas.Height);
    }

    /// A size that is not a power of two is rounded up, and zero is lifted to one rather than
    /// wrapping around.
    [Fact]
    public void SizesAreRoundedUpToPowersOfTwo()
    {
        Image image = Image.CreateSolidColor(4, 4, Color32.White);

        ImageAtlasBuilder odd = new ImageAtlasBuilder(100, 300, 1);
        odd.AddImage("a", image);
        Assert.True(odd.Build());

        Image? rounded = odd.Atlas;
        Assert.NotNull(rounded);
        Assert.Equal(128u, rounded.Width); // 100 rounded up

        // Zero is the case the wrapping arithmetic exists for.
        ImageAtlasBuilder zero = new ImageAtlasBuilder(0, 64, 1);
        zero.AddImage("a", image);
        Assert.True(zero.Build());

        Image? lifted = zero.Atlas;
        Assert.NotNull(lifted);
        Assert.True(lifted.Width >= 1,
            string.Create(CultureInfo.InvariantCulture, $"zero became {lifted.Width}"));
    }

    /// Rebuilding replaces the previous result rather than accumulating regions from it.
    [Fact]
    public void RebuildingReplacesThePreviousResult()
    {
        Image image = Image.CreateSolidColor(8, 8, Color32.White);

        ImageAtlasBuilder builder = new ImageAtlasBuilder(32, 256, 1);
        builder.AddImage("only", image);

        Assert.True(builder.Build());
        Image? first = builder.Atlas;
        Assert.NotNull(first);
        uint firstWidth = first.Width;

        Assert.True(builder.Build()); // building twice is allowed

        Image? second = builder.Atlas;
        Assert.NotNull(second);
        Assert.Equal(firstWidth, second.Width); // and gives the same answer
        Assert.True(builder.GetRegion("only", out RectI _));
    }

    /// A source in another format is SKIPPED by the copy, not garbled: converting is not the
    /// packer's decision to make. The region is still reported, so the caller can see what
    /// happened.
    [Fact]
    public void ASourceInAnotherFormatGetsARegionAndNoPixels()
    {
        Image rgb = Image.CreateSolidColor(4, 4, Color32.Red, PixelFormat.RGB8);

        ImageAtlasBuilder builder = new ImageAtlasBuilder(16, 64, 1);
        builder.AddImage("rgb", rgb);
        Assert.True(builder.Build());

        Assert.True(builder.GetRegion("rgb", out RectI region));
        Assert.Equal(4, region.Width);

        Image? atlas = builder.Atlas;
        Assert.NotNull(atlas);
        Assert.Equal(Color32.Transparent,
            atlas.GetPixel((uint)region.X, (uint)region.Y));
    }

    /// A null image is dropped rather than counted, since there is nothing to pack.
    [Fact]
    public void ANullImageIsNotAnEntry()
    {
        ImageAtlasBuilder builder = new ImageAtlasBuilder(16, 64, 1);
        builder.AddImage("nothing", null);
        Assert.Equal(0, builder.EntryCount);
    }

    private static string Name(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"image{index}");

    private static bool Overlaps(RectI a, RectI b) =>
        (a.X < b.X + b.Width) && (b.X < a.X + a.Width)
        && (a.Y < b.Y + b.Height) && (b.Y < a.Y + a.Height);
}
