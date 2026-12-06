using System;

namespace Diligent.RHI.TestSupport;

/// An RGBA8 image read back off a render target.
///
/// TIGHTLY PACKED, width times height times four, so the backend's 256 byte row alignment never
/// leaks into a probe's arithmetic.
public sealed class CapturedImage
{
    public bool Valid;
    public uint Width;
    public uint Height;

    public byte[] Rgba { get; private set; } = [];

    /// The four bytes at a pixel. A span, where the Beef handed back a pointer: the same four
    /// bytes, with the length attached so a probe cannot read past them.
    public Span<byte> At(uint x, uint y) =>
        Rgba.AsSpan((((int)y * (int)Width) + (int)x) * 4, 4);

    /// Sizes the image for a readback of this extent.
    public void Allocate(uint width, uint height)
    {
        Width = width;
        Height = height;
        Rgba = new byte[(int)width * (int)height * 4];
    }

    /// A cheap brightness proxy, nought to 765: the three channels added up.
    ///
    /// Enough to tell dark from mid from bright, which is all a structural probe asks. It is NOT a
    /// perceptual measure and is not meant to be.
    public uint Luma(uint x, uint y)
    {
        Span<byte> p = At(x, y);
        return (uint)p[0] + p[1] + p[2];
    }

    /// How many pixels satisfy `predicate`, which is handed the four bytes of each.
    public uint CountWhere(PixelPredicate predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        uint count = 0;
        for (uint y = 0; y < Height; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                if (predicate(At(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }
}

/// What CountWhere asks of each pixel. A named delegate, because a `Func` cannot take a span.
public delegate bool PixelPredicate(ReadOnlySpan<byte> rgba);
