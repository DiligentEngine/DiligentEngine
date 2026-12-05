using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Packed 8-bit RGBA for compact storage: image pixels, vertex colours, asset interchange. The
/// byte counterpart of the float Color, which stays the linear and HDR runtime currency.
///
/// Conversions are plain 0..255 to 0..1 with NO gamma. sRGB and linear are converted explicitly
/// at the texture and format edge, so the transfer functions below are opt-in rather than folded
/// into the cast.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Color32 : IEquatable<Color32>
{
    public byte R;
    public byte G;
    public byte B;
    public byte A;

    /// Opaque black. As with Color, a `default(Color32)` is not this: its alpha is zero.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Color32()
    {
        R = 0;
        G = 0;
        B = 0;
        A = 255;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Color32(byte r, byte g, byte b, byte a = 255)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public static readonly Color32 White = new Color32(255, 255, 255, 255);
    public static readonly Color32 Black = new Color32(0, 0, 0, 255);
    public static readonly Color32 Red = new Color32(255, 0, 0, 255);
    public static readonly Color32 Green = new Color32(0, 255, 0, 255);
    public static readonly Color32 Blue = new Color32(0, 0, 255, 255);
    public static readonly Color32 Transparent = new Color32(0, 0, 0, 0);

    /// Packs to 0xRRGGBBAA.
    public uint ToRgba8() => ((uint)R << 24) | ((uint)G << 16) | ((uint)B << 8) | A;

    public static Color32 FromRgba8(uint packed) => new Color32(
        (byte)((packed >> 24) & 0xFF),
        (byte)((packed >> 16) & 0xFF),
        (byte)((packed >> 8) & 0xFF),
        (byte)(packed & 0xFF));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Color32 other) => R == other.R && G == other.G && B == other.B && A == other.A;

    public override bool Equals(object? obj) => obj is Color32 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(R, G, B, A);

    public static bool operator ==(Color32 a, Color32 b) => a.Equals(b);

    public static bool operator !=(Color32 a, Color32 b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({R}, {G}, {B}, {A})");
}

/// The conversions between the two colour types and the sRGB transfer functions, which the Beef
/// wrote as a namespace-scope static block beside Color32.
public static partial class Math
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ColorByteOf(float v) => (byte)((Clamp(v, 0.0f, 1.0f) * 255.0f) + 0.5f);

    /// Float colour to packed bytes, clamped to 0..1 and rounded.
    public static Color32 ToColor32(Color c) =>
        new Color32(ColorByteOf(c.R), ColorByteOf(c.G), ColorByteOf(c.B), ColorByteOf(c.A));

    /// Packed bytes to float colour: exact 0..255 to 0..1, and round-trips ToColor32.
    public static Color ToColor(Color32 c) =>
        new Color(c.R / 255.0f, c.G / 255.0f, c.B / 255.0f, c.A / 255.0f);

    /// The standard IEC 61966-2-1 EOTF, for decoding sRGB-authored colours to linear before
    /// blending or shading in linear space.
    public static float SrgbToLinear(float c) =>
        c <= 0.04045f ? c / 12.92f : Pow((c + 0.055f) / 1.055f, 2.4f);

    public static float LinearToSrgb(float c) =>
        c <= 0.0031308f ? c * 12.92f : (1.055f * Pow(c, 1.0f / 2.4f)) - 0.055f;

    /// An authored (sRGB) Color to linear, for render data; alpha is coverage and stays as it is.
    /// Components above 1 decode along the same curve, so an over-bright value stays over-bright.
    public static Color ToLinear(Color c) =>
        new Color(SrgbToLinear(c.R), SrgbToLinear(c.G), SrgbToLinear(c.B), c.A);

    /// Linear to sRGB, the inverse: for colour values that arrive linear (a glTF factor).
    public static Color ToSrgb(Color c) =>
        new Color(LinearToSrgb(c.R), LinearToSrgb(c.G), LinearToSrgb(c.B), c.A);

    /// An sRGB-authored Color32 to a linear float Color: RGB through the EOTF, alpha left linear.
    /// For uploading UI and SVG colours to a linear pipeline.
    public static Color ToLinear(Color32 c) => new Color(
        SrgbToLinear(c.R / 255.0f),
        SrgbToLinear(c.G / 255.0f),
        SrgbToLinear(c.B / 255.0f),
        c.A / 255.0f);
}
