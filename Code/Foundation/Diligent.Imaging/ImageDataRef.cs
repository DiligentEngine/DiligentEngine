using System;

namespace Diligent.Imaging;

/// Points at pixel data someone else owns.
///
/// THE CALLER guarantees the data outlives this. Also used with no data at all, to describe a
/// texture whose pixels live only on the GPU.
///
/// The Beef held a `uint8*` and a length. This holds a `Memory&lt;byte&gt;`, which is the same pair
/// with the length attached to the pointer rather than kept beside it, as `Shell`'s window icon
/// pixels already are.
public sealed class ImageDataRef : ImageData
{
    private readonly uint m_width;
    private readonly uint m_height;
    private readonly PixelFormat m_format = PixelFormat.RGBA8;
    private readonly ImageColorSpace m_colorSpace = ImageColorSpace.Srgb;
    private readonly Memory<byte> m_pixels;

    public ImageDataRef()
    {
    }

    /// No pixel data, for a GPU managed texture.
    public ImageDataRef(uint width, uint height, PixelFormat format = PixelFormat.RGBA8,
        ImageColorSpace colorSpace = ImageColorSpace.Srgb)
    {
        m_width = width;
        m_height = height;
        m_format = format;
        m_colorSpace = colorSpace;
    }

    public ImageDataRef(uint width, uint height, PixelFormat format, Memory<byte> pixels,
        ImageColorSpace colorSpace = ImageColorSpace.Srgb)
    {
        m_width = width;
        m_height = height;
        m_format = format;
        m_colorSpace = colorSpace;
        m_pixels = pixels;
    }

    public override uint Width => m_width;

    public override uint Height => m_height;

    public override PixelFormat Format => m_format;

    public override ImageColorSpace ColorSpace => m_colorSpace;

    public override Span<byte> PixelData => m_pixels.Span;
}
