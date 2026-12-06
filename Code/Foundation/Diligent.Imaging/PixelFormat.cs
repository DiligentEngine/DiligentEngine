using System;
using Diligent.Core;

namespace Diligent.Imaging;

/// The layout of one pixel in CPU side image data.
///
/// Values are appended, never reordered: the enum is stored in cooked textures, so moving one
/// silently reinterprets every image already written.
public enum PixelFormat : uint
{
    R8,
    RG8,
    RGB8,
    RGBA8,
    R16F,
    RG16F,
    RGB16F,
    RGBA16F,
    R32F,
    RG32F,
    RGB32F,
    RGBA32F,
    BGR8,
    BGRA8,

    /// Unsigned 16 bit single channel, for heightmaps. Appended last to keep the values above
    /// stable.
    R16,
}

/// What a pixel format implies, and the half float decode every 16 bit read goes through.
[NoAlloc]
public static class PixelFormats
{
    /// The Beef's switch was exhaustive with no default arm, which the compiler enforced. C# has
    /// no equivalent, because an enum variable may hold a value that was never declared: a switch
    /// expression covering all fifteen members still needs a final arm. So the arm THROWS rather
    /// than inventing a size, and `EveryDeclaredFormatIsSizedAndCounted` sweeps
    /// `Enum.GetValues` to prove every declared member answers, which is what the Beef got from
    /// the compiler.
    public static uint BytesPerPixel(PixelFormat format) => format switch
    {
        PixelFormat.R8 => 1,
        PixelFormat.RG8 => 2,
        PixelFormat.RGB8 or PixelFormat.BGR8 => 3,
        PixelFormat.RGBA8 or PixelFormat.BGRA8 => 4,
        PixelFormat.R16 or PixelFormat.R16F => 2,
        PixelFormat.RG16F => 4,
        PixelFormat.RGB16F => 6,
        PixelFormat.RGBA16F => 8,
        PixelFormat.R32F => 4,
        PixelFormat.RG32F => 8,
        PixelFormat.RGB32F => 12,
        PixelFormat.RGBA32F => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static uint ChannelCount(PixelFormat format) => format switch
    {
        PixelFormat.R8 or PixelFormat.R16 or PixelFormat.R16F or PixelFormat.R32F => 1,
        PixelFormat.RG8 or PixelFormat.RG16F or PixelFormat.RG32F => 2,
        PixelFormat.RGB8 or PixelFormat.BGR8 or PixelFormat.RGB16F or PixelFormat.RGB32F => 3,
        PixelFormat.RGBA8 or PixelFormat.BGRA8 or PixelFormat.RGBA16F
            or PixelFormat.RGBA32F => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static bool HasAlpha(PixelFormat format) => format switch
    {
        PixelFormat.RGBA8 or PixelFormat.BGRA8 or PixelFormat.RGBA16F
            or PixelFormat.RGBA32F => true,
        _ => false,
    };

    /// IEEE 754 binary16 to float, exact: sign, the five exponent bits and the ten mantissa bits
    /// re-based (subnormals normalised, infinities and NaNs kept). The decoder behind every 16 bit
    /// float pixel read on the CPU: a render target read back for a thumbnail or a viewport
    /// capture.
    ///
    /// The Beef wrote the bit arithmetic out because it had no half float type. .NET has `Half`,
    /// whose widening conversion to float IS that arithmetic, so this is the framework's decoder
    /// rather than a second copy of it. `HalfToFloatDecodesEveryClassOfValue` pins the
    /// equivalence on every class of value the hand written version named, negative zero's sign
    /// and NaN included.
    public static float HalfToFloat(ushort h) => (float)BitConverter.UInt16BitsToHalf(h);

    /// A 16 bit float channel as an 8 bit one: clamped to [0, 1] and quantised. No encoding: a
    /// display referred 16F target (a tonemapped viewport) already holds encoded values.
    public static byte HalfToUnorm8(ushort h)
    {
        float value = HalfToFloat(h);
        float clamped = (value < 0.0f) ? 0.0f : ((value > 1.0f) ? 1.0f : value);
        return (byte)((clamped * 255.0f) + 0.5f);
    }
}
