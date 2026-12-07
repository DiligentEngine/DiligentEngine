using Diligent.Imaging;
using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Tests;

/// Staging an image for upload.
public class TextureDataFromImageTests
{
    [Fact]
    public void AnImageStagesAsItsOwnPixels()
    {
        Image image = new Image(2, 2, PixelFormat.RGBA8);
        TextureData data = TextureData.FromImage(image, ImageColorSpace.Srgb);

        Assert.Equal(2u, data.Width);
        Assert.Equal(2u, data.Height);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, data.Format);
        Assert.True(data.Pixels == image.PixelData); // no copy is made
        Assert.Equal((ulong)image.PixelData.Length, data.Size);
        Assert.Equal(1u, data.MipLevels);
        Assert.Equal(1u, data.DepthOrArrayLayers);
    }

    /// The stated colour space WINS over whatever the image is carrying, because it is the
    /// authoring decision and the image's is whatever the loader defaulted to.
    [Fact]
    public void TheStatedColourSpaceOverridesTheImages()
    {
        Image image = new Image(2, 2, PixelFormat.RGBA8);
        image.SetColorSpace(ImageColorSpace.Srgb);

        TextureData asData = TextureData.FromImage(image, ImageColorSpace.Linear);
        Assert.Equal(TextureFormat.RGBA8Unorm, asData.Format);

        TextureData asColour = TextureData.FromImage(image, ImageColorSpace.Srgb);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, asColour.Format);
    }

    /// The convenience overload takes the image at its word, for a source that carried its colour
    /// space through the load.
    [Fact]
    public void TheOverloadTakesTheImageAtItsWord()
    {
        Image colour = new Image(2, 2, PixelFormat.RGBA8);
        colour.SetColorSpace(ImageColorSpace.Srgb);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, TextureData.FromImage(colour).Format);

        Image normals = new Image(2, 2, PixelFormat.RGBA8);
        normals.SetColorSpace(ImageColorSpace.Linear);
        Assert.Equal(TextureFormat.RGBA8Unorm, TextureData.FromImage(normals).Format);
    }

    /// It stages any ImageData, not just an Image: a view over somebody else's buffer stages the
    /// same way, which is what a cook streaming from a file hands over.
    [Fact]
    public void AnyImageDataStages()
    {
        byte[] pixels = new byte[16];
        OwnedImageData view = new OwnedImageData(2, 2, PixelFormat.RGBA8, pixels,
            ImageColorSpace.Linear);

        TextureData data = TextureData.FromImage(view);
        Assert.Equal(TextureFormat.RGBA8Unorm, data.Format);
        Assert.Equal(2u, data.Width);
        Assert.Equal(16ul, data.Size);
    }
}
