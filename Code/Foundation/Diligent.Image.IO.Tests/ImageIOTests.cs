using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Image.DDS;
using Diligent.Imaging;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Image.IO.Tests;

/// Decoding, against real encoded bytes.
public unsafe class ImageIOTests
{
    [Fact]
    public void APngDecodesToRgbaWithItsPixels()
    {
        Imaging.Image image = new Imaging.Image();
        Assert.True(ImageIO.LoadImageFromMemory(Fixtures.Rgba2x2Png, image).IsOk);

        Assert.Equal(2u, image.Width);
        Assert.Equal(2u, image.Height);

        // Always four channels, whatever the file had.
        Assert.Equal(PixelFormat.RGBA8, image.Format);

        // An ordinary image carries sRGB encoded colour.
        Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace);

        Assert.Equal(new Color32(255, 0, 0, 255), image.GetPixel(0, 0));
        Assert.Equal(new Color32(0, 255, 0, 255), image.GetPixel(1, 0));
        Assert.Equal(new Color32(0, 0, 255, 255), image.GetPixel(0, 1));

        // And the alpha survived.
        Assert.Equal(new Color32(255, 255, 255, 128), image.GetPixel(1, 1));
    }

    /// A single channel source is expanded to RGBA rather than left narrow, so a caller never has
    /// to branch on what the file happened to contain.
    [Fact]
    public void AGreyscaleSourceStillDecodesToRgba()
    {
        Imaging.Image image = new Imaging.Image();
        Assert.True(ImageIO.LoadImageFromMemory(Fixtures.Gray16_2x1Png, image).IsOk);

        Assert.Equal(PixelFormat.RGBA8, image.Format);
        Assert.Equal(2u, image.Width);
        Assert.Equal(1u, image.Height);

        // 0x1234 taken down to eight bits is 0x12, and the grey is copied across RGB.
        Color32 first = image.GetPixel(0, 0);
        Assert.Equal(first.G, first.R);
        Assert.Equal(first.B, first.G);
        Assert.Equal(255, first.A);
        Assert.Equal(0x12, first.R);
    }

    /// The sixteen bit path keeps FULL precision, which is what a heightmap needs: taken to eight
    /// bits, 256 height steps across a terrain read as terracing.
    [Fact]
    public void TheSixteenBitPathKeepsItsPrecision()
    {
        Imaging.Image image = new Imaging.Image();
        Assert.True(ImageIO.LoadImage16FromMemory(Fixtures.Gray16_2x1Png, image).IsOk);

        Assert.Equal(PixelFormat.R16, image.Format);
        Assert.Equal(2u, image.Width);
        Assert.Equal(1u, image.Height);

        // Two pixels at two bytes each.
        Assert.Equal(4, image.DataSize);

        // Heights are data, so no colour curve is implied.
        Assert.Equal(ImageColorSpace.Linear, image.ColorSpace);

        ReadOnlySpan<ushort> values = MemoryMarshal.Cast<byte, ushort>(image.PixelData);
        Assert.Equal(0x1234, values[0]);
        Assert.Equal(0xABCD, values[1]);

        // And the ordinary path would have lost it, which is why this path exists.
        Imaging.Image narrow = new Imaging.Image();
        Assert.True(ImageIO.LoadImageFromMemory(Fixtures.Gray16_2x1Png, narrow).IsOk);
        Assert.Equal(0x12, narrow.GetPixel(0, 0).R);
    }

    [Fact]
    public void MalformedBytesFailRatherThanDecodeGarbage()
    {
        Imaging.Image image = new Imaging.Image();
        byte[] rubbish = [1, 2, 3, 4, 5, 6, 7, 8];

        Assert.False(ImageIO.LoadImageFromMemory(rubbish, image).IsOk);
        Assert.False(ImageIO.LoadImage16FromMemory(rubbish, image).IsOk);

        // And stb says why, which is worth surfacing: an unknown format and a corrupt file are the
        // same error code and very different problems.
        Assert.NotEqual(string.Empty, ImageIO.LastFailureReason());
    }

    /// An empty buffer is rejected before stb sees it, rather than being handed a null pointer
    /// with a zero length.
    [Fact]
    public void AnEmptyBufferIsRejected()
    {
        Imaging.Image image = new Imaging.Image();
        Assert.False(ImageIO.LoadImageFromMemory(default, image).IsOk);
        Assert.False(ImageIO.LoadImage16FromMemory(default, image).IsOk);
    }

    /// A file that is not there fails cleanly rather than trapping.
    [Fact]
    public void AMissingFileFails()
    {
        Imaging.Image image = new Imaging.Image();
        Assert.False(ImageIO.LoadImage("./no_such_image_file.png", image).IsOk);
        Assert.False(ImageIO.LoadImage16("./no_such_image_file.png", image).IsOk);
    }

    /// A file's header says its size, channels and depth without decoding it, though every load
    /// widens it to RGBA: a grey PNG is one channel; a 16-bit one says so; a missing file says
    /// nothing.
    [Fact]
    public void AFilesHeaderSaysItsSizeChannelsAndDepth()
    {
        string grey = "scratch_imageio_info.png";
        string deep = "scratch_imageio_info16.png";
        try
        {
            byte[] values = [0, 40, 80, 120, 160, 200];
            Imaging.Image source = new Imaging.Image(3, 2, PixelFormat.R8, values);
            Assert.True(ImageIO.SaveImage(source, grey, ImageFileFormat.PNG).IsOk);
            Assert.True(ImageIO.ReadImageFileInfo(grey, out ImageFileInfo info));
            Assert.Equal(3u, info.Width);
            Assert.Equal(2u, info.Height);

            // As stored.
            Assert.Equal(1u, info.Channels);
            Assert.False(info.SixteenBit);
            Assert.False(info.Hdr);

            Assert.True(WriteFile(deep, Fixtures.Gray16_2x1Png).IsOk);
            Assert.True(ImageIO.ReadImageFileInfo(deep, out ImageFileInfo deepInfo));
            Assert.Equal(2u, deepInfo.Width);
            Assert.Equal(1u, deepInfo.Height);
            Assert.Equal(1u, deepInfo.Channels);
            Assert.True(deepInfo.SixteenBit);
            Assert.False(deepInfo.Hdr);

            Assert.False(ImageIO.ReadImageFileInfo("scratch_imageio_info_missing.png", out _));
        }
        finally
        {
            _ = DeleteFile(grey);
            _ = DeleteFile(deep);
        }
    }

    /// The round trip: an image written out and read back is the image that went in.
    ///
    /// PNG is lossless, so this is an equality check rather than an approximation, and it is the
    /// test that actually proves the writer is wired to the reader.
    [Fact]
    public void APngRoundTripsThroughDisk()
    {
        string path = "scratch_imageio_roundtrip.png";
        try
        {
            Imaging.Image source = new Imaging.Image(4, 3, PixelFormat.RGBA8);
            for (uint y = 0; y < 3; y++)
            {
                for (uint x = 0; x < 4; x++)
                {
                    source.SetPixel(x, y, new Color32((byte)(x * 60), (byte)(y * 80), 200,
                        (byte)(255 - (x * 10))));
                }
            }

            Assert.True(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);

            Imaging.Image loaded = new Imaging.Image();
            Assert.True(ImageIO.LoadImage(path, loaded).IsOk);

            Assert.Equal(4u, loaded.Width);
            Assert.Equal(3u, loaded.Height);
            Assert.Equal(PixelFormat.RGBA8, loaded.Format);
            for (uint y = 0; y < 3; y++)
            {
                for (uint x = 0; x < 4; x++)
                {
                    Assert.True(loaded.GetPixel(x, y) == source.GetPixel(x, y),
                        string.Create(CultureInfo.InvariantCulture,
                            $"pixel {x},{y} changed across the round trip"));
                }
            }
        }
        finally
        {
            _ = DeleteFile(path);
        }
    }

    /// Rows come back in the same ORDER, which a vertical flip on write would break while leaving
    /// every other assertion above intact.
    [Fact]
    public void TheRowOrderSurvivesTheRoundTrip()
    {
        string path = "scratch_imageio_rows.png";
        try
        {
            Imaging.Image source = new Imaging.Image(1, 3, PixelFormat.RGBA8);
            source.SetPixel(0, 0, new Color32(10, 0, 0, 255));
            source.SetPixel(0, 1, new Color32(20, 0, 0, 255));
            source.SetPixel(0, 2, new Color32(30, 0, 0, 255));

            Assert.True(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);

            Imaging.Image loaded = new Imaging.Image();
            Assert.True(ImageIO.LoadImage(path, loaded).IsOk);

            // The top row is still the top row.
            Assert.Equal(10, loaded.GetPixel(0, 0).R);
            Assert.Equal(30, loaded.GetPixel(0, 2).R);
        }
        finally
        {
            _ = DeleteFile(path);
        }
    }

    /// Every writable format is actually written, and comes back as an image.
    [Fact]
    public void EveryWritableFormatProducesAReadableFile()
    {
        Imaging.Image source = new Imaging.Image(4, 4, PixelFormat.RGB8);
        source.FillColor(new Color32(200, 100, 50, 255));

        ImageFileFormat[] formats =
            [ImageFileFormat.PNG, ImageFileFormat.BMP, ImageFileFormat.JPG];
        foreach (ImageFileFormat format in formats)
        {
            string path = string.Create(CultureInfo.InvariantCulture,
                $"scratch_imageio_{format}.img");
            try
            {
                Assert.True(ImageIO.SaveImage(source, path, format).IsOk,
                    string.Create(CultureInfo.InvariantCulture, $"writing {format}"));

                Imaging.Image loaded = new Imaging.Image();
                Assert.True(ImageIO.LoadImage(path, loaded).IsOk,
                    string.Create(CultureInfo.InvariantCulture, $"reading {format} back"));
                Assert.Equal(4u, loaded.Width);
                Assert.Equal(4u, loaded.Height);

                // JPEG is lossy, so the colour is only approximately what went in.
                Color32 pixel = loaded.GetPixel(1, 1);
                Assert.True(int.Abs(pixel.R - 200) < 12, string.Create(
                    CultureInfo.InvariantCulture, $"{format} red came back {pixel.R}"));
                Assert.True(int.Abs(pixel.B - 50) < 12, string.Create(
                    CultureInfo.InvariantCulture, $"{format} blue came back {pixel.B}"));
            }
            finally
            {
                _ = DeleteFile(path);
            }
        }
    }

    /// A BGR ordered image is CONVERTED before writing rather than refused, since stb writes bytes
    /// in the order it is handed them and would otherwise swap red and blue.
    [Fact]
    public void ABgrImageIsConvertedRatherThanWrittenBackwards()
    {
        string path = "scratch_imageio_bgra.png";
        try
        {
            Imaging.Image source = new Imaging.Image(2, 2, PixelFormat.BGRA8);

            // Red, stored blue first.
            source.FillColor(new Color32(255, 0, 0, 255));

            Assert.True(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);

            Imaging.Image loaded = new Imaging.Image();
            Assert.True(ImageIO.LoadImage(path, loaded).IsOk);

            // Still red, not blue with the channels swapped.
            Assert.Equal(new Color32(255, 0, 0, 255), loaded.GetPixel(0, 0));
        }
        finally
        {
            _ = DeleteFile(path);
        }
    }

    /// A format with no eight bit meaning is refused rather than written as bytes: the conversion
    /// is a look, and choosing it is the caller's decision.
    [Fact]
    public void AFloatImageIsRefusedRatherThanMangled()
    {
        string path = "scratch_imageio_float.png";

        // Cleaned up either side: the assertion below is that the file is ABSENT, and a stray file
        // from any earlier run would fail it for the wrong reason forever.
        _ = DeleteFile(path);
        try
        {
            Imaging.Image source = new Imaging.Image(2, 2, PixelFormat.RGBA32F);
            Assert.False(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);

            // And nothing was written.
            Assert.False(FileExists(path));
        }
        finally
        {
            _ = DeleteFile(path);
        }
    }

    /// An empty image is refused, since there is nothing to write.
    [Fact]
    public void AnEmptyImageIsRefused()
    {
        string path = "scratch_imageio_empty.png";
        try
        {
            Imaging.Image source = new Imaging.Image();
            Assert.False(ImageIO.SaveImage(source, path, ImageFileFormat.PNG).IsOk);
            Assert.False(FileExists(path));
        }
        finally
        {
            _ = DeleteFile(path);
        }
    }

    /// A path that cannot be written fails rather than reporting success.
    [Fact]
    public void AnUnwritablePathFails()
    {
        Imaging.Image source = new Imaging.Image(2, 2, PixelFormat.RGBA8);
        Assert.False(ImageIO
            .SaveImage(source, "./no_such_dir_here/out.png", ImageFileFormat.PNG).IsOk);
    }

    /// Loading into an image that already holds something REPLACES it, so a reused image does not
    /// keep the previous contents behind the new ones.
    [Fact]
    public void LoadingReplacesWhateverWasThere()
    {
        Imaging.Image image = new Imaging.Image(64, 64, PixelFormat.RGB8);
        image.FillColor(Color32.Red);
        ulong id = image.InstanceId;

        Assert.True(ImageIO.LoadImageFromMemory(Fixtures.Rgba2x2Png, image).IsOk);

        // Resized to the decoded image, and reformatted.
        Assert.Equal(2u, image.Width);
        Assert.Equal(PixelFormat.RGBA8, image.Format);
        Assert.Equal(16, image.DataSize);

        // In place, so a cache keyed on it still finds it.
        Assert.Equal(id, image.InstanceId);
    }

    /// A DDS reaches the generic loader as its DECODED level nought, so every image consumer reads
    /// one without knowing it did. The magic is what says so, never the extension.
    [Fact]
    public void ADdsLoadsThroughTheGenericLoaderAsItsDecodedLevelNought()
    {
        DdsImage source = new DdsImage
        {
            Width = 1,
            Height = 1,
            Format = DdsFormat.RGBA8Srgb,
            ColorSpaceKnown = true,
        };
        source.Data.Add(9);
        source.Data.Add(8);
        source.Data.Add(7);
        source.Data.Add(255);

        List<byte> file = [];
        Assert.True(Dds.WriteDds(source, file).IsOk);

        Imaging.Image image = new Imaging.Image();
        Assert.True(ImageIO.LoadImageFromMemory(CollectionsMarshal.AsSpan(file), image).IsOk);
        Assert.Equal(PixelFormat.RGBA8, image.Format);
        Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace);
        Color32 p = image.GetPixel(0, 0);
        Assert.Equal(9, p.R);
        Assert.Equal(8, p.G);
        Assert.Equal(7, p.B);

        // And from a path, where the sniff reads the magic and then the file.
        string path = "scratch_image_io_probe.dds";
        try
        {
            Assert.True(WriteFile(path, CollectionsMarshal.AsSpan(file)).IsOk);

            Imaging.Image fromPath = new Imaging.Image();
            Assert.True(ImageIO.LoadImage(path, fromPath).IsOk);
            Assert.Equal(9, fromPath.GetPixel(0, 0).R);
        }
        finally
        {
            _ = DeleteFile(path);
        }

        // A file that is not a DDS still goes to stb, extension or not.
        Imaging.Image png = new Imaging.Image();
        Assert.True(ImageIO.LoadImageFromMemory(Fixtures.Rgba2x2Png, png).IsOk);
        Assert.Equal(2u, png.Width);
    }
}
