using System;
using Diligent.Imaging;
using Diligent.RHI;
using Xunit;

namespace Diligent.Textures.Tests;

/// Choosing the GPU format that reads an image's bytes correctly.
public class TextureFormatUtilsTests
{
    /// Colour imagery takes the sRGB format, so the hardware decodes to linear on sample rather
    /// than leaving every shader to do it.
    [Fact]
    public void SrgbColourImageryTakesTheSrgbFormat()
    {
        Assert.Equal(TextureFormat.RGBA8UnormSrgb,
            TextureFormatUtils.Convert(PixelFormat.RGBA8, ImageColorSpace.Srgb));
        Assert.Equal(TextureFormat.RGBA8UnormSrgb,
            TextureFormatUtils.Convert(PixelFormat.RGB8, ImageColorSpace.Srgb));
        Assert.Equal(TextureFormat.BGRA8UnormSrgb,
            TextureFormatUtils.Convert(PixelFormat.BGRA8, ImageColorSpace.Srgb));
        Assert.Equal(TextureFormat.BGRA8UnormSrgb,
            TextureFormatUtils.Convert(PixelFormat.BGR8, ImageColorSpace.Srgb));
    }

    /// The same bytes read as data stay linear. This is the case that matters: a normal map
    /// decoded as sRGB has its vectors bent, not merely its look shifted.
    [Fact]
    public void LinearDataStaysUnorm()
    {
        Assert.Equal(TextureFormat.RGBA8Unorm,
            TextureFormatUtils.Convert(PixelFormat.RGBA8, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.BGRA8Unorm,
            TextureFormatUtils.Convert(PixelFormat.BGRA8, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.R8Unorm,
            TextureFormatUtils.Convert(PixelFormat.R8, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RG8Unorm,
            TextureFormatUtils.Convert(PixelFormat.RG8, ImageColorSpace.Linear));
    }

    /// No GPU stores three channels, so they widen to four.
    [Fact]
    public void ThreeChannelsWidenToFour()
    {
        Assert.Equal(TextureFormat.RGBA8Unorm,
            TextureFormatUtils.Convert(PixelFormat.RGB8, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RGBA16Float,
            TextureFormatUtils.Convert(PixelFormat.RGB16F, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RGBA32Float,
            TextureFormatUtils.Convert(PixelFormat.RGB32F, ImageColorSpace.Linear));
    }

    /// Only the eight bit colour formats have an sRGB variant, so asking for sRGB on anything else
    /// is ignored rather than approximated.
    [Fact]
    public void AFloatFormatHasNoSrgbVariantToTake()
    {
        Assert.Equal(TextureFormat.RGBA16Float,
            TextureFormatUtils.Convert(PixelFormat.RGB16F, ImageColorSpace.Srgb));
        Assert.Equal(TextureFormat.RGBA32Float,
            TextureFormatUtils.Convert(PixelFormat.RGBA32F, ImageColorSpace.Srgb));

        // Single channel has no sRGB form either.
        Assert.Equal(TextureFormat.R8Unorm,
            TextureFormatUtils.Convert(PixelFormat.R8, ImageColorSpace.Srgb));
    }

    [Fact]
    public void TheFloatFormatsPassThrough()
    {
        Assert.Equal(TextureFormat.R16Float,
            TextureFormatUtils.Convert(PixelFormat.R16F, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RG16Float,
            TextureFormatUtils.Convert(PixelFormat.RG16F, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RGBA16Float,
            TextureFormatUtils.Convert(PixelFormat.RGBA16F, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.R32Float,
            TextureFormatUtils.Convert(PixelFormat.R32F, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RG32Float,
            TextureFormatUtils.Convert(PixelFormat.RG32F, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.RGBA32Float,
            TextureFormatUtils.Convert(PixelFormat.RGBA32F, ImageColorSpace.Linear));
    }

    /// R16, the heightmap format, takes the two byte unsigned container: a texel of the data's own
    /// size, never RGBA8's four bytes over two byte samples. It has no sRGB form.
    [Fact]
    public void R16TakesTheTwoByteUnsignedContainer()
    {
        Assert.Equal(TextureFormat.R16Uint,
            TextureFormatUtils.Convert(PixelFormat.R16, ImageColorSpace.Linear));
        Assert.Equal(TextureFormat.R16Uint,
            TextureFormatUtils.Convert(PixelFormat.R16, ImageColorSpace.Srgb));
    }

    /// EVERY pixel format maps, in both colour spaces. Beef's switch had no default arm, so a new
    /// pixel format failed to compile here; a C# switch expression cannot refuse at compile time,
    /// so this sweep is what catches the one nobody mapped.
    [Fact]
    public void EveryPixelFormatMaps()
    {
        foreach (PixelFormat format in Enum.GetValues<PixelFormat>())
        {
            foreach (ImageColorSpace space in Enum.GetValues<ImageColorSpace>())
            {
                TextureFormat mapped = TextureFormatUtils.Convert(format, space);
                Assert.True(Enum.IsDefined(mapped), $"{format} in {space} mapped to {mapped}");
            }
        }
    }
}
