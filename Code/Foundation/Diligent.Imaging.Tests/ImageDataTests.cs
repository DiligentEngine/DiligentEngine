using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.Imaging.Tests;

/// The ImageData family: the abstract base every consumer takes, the plain owning buffer, and the
/// borrowed view.
public class ImageDataTests
{
    [Fact]
    public void AnOwnedImageCopiesWhatItIsGiven()
    {
        byte[] pixels = new byte[16];
        for (int i = 0; i < 16; i++)
        {
            pixels[i] = (byte)i;
        }

        OwnedImageData image = new OwnedImageData(2, 2, PixelFormat.RGBA8, pixels);
        Assert.Equal(2u, image.Width);
        Assert.Equal(2u, image.Height);
        Assert.Equal(PixelFormat.RGBA8, image.Format);
        Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace); // sRGB unless told otherwise
        Assert.Equal(16, image.PixelData.Length);
        Assert.Equal(0, image.PixelData[0]);
        Assert.Equal(4, image.PixelData[4]);

        // A copy, so writing through the source afterwards changes nothing here.
        pixels[4] = 99;
        Assert.Equal(4, image.PixelData[4]);
    }

    /// The other entry point takes the buffer itself, which is what a producer that just built one
    /// wants: no second copy of a whole image it is about to drop.
    ///
    /// A named `Adopt` where the Beef had a second constructor: an array converts implicitly to
    /// the copying constructor's span, so two constructors would have let overload resolution pick
    /// adoption, silently, for a caller who wrote what reads as a copy.
    [Fact]
    public void AnOwnedImageCanAdoptABufferOutright()
    {
        byte[] pixels = new byte[8];
        pixels[0] = 255;
        pixels[7] = 128;

        OwnedImageData image = OwnedImageData.Adopt(2, 1, PixelFormat.RGBA8, pixels);
        Assert.Equal(2u, image.Width);
        Assert.Equal(1u, image.Height);
        Assert.Equal(8, image.PixelData.Length);
        Assert.Equal(255, image.PixelData[0]);
        Assert.Equal(128, image.PixelData[7]);

        // Adopted, not copied: it is the same buffer, so a write through either is seen by both.
        Assert.True(image.PixelData.Overlaps(pixels));
        pixels[1] = 77;
        Assert.Equal(77, image.PixelData[1]);
    }

    /// And the copying constructor still copies when it is handed an array, which is the mistake
    /// the two constructors would have made.
    [Fact]
    public void TheCopyingConstructorCopiesAnArrayRatherThanAdoptingIt()
    {
        byte[] pixels = [1, 2, 3, 4];

        OwnedImageData image = new OwnedImageData(1, 1, PixelFormat.RGBA8, pixels);
        Assert.False(image.PixelData.Overlaps(pixels));

        pixels[0] = 99;
        Assert.Equal(1, image.PixelData[0]);
    }

    [Fact]
    public void AnOwnedImageCarriesSingleChannelDataToo()
    {
        OwnedImageData image = OwnedImageData.Adopt(2, 2, PixelFormat.R8, new byte[4]);
        Assert.Equal(PixelFormat.R8, image.Format);
        Assert.Equal(4, image.PixelData.Length);
        Assert.Equal(4u, image.DataSize);
    }

    /// DataSize is what the dimensions and format IMPLY, which a short buffer does not change. A
    /// consumer comparing the two is how a truncated decode gets caught.
    [Fact]
    public void DataSizeDescribesTheFormatNotTheBuffer()
    {
        OwnedImageData image = OwnedImageData.Adopt(4, 4, PixelFormat.RGBA8, new byte[3]);
        Assert.Equal(64u, image.DataSize);
        Assert.Equal(3, image.PixelData.Length); // and the buffer is still what it is
    }

    [Fact]
    public void AColorSpaceCanBeStatedAndChanged()
    {
        OwnedImageData image = new OwnedImageData(1, 1, PixelFormat.RGBA8, default,
            ImageColorSpace.Linear);
        Assert.Equal(ImageColorSpace.Linear, image.ColorSpace); // a normal map is not sRGB
        image.SetColorSpace(ImageColorSpace.Srgb);
        Assert.Equal(ImageColorSpace.Srgb, image.ColorSpace);
    }

    /// A GPU cache keys on this rather than on the image itself: keying on the image roots it for
    /// as long as the cache lives, and a hash code is not unique.
    [Fact]
    public void EveryConstructionMintsANewIdentity()
    {
        byte[] pixels = [1, 2, 3, 4];

        OwnedImageData first = new OwnedImageData(1, 1, PixelFormat.RGBA8, pixels);
        OwnedImageData second = new OwnedImageData(1, 1, PixelFormat.RGBA8, pixels);

        Assert.NotEqual(0u, first.InstanceId);
        Assert.NotEqual(first.InstanceId, second.InstanceId); // same content, different identity

        // Across the whole family, not per type: the cache holds ImageData, so two different kinds
        // must not collide either.
        ImageDataRef borrowed = new ImageDataRef(1, 1, PixelFormat.RGBA8, pixels);
        Image rich = new Image(1, 1, PixelFormat.RGBA8);
        Assert.NotEqual(first.InstanceId, borrowed.InstanceId);
        Assert.NotEqual(borrowed.InstanceId, rich.InstanceId);
    }

    [Fact]
    public void ABorrowedViewPointsAtSomeoneElsesPixels()
    {
        byte[] pixels = [10, 20, 30, 40];

        ImageDataRef view = new ImageDataRef(1, 1, PixelFormat.RGBA8, pixels);
        Assert.Equal(1u, view.Width);
        Assert.Equal(1u, view.Height);
        Assert.Equal(4, view.PixelData.Length);
        Assert.Equal(30, view.PixelData[2]);

        // Borrowed, so a change at the source is visible through the view.
        pixels[2] = 77;
        Assert.Equal(77, view.PixelData[2]);
    }

    /// A texture whose pixels live only on the GPU still has to describe itself, so a view with no
    /// data at all is a legitimate thing rather than a broken one.
    [Fact]
    public void ABorrowedViewCanHaveNoPixelsAtAll()
    {
        ImageDataRef gpuOnly = new ImageDataRef(256, 128, PixelFormat.BGRA8);
        Assert.Equal(256u, gpuOnly.Width);
        Assert.Equal(128u, gpuOnly.Height);
        Assert.Equal(PixelFormat.BGRA8, gpuOnly.Format);
        Assert.Equal(0, gpuOnly.PixelData.Length);
        Assert.True(gpuOnly.PixelData.IsEmpty);

        ImageDataRef empty = new ImageDataRef();
        Assert.Equal(0u, empty.Width);
        Assert.Equal(0, empty.PixelData.Length);
    }

    /// The point of the base class: a consumer takes ImageData and never learns which kind it was
    /// handed.
    [Fact]
    public void EveryKindAnswersThroughTheCommonBase()
    {
        byte[] pixels = [1, 2, 3, 4];
        List<ImageData> images =
        [
            new OwnedImageData(1, 1, PixelFormat.RGBA8, pixels),
            new ImageDataRef(1, 1, PixelFormat.RGBA8, pixels),
            new Image(1, 1, PixelFormat.RGBA8),
        ];

        foreach (ImageData image in images)
        {
            Assert.Equal(1u, image.Width);
            Assert.Equal(1u, image.Height);
            Assert.Equal(PixelFormat.RGBA8, image.Format);
            Assert.Equal(4, image.PixelData.Length);
        }
    }
}
