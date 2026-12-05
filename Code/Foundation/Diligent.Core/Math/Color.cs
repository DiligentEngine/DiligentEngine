using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Float RGBA (components typically 0..1). An AUTHORED colour (a component's colour, a material's
/// colour property, a UI colour) is sRGB: the value a colour picker and a hex code show, the same
/// encoding as an sRGB image. The renderer decodes it to linear (ToLinear) where it hands the
/// colour to the GPU, as the hardware decodes an sRGB texture on sample; render data and shading
/// carry linear values.
///
/// The packed byte counterpart is Color32; conversions between them live there.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Color : IEquatable<Color>
{
    public float R;
    public float G;
    public float B;
    public float A;

    /// Opaque black, which is what the Beef's field initialisers gave a default constructed one.
    /// A `default(Color)` is NOT that: its alpha is zero, as every zeroed struct's is.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Color()
    {
        R = 0.0f;
        G = 0.0f;
        B = 0.0f;
        A = 1.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Color(float r, float g, float b, float a = 1.0f)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    // The Beef had these as const, which C# allows only for the primitives. A static readonly
    // field of a struct is the counterpart, and it is what the framework's own colour types use.
    public static readonly Color White = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    public static readonly Color Black = new Color(0.0f, 0.0f, 0.0f, 1.0f);
    public static readonly Color Red = new Color(1.0f, 0.0f, 0.0f, 1.0f);
    public static readonly Color Green = new Color(0.0f, 1.0f, 0.0f, 1.0f);
    public static readonly Color Blue = new Color(0.0f, 0.0f, 1.0f, 1.0f);
    public static readonly Color Transparent = new Color(0.0f, 0.0f, 0.0f, 0.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ByteOf(float c) => (uint)((Math.Clamp(c, 0.0f, 1.0f) * 255.0f) + 0.5f);

    /// Packs to 0xRRGGBBAA, with components clamped to 0..1.
    public uint ToRgba8() =>
        (ByteOf(R) << 24) | (ByteOf(G) << 16) | (ByteOf(B) << 8) | ByteOf(A);

    public static Color FromRgba8(uint packed) => new Color(
        ((packed >> 24) & 0xFF) / 255.0f,
        ((packed >> 16) & 0xFF) / 255.0f,
        ((packed >> 8) & 0xFF) / 255.0f,
        (packed & 0xFF) / 255.0f);

    /// From 0-255 channel bytes, the common literal form: Color.Rgb(28, 28, 33). Saves every UI
    /// widget rolling its own 0-255 helper.
    public static Color Rgb(byte r, byte g, byte b, byte a = 255) => new Color(
        r / 255.0f, g / 255.0f, b / 255.0f, a / 255.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color operator *(Color c, float s) => new Color(c.R * s, c.G * s, c.B * s, c.A * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color operator +(Color a, Color b) =>
        new Color(a.R + b.R, a.G + b.G, a.B + b.B, a.A + b.A);

    /// Exact, component by component. The Beef wrote one [Commutable] operator== and had != and
    /// Equals derived; C# needs all four spelled out, and warns if they disagree.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Color other) => R == other.R && G == other.G && B == other.B && A == other.A;

    public override bool Equals(object? obj) => obj is Color other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(R, G, B, A);

    public static bool operator ==(Color a, Color b) => a.Equals(b);

    public static bool operator !=(Color a, Color b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({R}, {G}, {B}, {A})");
}

/// Colour's additions to the scalar overload set, which the Beef wrote as a namespace-scope
/// static block beside the type.
public static partial class Math
{
    public static Color Lerp(Color a, Color b, float t) => new Color(
        Lerp(a.R, b.R, t), Lerp(a.G, b.G, t), Lerp(a.B, b.B, t), Lerp(a.A, b.A, t));

    public static bool NearlyEqual(Color a, Color b, float epsilon = Epsilon) =>
        NearlyEqual(a.R, b.R, epsilon)
        && NearlyEqual(a.G, b.G, epsilon)
        && NearlyEqual(a.B, b.B, epsilon)
        && NearlyEqual(a.A, b.A, epsilon);
}
