namespace Diligent.Editor.App.Tests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.GUI;
using Diligent.Image.IO;
using Xunit;

/// The image pages' picture (ImageInspectView): it fits its view, centred, until zoomed or
/// panned; the wheel zooms about the pointer, a drag pans, Fit and 1:1; a picture of another size
/// fits again; a pixel read and said; a channel shown on its own, the picture's pixels untouched;
/// a new picture a new image, so the renderer draws it. The import window's preview of a picture
/// file (ImageFilePreview) shows it with the facts its header gives.
public class ImageInspectViewTests
{
    [Fact]
    public void ItFitsItsViewCentredUntilZoomedOrPanned()
    {
        Bed bed = new Bed();
        ImageInspectView view = bed.View;
        Assert.True(view.Fitting);

        // 40 wide in 400.
        Assert.True(Near(view.Zoom, 10.0f));
        Assert.True(Near(view.Origin.X, 0.0f));

        // 200 high, centred in 400.
        Assert.True(Near(view.Origin.Y, 100.0f));

        // The wheel zooms about the point under it: the pixel there stays there.
        Assert.True(view.PixelAt(new Float2(55.0f, 125.0f), out int x, out int y));
        Assert.Equal(5, x);
        Assert.Equal(2, y);
        view.WheelAt(new Float2(55.0f, 125.0f), 2.0f);
        Assert.False(view.Fitting);
        Assert.True(Near(view.Zoom, 10.0f * 1.25f * 1.25f));
        Assert.True(view.PixelAt(new Float2(55.0f, 125.0f), out int x2, out int y2));
        Assert.Equal(5, x2);
        Assert.Equal(2, y2);

        // A drag pans; Fit puts it back; 1:1 is one pixel to one, about the middle.
        Float2 before = view.Origin;
        view.DragBy(new Float2(10.0f, 10.0f), new Float2(40.0f, 0.0f));
        Assert.True(Near(view.Origin.X, before.X + 30.0f));
        Assert.True(Near(view.Origin.Y, before.Y - 10.0f));

        view.Fit();
        Assert.True(view.Fitting);
        Assert.True(Near(view.Zoom, 10.0f));

        view.ActualSize();
        Assert.True(Near(view.Zoom, 1.0f));
        Assert.True(Near(view.Origin.X, 180.0f));

        // Off the picture.
        Assert.False(view.PixelAt(new Float2(10.0f, 10.0f), out _, out _));

        // A picture of another size fits again.
        view.SetImage(new Diligent.Image.Image(8, 8, Diligent.Image.PixelFormat.RGBA8));
        Assert.True(view.Fitting);
        Assert.True(Near(view.Zoom, 50.0f));
    }

    [Fact]
    public void APixelReadAndSaidAChannelShownOnItsOwn()
    {
        Bed bed = new Bed();
        ImageInspectView view = bed.View;
        Assert.True(view.ValueAt(5, 2, out ImagePixel pixel));
        Assert.Equal(255, pixel.R);
        Assert.Equal(128, pixel.G);
        Assert.Equal(0, pixel.B);
        Assert.Equal(64, pixel.A);
        Assert.False(view.ValueAt(40, 0, out _));

        StringBuilder said = new StringBuilder();
        ImagePreview.DescribePixel(5, 2, pixel, said);
        Assert.Equal("x 5  y 2  ·  R 255 G 128 B 0 A 64", said.ToString());

        StringBuilder none = new StringBuilder();
        ImagePreview.DescribePixel(-1, -1, null, none);
        Assert.Equal(0, none.Length);

        // A channel is the picture's own pixels, untouched; what is drawn is the channel as grey.
        view.SetChannel(ImageChannel.Green);
        Assert.Equal(ImageChannel.Green, view.Channel);
        Assert.True(view.ValueAt(5, 2, out pixel));
        Assert.Equal(128, pixel.G);
        Assert.Equal(255, pixel.R);
    }

    /// A new picture of the same size is a new image, so the renderer draws it and not the last
    /// one's texture (its cache keys on the image's identity): a font rebaked at the same size.
    [Fact]
    public void ANewPictureOfTheSameSizeIsANewImage()
    {
        Bed bed = new Bed();
        ImageInspectView view = bed.View;
        ulong first = view.Pixels!.InstanceId;
        view.SetImage(Picture());
        Assert.NotEqual(first, view.Pixels!.InstanceId);

        // The same size: kept as it was.
        Assert.True(view.Fitting);
    }

    /// The import window's preview of a picture file: read off the main thread, saying so, then
    /// shown with its size, its channels as the file stores them and, when it has alpha, whether
    /// that is used; one gone before its read comes back is dropped; a file that does not decode
    /// shows why, and no facts.
    [Fact]
    public void APictureFileIsReadOffTheMainThreadThenShownWithItsFacts()
    {
        const string Path = "scratch_image_file_preview.png";
        const string Grey = "scratch_image_file_preview_grey.png";
        try
        {
            Diligent.Image.Image picture = Picture();
            Assert.True(ImageIO.SaveImage(picture, Path, ImageFileFormat.PNG).IsOk);

            TaskPool tasks = new TaskPool(1);

            ImageFilePreview preview = new ImageFilePreview(Path, tasks);
            int changed = 0;
            preview.SetOnChanged(() => changed++);

            // Reading: no picture and no facts until the read is handed back.
            Assert.False(preview.Picture.View.HasImage);
            Assert.Empty(preview.Facts);
            tasks.Finish();
            Assert.Equal(1, changed);
            Assert.True(preview.Picture.View.HasImage);

            IReadOnlyList<string> facts = preview.Facts;
            Assert.Equal(3, facts.Count);
            Assert.Equal("40 × 20", facts[0]);
            Assert.Equal("RGBA, 8-bit", facts[1]);
            Assert.Equal("Uses alpha", facts[2]);

            // A preview that stopped reading before its read came back: the result is dropped.
            ImageFilePreview gone = new ImageFilePreview(Path, tasks);
            gone.StopReading();
            Assert.False(gone.Picture.View.HasImage);
            tasks.Finish();
            Assert.Equal(0, tasks.InFlight);
            Assert.False(gone.Picture.View.HasImage);

            // One grey channel: no alpha to speak of.
            byte[] values = [0, 80, 160, 240];
            Diligent.Image.Image narrow = new Diligent.Image.Image(2, 2, Diligent.Image.PixelFormat.R8, values);
            Assert.True(ImageIO.SaveImage(narrow, Grey, ImageFileFormat.PNG).IsOk);

            ImageFilePreview small = new ImageFilePreview(Grey, tasks);
            tasks.Finish();
            Assert.True(small.Picture.View.HasImage);
            Assert.Equal(2, small.Facts.Count);
            Assert.Equal("2 × 2", small.Facts[0]);
            Assert.Equal("Grey, 8-bit", small.Facts[1]);

            ImageFilePreview missing =
                new ImageFilePreview("scratch_image_file_preview_missing.png", tasks);
            tasks.Finish();
            Assert.False(missing.Picture.View.HasImage);
            Assert.Empty(missing.Facts);
            Assert.NotNull(missing.View);
        }
        finally
        {
            _ = FileSystem.DeleteFile(Path);
            _ = FileSystem.DeleteFile(Grey);
        }
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    /// A 40x20 picture: every pixel (10, 20, 30, 200) but (5, 2), which is (255, 128, 0, 64).
    private static Diligent.Image.Image Picture()
    {
        Diligent.Image.Image picture = new Diligent.Image.Image(40, 20, Diligent.Image.PixelFormat.RGBA8);
        Span<byte> data = picture.PixelData;
        for (int i = 0; i < data.Length; i += 4)
        {
            data[i] = 10;
            data[i + 1] = 20;
            data[i + 2] = 30;
            data[i + 3] = 200;
        }

        int at = (((2 * 40) + 5) * 4);
        data[at] = 255;
        data[at + 1] = 128;
        data[at + 2] = 0;
        data[at + 3] = 64;
        return picture;
    }

    /// The view at 400x400 in a root.
    private sealed class Bed
    {
        internal Bed()
        {
            Root = GuiFixtures.NewScene(800.0f, 600.0f);
            Root.EditLayoutStyle(s => s.AlignItems = Align.Start);

            View = new ImageInspectView();
            View.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(400.0f);
                s.Height = LayoutLength.Px(400.0f);
            });

            Root.AddChild(View);
            View.SetImage(Picture());
            Root.UpdateLayout();
        }

        internal SceneRoot Root { get; }

        internal ImageInspectView View { get; }
    }
}
