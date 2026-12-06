using System;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Imaging;

/// An image that owns its pixel buffer, with the manipulation and the procedural factories.
///
/// The factories are here rather than in a tool because a placeholder is needed at runtime too: a
/// missing texture, a normal map an author has not made yet, a checkerboard to make UV problems
/// visible.
public sealed class Image : ImageData
{
    private uint m_width;
    private uint m_height;
    private PixelFormat m_format = PixelFormat.RGBA8;
    private ImageColorSpace m_colorSpace = ImageColorSpace.Srgb;
    private byte[] m_pixels = [];

    public Image()
    {
    }

    public Image(uint width, uint height, PixelFormat format)
    {
        m_width = width;
        m_height = height;
        m_format = format;

        // A new array is already zeroed, which is what the Beef's Clear() here did.
        m_pixels = new byte[DataSize];
    }

    /// Takes a COPY of the source. Anything shorter than the image needs leaves the remainder
    /// cleared rather than holding whatever was in the buffer.
    public Image(uint width, uint height, PixelFormat format, ReadOnlySpan<byte> source) =>
        ReplaceData(width, height, format, source);

    public override uint Width => m_width;

    public override uint Height => m_height;

    public override PixelFormat Format => m_format;

    public override ImageColorSpace ColorSpace => m_colorSpace;

    public override Span<byte> PixelData => m_pixels;

    public uint PixelCount => m_width * m_height;

    public int DataSize => (int)PixelCount * (int)PixelFormats.BytesPerPixel(m_format);

    public bool HasAlpha => PixelFormats.HasAlpha(m_format);

    public int ChannelCount => (int)PixelFormats.ChannelCount(m_format);

    public static int GetBytesPerPixel(PixelFormat format) =>
        (int)PixelFormats.BytesPerPixel(format);

    // ---- procedural factories ----

    public static Image CreateSolidColor(uint width, uint height, Color32 color,
        PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        image.FillColor(color);
        return image;
    }

    /// The two colours are nullable where the Beef gave them `Color32.White` and `Color32.Black`
    /// outright: a C# default argument must be a compile time constant, and a Color32 constant
    /// cannot be written. Null means the Beef's default, and a caller that passes a colour is
    /// unchanged.
    public static Image CreateCheckerboard(uint size = 256, Color32? first = null,
        Color32? second = null, uint checkSize = 32, PixelFormat format = PixelFormat.RGBA8)
    {
        Color32 firstColor = first ?? Color32.White;
        Color32 secondColor = second ?? Color32.Black;

        Image image = new Image(size, size, format);
        uint check = (checkSize == 0) ? 1 : checkSize;
        for (uint y = 0; y < size; y++)
        {
            for (uint x = 0; x < size; x++)
            {
                image.SetPixel(x, y,
                    ((((x / check) + (y / check)) % 2) == 0) ? firstColor : secondColor);
            }
        }

        return image;
    }

    public static Image CreateGradient(uint width, uint height, Color32 top, Color32 bottom,
        PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        for (uint y = 0; y < height; y++)
        {
            float t = y / (float)((height > 1) ? (height - 1) : 1);
            Color32 color = new Color32(
                (byte)(top.R + (t * (bottom.R - (float)top.R))),
                (byte)(top.G + (t * (bottom.G - (float)top.G))),
                (byte)(top.B + (t * (bottom.B - (float)top.B))),
                (byte)(top.A + (t * (bottom.A - (float)top.A))));
            for (uint x = 0; x < width; x++)
            {
                image.SetPixel(x, y, color);
            }
        }

        return image;
    }

    public void SetColorSpace(ImageColorSpace colorSpace) => m_colorSpace = colorSpace;

    /// Replaces size, format and pixels in place, so a hot reload keeps the same object and every
    /// reference to it stays valid.
    ///
    /// A short source fills what it can and CLEARS the rest: the alternative is an image whose
    /// tail is whatever the buffer happened to contain.
    public void ReplaceData(uint width, uint height, PixelFormat format, ReadOnlySpan<byte> source)
    {
        m_width = width;
        m_height = height;
        m_format = format;

        int needed = DataSize;
        if (m_pixels.Length != needed)
        {
            m_pixels = new byte[needed];
        }

        int copy = (source.Length < needed) ? source.Length : needed;
        if (copy > 0)
        {
            source[..copy].CopyTo(m_pixels);
        }

        if (copy < needed)
        {
            m_pixels.AsSpan(copy).Clear();
        }
    }

    /// Clears every byte to zero.
    ///
    /// Zero for every format, with no branch filling transparent where the format has alpha. That
    /// would be the same bytes for every 8 bit format, and WRONG for a float one: RGBA16F and
    /// RGBA32F report alpha, so they would take the fill path, and a byte fill has no meaning for
    /// a half or a float. Zero is transparent in all of them.
    public void Clear() => m_pixels.AsSpan().Clear();

    public void Clear(Color32 color) => FillColor(color);

    public void FillColor(Color32 color)
    {
        int stride = (int)PixelFormats.BytesPerPixel(m_format);
        for (int i = 0; i < m_pixels.Length; i += stride)
        {
            WritePixel(i, color);
        }
    }

    /// Out of bounds reads answer black rather than trapping. A sampler asking about a pixel
    /// outside the image is ordinary, and the alternative is every caller bounds checking first.
    public Color32 GetPixel(uint x, uint y)
    {
        if ((x >= m_width) || (y >= m_height))
        {
            return Color32.Black;
        }

        int offset = PixelOffset(x, y);
        switch (m_format)
        {
            case PixelFormat.R8:
                byte grey = m_pixels[offset];
                return new Color32(grey, grey, grey, 255);

            case PixelFormat.RGB8:
                return new Color32(m_pixels[offset], m_pixels[offset + 1], m_pixels[offset + 2],
                    255);

            case PixelFormat.RGBA8:
                return new Color32(m_pixels[offset], m_pixels[offset + 1], m_pixels[offset + 2],
                    m_pixels[offset + 3]);

            case PixelFormat.BGR8:
                return new Color32(m_pixels[offset + 2], m_pixels[offset + 1], m_pixels[offset],
                    255);

            case PixelFormat.BGRA8:
                return new Color32(m_pixels[offset + 2], m_pixels[offset + 1], m_pixels[offset],
                    m_pixels[offset + 3]);

            case PixelFormat.RGBA16F:
                // Clamped and quantised: ConvertFormat(RGBA8) over a 16F image is the CPU read of
                // a display referred float target.
                ReadOnlySpan<ushort> h =
                    MemoryMarshal.Cast<byte, ushort>(m_pixels.AsSpan(offset, 8));
                return new Color32(PixelFormats.HalfToUnorm8(h[0]),
                    PixelFormats.HalfToUnorm8(h[1]), PixelFormats.HalfToUnorm8(h[2]),
                    PixelFormats.HalfToUnorm8(h[3]));

            default:
                return Color32.Black;
        }
    }

    /// Out of bounds writes are dropped, for the same reason reads answer black.
    public void SetPixel(uint x, uint y, Color32 color)
    {
        if ((x >= m_width) || (y >= m_height))
        {
            return;
        }

        WritePixel(PixelOffset(x, y), color);
    }

    public void FlipVertical()
    {
        int rowSize = (int)m_width * (int)PixelFormats.BytesPerPixel(m_format);
        if (rowSize == 0)
        {
            return;
        }

        Span<byte> row = new byte[rowSize];
        for (uint y = 0; y < m_height / 2; y++)
        {
            Span<byte> top = m_pixels.AsSpan((int)y * rowSize, rowSize);
            Span<byte> bottom = m_pixels.AsSpan((int)(m_height - 1 - y) * rowSize, rowSize);
            top.CopyTo(row);
            bottom.CopyTo(top);
            row.CopyTo(bottom);
        }
    }

    public void FlipHorizontal()
    {
        int stride = (int)PixelFormats.BytesPerPixel(m_format);
        if (stride == 0)
        {
            return;
        }

        Span<byte> pixel = stackalloc byte[stride];
        for (uint y = 0; y < m_height; y++)
        {
            for (uint x = 0; x < m_width / 2; x++)
            {
                Span<byte> left = m_pixels.AsSpan(PixelOffset(x, y), stride);
                Span<byte> right = m_pixels.AsSpan(PixelOffset(m_width - 1 - x, y), stride);
                left.CopyTo(pixel);
                right.CopyTo(left);
                pixel.CopyTo(right);
            }
        }
    }

    /// A NEW image in the requested format.
    public Image ConvertFormat(PixelFormat format)
    {
        Image result = new Image(m_width, m_height, format);
        for (uint y = 0; y < m_height; y++)
        {
            for (uint x = 0; x < m_width; x++)
            {
                result.SetPixel(x, y, GetPixel(x, y));
            }
        }

        return result;
    }

    private int PixelOffset(uint x, uint y) =>
        (int)((y * m_width) + x) * (int)PixelFormats.BytesPerPixel(m_format);

    /// Writes one pixel at a byte offset, channel order following the format.
    ///
    /// A single channel format stores the average of the three colour channels rather than just
    /// red, so a grey written through a colour ends up the grey it looks like.
    private void WritePixel(int offset, Color32 color)
    {
        switch (m_format)
        {
            case PixelFormat.R8:
                m_pixels[offset] = (byte)((color.R + (uint)color.G + color.B) / 3);
                break;

            case PixelFormat.RG8:
                m_pixels[offset] = color.R;
                m_pixels[offset + 1] = color.G;
                break;

            case PixelFormat.RGB8:
                m_pixels[offset] = color.R;
                m_pixels[offset + 1] = color.G;
                m_pixels[offset + 2] = color.B;
                break;

            case PixelFormat.RGBA8:
                m_pixels[offset] = color.R;
                m_pixels[offset + 1] = color.G;
                m_pixels[offset + 2] = color.B;
                m_pixels[offset + 3] = color.A;
                break;

            case PixelFormat.BGR8:
                m_pixels[offset] = color.B;
                m_pixels[offset + 1] = color.G;
                m_pixels[offset + 2] = color.R;
                break;

            case PixelFormat.BGRA8:
                m_pixels[offset] = color.B;
                m_pixels[offset + 1] = color.G;
                m_pixels[offset + 2] = color.R;
                m_pixels[offset + 3] = color.A;
                break;

            default:
                // A float or 16 bit format has no 8 bit colour meaning; leaving it alone is better
                // than writing a byte pattern into a half float.
                break;
        }
    }
}
