using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// Image widget tests: object-fit and object-position place the picture as CSS places a replaced
/// element's (fill, contain, cover, none, scale-down), sized by one axis it keeps its aspect ratio,
/// and image-color tints it.
///
/// ALL TEN CASES OF THE BEEF SUITE. [SimpleWidgetsTests] holds its OnePicture provider.
public class ImageWidgetTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new Image `w` by `h` (unsized for 0 by 0) showing `drawable` (when given).
    private static Diligent.GUI.Image NewImage(Drawable? drawable, float w, float h)
    {
        Diligent.GUI.Image image = new Diligent.GUI.Image();
        if ((w > 0.0f) || (h > 0.0f))
        {
            image.Size = new Float2(w, h);
        }

        if (drawable != null)
        {
            image.SetDrawable(drawable);
        }

        return image;
    }

    [Fact]
    public void StretchFillsTheContentBox()
    {
        OwnedImageData img = WidgetFixtures.MakeImage();
        ImageDrawable drawable = new ImageDrawable(img);
        Diligent.GUI.Image w = NewImage(drawable, 100.0f, 100.0f);
        w.Fit = ObjectFit.Fill;

        Rect r = w.DrawnBounds;
        Assert.True(Near(r.X, 0.0f));
        Assert.True(Near(r.Y, 0.0f));
        Assert.True(Near(r.Width, 100.0f));
        Assert.True(Near(r.Height, 100.0f));
    }

    [Fact]
    public void ContainPreservesAspectInsideTheBoxCentered()
    {
        // 4 by 2: an aspect of 2:1.
        OwnedImageData img = WidgetFixtures.MakeImage();
        ImageDrawable drawable = new ImageDrawable(img);
        Diligent.GUI.Image w = NewImage(drawable, 100.0f, 100.0f);

        // scale = min(100/4, 100/2) = 25, so 100 by 50.
        w.Fit = ObjectFit.Contain;

        Rect r = w.DrawnBounds;
        Assert.True(Near(r.Width, 100.0f));
        Assert.True(Near(r.Height, 50.0f));
        Assert.True(Near(r.X, 0.0f));

        // Centered vertically.
        Assert.True(Near(r.Y, 25.0f));
    }

    [Fact]
    public void CoverCoversTheBoxCenteredOverflowNegative()
    {
        OwnedImageData img = WidgetFixtures.MakeImage();
        ImageDrawable drawable = new ImageDrawable(img);
        Diligent.GUI.Image w = NewImage(drawable, 100.0f, 100.0f);

        // scale = max(25, 50) = 50, so 200 by 100.
        w.Fit = ObjectFit.Cover;

        Rect r = w.DrawnBounds;
        Assert.True(Near(r.Width, 200.0f));
        Assert.True(Near(r.Height, 100.0f));

        // Centered: it overflows horizontally.
        Assert.True(Near(r.X, -50.0f));
        Assert.True(Near(r.Y, 0.0f));
    }

    [Fact]
    public void NoneUsesItsNaturalSizeCentredOrWhereObjectPositionPutsIt()
    {
        OwnedImageData img = WidgetFixtures.MakeImage();
        ImageDrawable drawable = new ImageDrawable(img);
        Diligent.GUI.Image w = NewImage(drawable, 100.0f, 100.0f);

        // Natural, centred.
        w.Fit = ObjectFit.None;
        Rect r = w.DrawnBounds;
        Assert.True(Near(r.Width, 4.0f));
        Assert.True(Near(r.Height, 2.0f));

        // (100 - 4) / 2 and (100 - 2) / 2.
        Assert.True(Near(r.X, 48.0f));
        Assert.True(Near(r.Y, 49.0f));

        w.ObjectPositionName = "left top";
        r = w.DrawnBounds;
        Assert.True(Near(r.X, 0.0f));
        Assert.True(Near(r.Y, 0.0f));
        Assert.True(Near(r.Width, 4.0f));
        Assert.True(Near(r.Height, 2.0f));
    }

    [Fact]
    public void NoDrawableFallsBackToTheContentBoxAndDrawsNothing()
    {
        Diligent.GUI.Image w = NewImage(null, 60.0f, 40.0f);
        w.Fit = ObjectFit.Contain;

        // No intrinsic size: the box.
        Rect r = w.DrawnBounds;
        Assert.True(Near(r.Width, 60.0f));
        Assert.True(Near(r.Height, 40.0f));
        Assert.False(w.IntrinsicSize.HasValue);

        // Nothing drawn.
        Assert.Equal(0, WidgetFixtures.DrawnVertices(w));
    }

    [Fact]
    public void ObjectPositionPlacesItByKeywordPercentageOrPixelsScaleDownNeverEnlarges()
    {
        OwnedImageData img = WidgetFixtures.MakeImage();
        ImageDrawable drawable = new ImageDrawable(img);
        Diligent.GUI.Image w = NewImage(drawable, 100.0f, 100.0f);

        // 100 by 50.
        w.Fit = ObjectFit.Contain;

        w.ObjectPositionName = "bottom";
        Assert.True(Near(w.DrawnBounds.Y, 50.0f));
        Assert.True(Near(w.DrawnBounds.X, 0.0f));
        w.ObjectPositionName = "0% 25%";
        Assert.True(Near(w.DrawnBounds.Y, 12.5f));
        w.ObjectPositionName = "10px 4px";
        Assert.True(Near(w.DrawnBounds.X, 10.0f));
        Assert.True(Near(w.DrawnBounds.Y, 4.0f));

        w.ObjectPositionName = "center";

        // 4 by 2 fits: its own size.
        w.FitName = "scale-down";
        Assert.Equal(ObjectFit.ScaleDown, w.Fit);
        Assert.True(Near(w.DrawnBounds.Width, 4.0f));

        // Too small: contained.
        w.Size = new Float2(2.0f, 2.0f);
        Assert.True(Near(w.DrawnBounds.Width, 2.0f));
        Assert.True(Near(w.DrawnBounds.Height, 1.0f));
    }

    [Fact]
    public void SizedByOneAxisItKeepsItsPicturesAspectRatioOnTheOther()
    {
        // 2:1.
        OwnedImageData img = WidgetFixtures.MakeImage();
        ImageDrawable drawable = new ImageDrawable(img);
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Diligent.GUI.Image wide = NewImage(drawable, 0.0f, 0.0f);
        wide.EditLayoutStyle(s => s.Width = LayoutLength.Px(120.0f));
        root.AddChild(wide);
        Diligent.GUI.Image tall = NewImage(drawable, 0.0f, 0.0f);
        tall.EditLayoutStyle(s => s.Height = LayoutLength.Px(30.0f));
        root.AddChild(tall);
        Diligent.GUI.Image natural = NewImage(drawable, 0.0f, 0.0f);
        root.AddChild(natural);
        _ = root.UpdateLayout();
        Assert.True(Near(wide.Size.Y, 60.0f));
        Assert.True(Near(tall.Size.X, 60.0f));
        Assert.True(Near(natural.Size.X, 4.0f));
    }

    [Fact]
    public void ImageColorDrawsItTintedWhiteDrawsItAsItIs()
    {
        CountingDrawable probe = new CountingDrawable();
        Diligent.GUI.Image w = NewImage(probe, 20.0f, 20.0f);
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        w.Draw(dc);
        Assert.Equal(1, probe.Plain);
        Assert.Equal(0, probe.Tinted);
        w.ImageColor = Color.Red;
        w.Draw(dc);
        Assert.Equal(1, probe.Tinted);
        Assert.Equal(Color.Red, probe.Tint);
    }

    [Fact]
    public void SrcLoadsThroughTheGUIsResourcesWhenFirstNeededMarkupAndSheetsSetThemAll()
    {
        OnePicture resources = new OnePicture();
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        root.Context.ResourceProvider = resources;
        Diligent.GUI.Image w = new Diligent.GUI.Image
        {
            Source = "pic.png",
        };

        // Not yet in a GUI.
        Assert.Equal(0, resources.Loads);
        root.AddChild(w);
        _ = root.UpdateLayout();
        Assert.Equal(1, resources.Loads);
        Assert.True(Near(w.Size.X, 4.0f));
        _ = root.UpdateLayout();

        // Once.
        Assert.Equal(1, resources.Loads);

        Node? m = MarkupFixtures.Load(
            "<Image src=\"pic.png\" object-fit=\"cover\" object-position=\"right top\""
            + " image-color=\"#ff000080\"/>");

        Assert.NotNull(m);
        Diligent.GUI.Image? img = m as Diligent.GUI.Image;
        Assert.NotNull(img);
        Assert.Equal("pic.png", img.Source);
        Assert.Equal(ObjectFit.Cover, img.Fit);
        Assert.Equal("100% 0%", img.ObjectPositionName);
        Assert.True(Near(img.ImageColor.A, 128.0f / 255.0f));
    }

    /// A host's pictures load in their own time (a texture a game names, still loading): an image
    /// that got nothing asks again as it is laid out next, and shows the picture once there is one.
    [Fact]
    public void APictureNotThereYetIsAskedForAgainUntilItComes()
    {
        OnePicture resources = new OnePicture();
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        root.Context.ResourceProvider = resources;
        Diligent.GUI.Image w = new Diligent.GUI.Image
        {
            // The provider has none yet.
            Source = "later.png",
        };

        root.AddChild(w);
        _ = root.UpdateLayout();
        int first = resources.Loads;
        Assert.True(first >= 1);
        Assert.True(Near(w.Size.X, 0.0f));

        // As the host does when a picture arrives.
        w.RequestLayout();
        _ = root.UpdateLayout();
        Assert.True(resources.Loads > first, "asked again");
        w.Source = "pic.png";
        _ = root.UpdateLayout();
        Assert.True(Near(w.Size.X, 4.0f));
        int loaded = resources.Loads;
        w.RequestLayout();
        _ = root.UpdateLayout();
        Assert.True(resources.Loads == loaded, "once it has it, never again");

        // A box its style sizes (a HUD's portrait) takes the picture as the host lays out again
        // when it arrives, though its size does not change.
        Diligent.GUI.Image boxed = new Diligent.GUI.Image();
        boxed.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(72.0f);
            s.Height = LayoutLength.Px(72.0f);
        });

        boxed.Source = "later.png";
        root.AddChild(boxed);
        _ = root.UpdateLayout();
        Assert.Null(boxed.Drawable);
        resources.LateReady = true;

        // The host, as a texture arrives.
        root.RequestLayoutTree();
        _ = root.UpdateLayout();
        Assert.NotNull(boxed.Drawable);
        Assert.True(boxed.NeedsRedraw, "drawn again with it");
    }
}
