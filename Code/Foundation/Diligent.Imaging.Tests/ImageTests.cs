using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.Imaging.Tests;

/// The CPU side image: formats, pixel access, and the manipulation the tools rely on.
public class ImageTests
{
    [Fact]
    public void EveryFormatReportsItsSizeAndChannels()
    {
        Assert.Equal(1u, PixelFormats.BytesPerPixel(PixelFormat.R8));
        Assert.Equal(2u, PixelFormats.BytesPerPixel(PixelFormat.RG8));
        Assert.Equal(3u, PixelFormats.BytesPerPixel(PixelFormat.RGB8));
        Assert.Equal(3u, PixelFormats.BytesPerPixel(PixelFormat.BGR8));
        Assert.Equal(4u, PixelFormats.BytesPerPixel(PixelFormat.RGBA8));
        Assert.Equal(4u, PixelFormats.BytesPerPixel(PixelFormat.BGRA8));
        Assert.Equal(2u, PixelFormats.BytesPerPixel(PixelFormat.R16));
        Assert.Equal(16u, PixelFormats.BytesPerPixel(PixelFormat.RGBA32F));

        Assert.Equal(1u, PixelFormats.ChannelCount(PixelFormat.R8));
        Assert.Equal(2u, PixelFormats.ChannelCount(PixelFormat.RG16F));
        Assert.Equal(3u, PixelFormats.ChannelCount(PixelFormat.BGR8));
        Assert.Equal(4u, PixelFormats.ChannelCount(PixelFormat.RGBA32F));

        Assert.True(PixelFormats.HasAlpha(PixelFormat.RGBA8));
        Assert.True(PixelFormats.HasAlpha(PixelFormat.BGRA8));
        Assert.False(PixelFormats.HasAlpha(PixelFormat.RGB8));
        Assert.False(PixelFormats.HasAlpha(PixelFormat.R16));
    }

    /// Bytes per pixel and channel count agree with each other for every 8 bit format: a three
    /// channel byte format is three bytes.
    [Fact]
    public void SizeAndChannelCountAgreeForByteFormats()
    {
        PixelFormat[] byteFormats =
        [
            PixelFormat.R8, PixelFormat.RG8, PixelFormat.RGB8, PixelFormat.RGBA8,
            PixelFormat.BGR8, PixelFormat.BGRA8,
        ];

        foreach (PixelFormat format in byteFormats)
        {
            Assert.Equal(PixelFormats.ChannelCount(format), PixelFormats.BytesPerPixel(format));
        }
    }

    /// What the Beef got from its compiler. Its switch was exhaustive with no default arm, so a
    /// format added without being sized broke the build. A C# switch expression always needs a
    /// final arm, which here throws, so this sweep is what fails instead.
    [Fact]
    public void EveryDeclaredFormatIsSizedAndCounted()
    {
        PixelFormat[] declared = Enum.GetValues<PixelFormat>();
        Assert.Equal(15, declared.Length);

        foreach (PixelFormat format in declared)
        {
            Assert.True(PixelFormats.BytesPerPixel(format) > 0,
                string.Create(CultureInfo.InvariantCulture, $"{format} has no size"));

            uint channels = PixelFormats.ChannelCount(format);
            Assert.True(channels is >= 1 and <= 4,
                string.Create(CultureInfo.InvariantCulture, $"{format} has {channels} channels"));
        }

        // And an undeclared value is refused rather than given a plausible size.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PixelFormats.BytesPerPixel((PixelFormat)99));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PixelFormats.ChannelCount((PixelFormat)99));
    }

    [Fact]
    public void ANewImageIsSizedAndCleared()
    {
        Image image = new Image(4, 3, PixelFormat.RGBA8);
        Assert.Equal(4u, image.Width);
        Assert.Equal(3u, image.Height);
        Assert.Equal(PixelFormat.RGBA8, image.Format);
        Assert.Equal(12u, image.PixelCount);
        Assert.Equal(48, image.DataSize);
        Assert.Equal(48, image.PixelData.Length);
        Assert.True(image.HasAlpha);
        Assert.Equal(4, image.ChannelCount);

        // Alpha bearing, so cleared means transparent rather than opaque black.
        Assert.Equal(Color32.Transparent, image.GetPixel(0, 0));
    }

    [Fact]
    public void PixelsRoundTripThroughEveryByteFormat()
    {
        Color32 colour = new Color32(10, 20, 30, 40);
        PixelFormat[] formats =
            [PixelFormat.RGB8, PixelFormat.RGBA8, PixelFormat.BGR8, PixelFormat.BGRA8];

        foreach (PixelFormat format in formats)
        {
            Image image = new Image(2, 2, format);
            image.SetPixel(1, 1, colour);
            Color32 read = image.GetPixel(1, 1);

            Assert.Equal(colour.R, read.R);
            Assert.Equal(colour.G, read.G);
            Assert.Equal(colour.B, read.B);

            // A format without alpha reads back opaque, which is the honest answer.
            byte expectedAlpha = PixelFormats.HasAlpha(format) ? colour.A : (byte)255;
            Assert.Equal(expectedAlpha, read.A);

            // And it did not smear into the neighbours.
            Assert.NotEqual(colour, image.GetPixel(0, 0));
        }
    }

    /// A single channel format keeps the AVERAGE of the colour channels, so a grey written through
    /// a colour reads back as the grey it looked like.
    [Fact]
    public void ASingleChannelFormatStoresTheAverage()
    {
        Image image = new Image(1, 1, PixelFormat.R8);
        image.SetPixel(0, 0, new Color32(30, 60, 90, 255));

        Color32 read = image.GetPixel(0, 0);
        Assert.Equal(60, read.R);
        Assert.Equal(read.R, read.G);
        Assert.Equal(read.G, read.B);
        Assert.Equal(255, read.A);
    }

    /// Out of bounds access is ordinary, not exceptional: a sampler asks about pixels outside the
    /// image all the time.
    [Fact]
    public void OutOfBoundsAccessIsHarmless()
    {
        Image image = new Image(2, 2, PixelFormat.RGBA8);
        image.FillColor(Color32.White);

        Assert.Equal(Color32.Black, image.GetPixel(2, 0));
        Assert.Equal(Color32.Black, image.GetPixel(0, 2));
        Assert.Equal(Color32.Black, image.GetPixel(1000, 1000));

        image.SetPixel(5, 5, Color32.Red);
        image.SetPixel(0, 99, Color32.Red);
        Assert.Equal(Color32.White, image.GetPixel(0, 0));
    }

    [Fact]
    public void ClearDependsOnWhetherTheFormatHasAlpha()
    {
        Image withAlpha = new Image(2, 2, PixelFormat.RGBA8);
        withAlpha.FillColor(Color32.Red);
        withAlpha.Clear();
        Assert.Equal(Color32.Transparent, withAlpha.GetPixel(0, 0));

        Image without = new Image(2, 2, PixelFormat.RGB8);
        without.FillColor(Color32.Red);
        without.Clear();
        Assert.Equal(Color32.Black, without.GetPixel(0, 0)); // no alpha to clear to, so zero

        without.Clear(Color32.Green);
        Assert.Equal(Color32.Green, without.GetPixel(1, 1)); // clearing to a colour fills it
    }

    /// A source shorter than the image fills what it can and clears the rest, rather than leaving
    /// whatever the buffer happened to contain.
    [Fact]
    public void ReplacingWithAShortSourceClearsTheRemainder()
    {
        Image image = new Image(2, 2, PixelFormat.RGBA8);
        image.FillColor(Color32.White);

        byte[] partial = [1, 2, 3, 4, 5, 6, 7, 8]; // two pixels of the four
        image.ReplaceData(2, 2, PixelFormat.RGBA8, partial);

        Assert.Equal(new Color32(1, 2, 3, 4), image.GetPixel(0, 0));
        Assert.Equal(new Color32(0, 0, 0, 0), image.GetPixel(0, 1));
        Assert.Equal(new Color32(0, 0, 0, 0), image.GetPixel(1, 1));
    }

    /// Replacing in place keeps the object, which is what makes a hot reload invisible to
    /// everything holding a reference.
    [Fact]
    public void ReplacingKeepsTheSameInstance()
    {
        Image image = new Image(2, 2, PixelFormat.RGBA8);
        ulong id = image.InstanceId;

        image.ReplaceData(4, 1, PixelFormat.RGB8, default);

        Assert.Equal(id, image.InstanceId); // the same object, so a cache keyed on it still hits
        Assert.Equal(4u, image.Width);
        Assert.Equal(1u, image.Height);
        Assert.Equal(PixelFormat.RGB8, image.Format);
        Assert.Equal(12, image.DataSize);
    }

    /// Every constructed image gets its own id. A GPU cache must check it rather than keying on
    /// the image itself, which would root it for as long as the cache lives.
    [Fact]
    public void EveryImageGetsItsOwnInstanceId()
    {
        Image first = new Image(1, 1, PixelFormat.RGBA8);
        Image second = new Image(1, 1, PixelFormat.RGBA8);
        ImageDataRef view = new ImageDataRef(1, 1);

        Assert.NotEqual(first.InstanceId, second.InstanceId);
        Assert.NotEqual(second.InstanceId, view.InstanceId);
        Assert.NotEqual(first.InstanceId, view.InstanceId);
    }

    [Fact]
    public void FlippingVerticallyReversesTheRows()
    {
        Image image = new Image(2, 3, PixelFormat.RGBA8);
        for (uint y = 0; y < 3; y++)
        {
            for (uint x = 0; x < 2; x++)
            {
                image.SetPixel(x, y, new Color32((byte)y, 0, 0, 255));
            }
        }

        image.FlipVertical();

        Assert.Equal(2, image.GetPixel(0, 0).R);
        Assert.Equal(1, image.GetPixel(1, 1).R); // the middle row stayed put
        Assert.Equal(0, image.GetPixel(0, 2).R);

        image.FlipVertical();
        Assert.Equal(0, image.GetPixel(0, 0).R); // flipping twice is the identity
    }

    [Fact]
    public void FlippingHorizontallyReversesTheColumns()
    {
        Image image = new Image(3, 2, PixelFormat.RGBA8);
        for (uint y = 0; y < 2; y++)
        {
            for (uint x = 0; x < 3; x++)
            {
                image.SetPixel(x, y, new Color32((byte)x, 0, 0, 255));
            }
        }

        image.FlipHorizontal();

        Assert.Equal(2, image.GetPixel(0, 0).R);
        Assert.Equal(1, image.GetPixel(1, 0).R);
        Assert.Equal(0, image.GetPixel(2, 1).R);

        image.FlipHorizontal();
        Assert.Equal(0, image.GetPixel(0, 0).R); // and back again
    }

    [Fact]
    public void ConvertingFormatKeepsTheVisibleColours()
    {
        Image source = new Image(2, 2, PixelFormat.RGBA8);
        source.SetPixel(0, 0, new Color32(255, 0, 0, 255));
        source.SetPixel(1, 0, new Color32(0, 255, 0, 255));
        source.SetPixel(0, 1, new Color32(0, 0, 255, 255));
        source.SetPixel(1, 1, new Color32(10, 20, 30, 255));

        Image converted = source.ConvertFormat(PixelFormat.BGRA8);

        Assert.Equal(PixelFormat.BGRA8, converted.Format);
        Assert.Equal(2u, converted.Width);
        for (uint y = 0; y < 2; y++)
        {
            for (uint x = 0; x < 2; x++)
            {
                Assert.Equal(source.GetPixel(x, y), converted.GetPixel(x, y));
            }
        }

        // The bytes really are in the other order underneath.
        Assert.Equal(0, converted.PixelData[0]); // blue first in BGRA
        Assert.Equal(255, converted.PixelData[2]); // red third
    }

    /// Converting to a format WITHOUT alpha drops it, which is the honest outcome rather than a
    /// silent success.
    [Fact]
    public void ConvertingToAFormatWithoutAlphaDropsIt()
    {
        Image source = new Image(1, 1, PixelFormat.RGBA8);
        source.SetPixel(0, 0, new Color32(10, 20, 30, 40));

        Image converted = source.ConvertFormat(PixelFormat.RGB8);

        Assert.Equal(new Color32(10, 20, 30, 255), converted.GetPixel(0, 0));
        Assert.False(converted.HasAlpha);
    }

    /// A float format image is zeroed like any other. It reports alpha, so a clear that routed
    /// through the colour fill would write nothing for it: a half float has no 8 bit channel
    /// meaning, and the buffer would keep whatever it started with.
    [Fact]
    public void AFloatFormatImageIsStillZeroed()
    {
        PixelFormat[] formats = [PixelFormat.RGBA32F, PixelFormat.RGBA16F, PixelFormat.R32F];

        foreach (PixelFormat format in formats)
        {
            Image image = new Image(4, 4, format);
            Assert.Equal(image.DataSize, image.PixelData.Length);
            Assert.True(image.DataSize > 0);

            // Put real bytes in first. A fresh buffer starts zeroed anyway, so clearing one proves
            // nothing; the question is whether Clear can clear data that is there.
            byte[] filled = new byte[image.DataSize];
            Array.Fill(filled, (byte)0xAB);
            image.ReplaceData(4, 4, format, filled);
            Assert.Equal(0xAB, image.PixelData[0]);

            image.Clear();
            for (int i = 0; i < image.PixelData.Length; i++)
            {
                Assert.Equal(0, image.PixelData[i]);
            }
        }
    }

    [Fact]
    public void TheCheckerboardAlternates()
    {
        Image image = Image.CreateCheckerboard(8, Color32.White, Color32.Black, 2);

        Assert.Equal(8u, image.Width);
        Assert.Equal(Color32.White, image.GetPixel(0, 0));
        Assert.Equal(Color32.Black, image.GetPixel(2, 0)); // the next check along
        Assert.Equal(Color32.Black, image.GetPixel(0, 2)); // and the next one down
        Assert.Equal(Color32.White, image.GetPixel(2, 2)); // diagonally is the same colour
        Assert.Equal(Color32.White, image.GetPixel(1, 1)); // within a check it does not change
    }

    /// A zero check size would divide by zero. Clamped, so a bad argument gives a fine
    /// checkerboard rather than a crash.
    [Fact]
    public void AZeroCheckSizeIsClamped()
    {
        Image image = Image.CreateCheckerboard(4, Color32.White, Color32.Black, 0);

        Assert.Equal(4u, image.Width);
        Assert.Equal(Color32.White, image.GetPixel(0, 0));
        Assert.Equal(Color32.Black, image.GetPixel(1, 0)); // every pixel alternates
    }

    /// The colours left out default to the Beef's own white on black, which a C# default argument
    /// cannot state outright.
    [Fact]
    public void TheCheckerboardsDefaultColoursAreWhiteOnBlack()
    {
        Image image = Image.CreateCheckerboard(4, checkSize: 1);

        Assert.Equal(Color32.White, image.GetPixel(0, 0));
        Assert.Equal(Color32.Black, image.GetPixel(1, 0));
    }

    [Fact]
    public void TheGradientRunsBetweenItsEnds()
    {
        Image image = Image.CreateGradient(2, 5, Color32.Black, Color32.White);

        Assert.Equal(Color32.Black, image.GetPixel(0, 0)); // the top is the first colour
        Assert.True(image.GetPixel(0, 4).R >= 254); // and the bottom is the second

        // Monotonic in between, which is what makes it a gradient rather than a pattern.
        byte previous = image.GetPixel(0, 0).R;
        for (uint y = 1; y < 5; y++)
        {
            byte here = image.GetPixel(0, y).R;
            Assert.True(here >= previous,
                string.Create(CultureInfo.InvariantCulture, $"row {y} went backwards"));
            previous = here;
        }
    }

    /// A single row gradient must not divide by zero on the height minus one.
    [Fact]
    public void ASingleRowGradientIsHarmless()
    {
        Image image = Image.CreateGradient(4, 1, Color32.Black, Color32.White);

        Assert.Equal(1u, image.Height);
        Assert.Equal(Color32.Black, image.GetPixel(0, 0)); // one row is the first colour
    }

    [Fact]
    public void SolidColourFillsEveryPixel()
    {
        Image image = Image.CreateSolidColor(3, 3, new Color32(1, 2, 3, 4));

        for (uint y = 0; y < 3; y++)
        {
            for (uint x = 0; x < 3; x++)
            {
                Assert.Equal(new Color32(1, 2, 3, 4), image.GetPixel(x, y));
            }
        }
    }

    /// The binary16 decoder, exact on normals, subnormals, zeros, infinities and the extremes; and
    /// its byte quantisation, clamped and never re-encoded.
    ///
    /// The Beef wrote the bit arithmetic out by hand and this calls the framework's; every class of
    /// value it named is pinned here, which is what says the two agree.
    [Fact]
    public void HalfToFloatDecodesEveryClassOfValue()
    {
        Assert.Equal(1.0f, PixelFormats.HalfToFloat(0x3C00));
        Assert.Equal(0.5f, PixelFormats.HalfToFloat(0x3800));
        Assert.Equal(-2.0f, PixelFormats.HalfToFloat(0xC000));
        Assert.True(Core.Math.Abs(PixelFormats.HalfToFloat(0x3555) - 0.333251953125f) < 1e-9f,
            "the nearest half to 1/3");
        Assert.Equal(65504.0f, PixelFormats.HalfToFloat(0x7BFF)); // the largest finite half
        Assert.Equal(6.103515625e-05f, PixelFormats.HalfToFloat(0x0400)); // the smallest normal
        Assert.Equal(5.9604644775390625e-08f,
            PixelFormats.HalfToFloat(0x0001)); // the smallest subnormal
        Assert.Equal(0.0f, PixelFormats.HalfToFloat(0x0000));

        float negativeZero = PixelFormats.HalfToFloat(0x8000);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(negativeZero));

        Assert.True(PixelFormats.HalfToFloat(0x7C00) > 3.0e38f, "+inf");
        Assert.True(PixelFormats.HalfToFloat(0xFC00) < -3.0e38f, "-inf");
        Assert.True(float.IsNaN(PixelFormats.HalfToFloat(0x7E00)));

        Assert.Equal(255, PixelFormats.HalfToUnorm8(0x3C00));
        Assert.Equal(128, PixelFormats.HalfToUnorm8(0x3800)); // 0.5 * 255 + 0.5 rounds up
        Assert.Equal(85, PixelFormats.HalfToUnorm8(0x3555)); // 1/3
        Assert.Equal(255, PixelFormats.HalfToUnorm8(0x4400)); // 4.0 clamps high
        Assert.Equal(0, PixelFormats.HalfToUnorm8(0xBC00)); // -1.0 clamps low
        Assert.Equal(0, PixelFormats.HalfToUnorm8(0x0000));
    }

    /// An RGBA16F image reads its pixels quantised, so ConvertFormat(RGBA8) is the CPU read of a
    /// display referred float target.
    [Fact]
    public void ARgba16FImageReadsItsPixelsQuantised()
    {
        ushort[] texels = [0x3C00, 0x3800, 0x0000, 0x3C00, 0x4400, 0xBC00, 0x3555, 0x3C00];
        Image half = new Image(2, 1, PixelFormat.RGBA16F,
            MemoryMarshal.AsBytes<ushort>(texels));

        Assert.Equal(255, half.GetPixel(0, 0).R);
        Assert.Equal(128, half.GetPixel(0, 0).G);
        Assert.Equal(255, half.GetPixel(1, 0).R);
        Assert.Equal(0, half.GetPixel(1, 0).G);
        Assert.Equal(85, half.GetPixel(1, 0).B);

        Image bytes = half.ConvertFormat(PixelFormat.RGBA8);
        Assert.Equal(PixelFormat.RGBA8, bytes.Format);
        Assert.Equal(8, bytes.PixelData.Length);
        Assert.Equal(85, bytes.GetPixel(1, 0).B);
        Assert.Equal(255, bytes.GetPixel(1, 0).A);
    }
}
