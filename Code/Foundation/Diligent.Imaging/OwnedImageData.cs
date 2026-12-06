using System;

namespace Diligent.Imaging;

/// Owns a CPU side pixel buffer, and nothing else.
///
/// Distinct from Image, which owns pixels too but carries the whole manipulation and procedural
/// surface with it. This is what a producer hands back when it has pixels and no opinion about
/// them: a baked font atlas, a decoded texture, a packed sheet. A consumer that only uploads or
/// samples takes ImageData and never knows which it got.
public sealed class OwnedImageData : ImageData
{
    private readonly uint m_width;
    private readonly uint m_height;
    private readonly PixelFormat m_format = PixelFormat.RGBA8;
    private readonly byte[] m_pixels = [];
    private ImageColorSpace m_colorSpace = ImageColorSpace.Srgb;

    public OwnedImageData()
    {
    }

    /// Takes a COPY of the source.
    public OwnedImageData(uint width, uint height, PixelFormat format, ReadOnlySpan<byte> source,
        ImageColorSpace colorSpace = ImageColorSpace.Srgb)
    {
        m_width = width;
        m_height = height;
        m_format = format;
        m_colorSpace = colorSpace;
        m_pixels = source.ToArray();
    }

    private OwnedImageData(uint width, uint height, PixelFormat format, byte[] pixels,
        ImageColorSpace colorSpace)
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

    public override Span<byte> PixelData => m_pixels;

    /// What the dimensions and format say the buffer should be, which is NOT necessarily what it
    /// holds: a buffer handed in short stays short.
    public uint DataSize => m_width * m_height * PixelFormats.BytesPerPixel(m_format);

    /// Takes the ARRAY ITSELF, which the caller must not touch afterwards.
    ///
    /// A move, in effect: a producer that already built the buffer hands it over rather than
    /// paying to copy a whole image it is about to drop.
    ///
    /// A named factory where the Beef had a second constructor, because an array converts
    /// implicitly to the copying constructor's span: two constructors would have let overload
    /// resolution pick ADOPTION, silently, for a caller who wrote what reads as a copy.
    public static OwnedImageData Adopt(uint width, uint height, PixelFormat format, byte[] pixels,
        ImageColorSpace colorSpace = ImageColorSpace.Srgb) =>
        new OwnedImageData(width, height, format, pixels, colorSpace);

    public void SetColorSpace(ImageColorSpace colorSpace) => m_colorSpace = colorSpace;
}
