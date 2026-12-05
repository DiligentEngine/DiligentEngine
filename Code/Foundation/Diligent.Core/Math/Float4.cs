using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// 4D float vector: arithmetic, Dot/Length/Normalized, XYZ, component constants. Converts from
/// Float3.
///
/// Sequential layout, for the reason Float2 gives: these reach GPU buffers and file formats.
/// This is the PACKED four-vector, 16 bytes with no alignment demand, not a SIMD register.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Float4 : IEquatable<Float4>
{
    public float X;
    public float Y;
    public float Z;
    public float W;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float4(float x, float y, float z, float w)
    {
        X = x;
        Y = y;
        Z = z;
        W = w;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float4(float s)
    {
        X = s;
        Y = s;
        Z = s;
        W = s;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float4(Float3 xyz, float w)
    {
        X = xyz.X;
        Y = xyz.Y;
        Z = xyz.Z;
        W = w;
    }

    public static readonly Float4 Zero = new Float4(0.0f, 0.0f, 0.0f, 0.0f);
    public static readonly Float4 One = new Float4(1.0f, 1.0f, 1.0f, 1.0f);

    public float this[int i]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            Debug.Assert((i >= 0) && (i < 4));
            return i switch
            {
                0 => X,
                1 => Y,
                2 => Z,
                _ => W,
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            Debug.Assert((i >= 0) && (i < 4));
            switch (i)
            {
                case 0:
                    X = value;
                    break;
                case 1:
                    Y = value;
                    break;
                case 2:
                    Z = value;
                    break;
                default:
                    W = value;
                    break;
            }
        }
    }

    /// A method rather than a property, as the Beef had it: it builds a new value rather than
    /// exposing a stored one, and the call sites read as a conversion.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float3 XYZ() => new Float3(X, Y, Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float4 operator -(Float4 v) => new Float4(-v.X, -v.Y, -v.Z, -v.W);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float4 operator +(Float4 a, Float4 b) =>
        new Float4(a.X + b.X, a.Y + b.Y, a.Z + b.Z, a.W + b.W);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float4 operator -(Float4 a, Float4 b) =>
        new Float4(a.X - b.X, a.Y - b.Y, a.Z - b.Z, a.W - b.W);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float4 operator *(Float4 v, float s) =>
        new Float4(v.X * s, v.Y * s, v.Z * s, v.W * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float4 operator *(float s, Float4 v) =>
        new Float4(v.X * s, v.Y * s, v.Z * s, v.W * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Float4 other) =>
        X == other.X && Y == other.Y && Z == other.Z && W == other.W;

    public override bool Equals(object? obj) => obj is Float4 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y, Z, W);

    public static bool operator ==(Float4 a, Float4 b) => a.Equals(b);

    public static bool operator !=(Float4 a, Float4 b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({X}, {Y}, {Z}, {W})");
}

/// Float4's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Float4 a, Float4 b) =>
        (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float LengthSquared(Float4 v) => Dot(v, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Length(Float4 v) => Sqrt(LengthSquared(v));

    /// A unit vector, or Zero when the input is near-zero length.
    ///
    /// One reciprocal and four multiplies, where Float2 and Float3 divide by the length four
    /// times. The Beef wrote them that way too, and the answers can differ in the last bit; it
    /// stays as it was rather than being tidied, since both forms are exercised by callers that
    /// compare against stored values.
    public static Float4 Normalized(Float4 v)
    {
        float lengthSq = LengthSquared(v);
        if (lengthSq <= Epsilon * Epsilon)
        {
            return Float4.Zero;
        }

        return v * (1.0f / Sqrt(lengthSq));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float4 Lerp(Float4 a, Float4 b, float t) => a + ((b - a) * t);

    public static bool NearlyEqual(Float4 a, Float4 b, float epsilon = Epsilon) =>
        NearlyEqual(a.X, b.X, epsilon)
        && NearlyEqual(a.Y, b.Y, epsilon)
        && NearlyEqual(a.Z, b.Z, epsilon)
        && NearlyEqual(a.W, b.W, epsilon);
}
