using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// 3D float vector: arithmetic, Dot/Cross/Length/Normalized, Min/Max, Lerp, component constants.
/// Converts from Float2.
///
/// Sequential layout, for the reason Float2 gives: these reach GPU buffers and file formats. It
/// is 12 bytes with its fields packed, which Float3Tests pins.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Float3 : IEquatable<Float3>
{
    public float X;
    public float Y;
    public float Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float3(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float3(float s)
    {
        X = s;
        Y = s;
        Z = s;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float3(Float2 xy, float z)
    {
        X = xy.X;
        Y = xy.Y;
        Z = z;
    }

    public static readonly Float3 Zero = new Float3(0.0f, 0.0f, 0.0f);
    public static readonly Float3 One = new Float3(1.0f, 1.0f, 1.0f);
    public static readonly Float3 UnitX = new Float3(1.0f, 0.0f, 0.0f);
    public static readonly Float3 UnitY = new Float3(0.0f, 1.0f, 0.0f);
    public static readonly Float3 UnitZ = new Float3(0.0f, 0.0f, 1.0f);

    public float this[int i]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            Debug.Assert((i >= 0) && (i < 3));
            return (i == 0) ? X : ((i == 1) ? Y : Z);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            Debug.Assert((i >= 0) && (i < 3));
            if (i == 0)
            {
                X = value;
            }
            else if (i == 1)
            {
                Y = value;
            }
            else
            {
                Z = value;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator -(Float3 v) => new Float3(-v.X, -v.Y, -v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator +(Float3 a, Float3 b) =>
        new Float3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator -(Float3 a, Float3 b) =>
        new Float3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    /// Component-wise, not a dot or a cross.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator *(Float3 a, Float3 b) =>
        new Float3(a.X * b.X, a.Y * b.Y, a.Z * b.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator *(Float3 v, float s) => new Float3(v.X * s, v.Y * s, v.Z * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator *(float s, Float3 v) => new Float3(v.X * s, v.Y * s, v.Z * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator /(Float3 v, float s) => new Float3(v.X / s, v.Y / s, v.Z / s);

    /// Component-wise.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 operator /(Float3 a, Float3 b) =>
        new Float3(a.X / b.X, a.Y / b.Y, a.Z / b.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Float3 other) => X == other.X && Y == other.Y && Z == other.Z;

    public override bool Equals(object? obj) => obj is Float3 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y, Z);

    public static bool operator ==(Float3 a, Float3 b) => a.Equals(b);

    public static bool operator !=(Float3 a, Float3 b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({X}, {Y}, {Z})");
}

/// Float3's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Float3 a, Float3 b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 Cross(Float3 a, Float3 b) => new Float3(
        (a.Y * b.Z) - (a.Z * b.Y),
        (a.Z * b.X) - (a.X * b.Z),
        (a.X * b.Y) - (a.Y * b.X));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float LengthSquared(Float3 v) => Dot(v, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Length(Float3 v) => Sqrt(LengthSquared(v));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(Float3 a, Float3 b) => Length(b - a);

    /// A unit vector, or Zero when the input is near-zero length.
    public static Float3 Normalized(Float3 v)
    {
        float lengthSq = LengthSquared(v);
        if (lengthSq <= Epsilon * Epsilon)
        {
            return Float3.Zero;
        }

        return v / Sqrt(lengthSq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float3 Lerp(Float3 a, Float3 b, float t) => a + ((b - a) * t);

    public static Float3 Min(Float3 a, Float3 b) => new Float3(
        a.X < b.X ? a.X : b.X,
        a.Y < b.Y ? a.Y : b.Y,
        a.Z < b.Z ? a.Z : b.Z);

    public static Float3 Max(Float3 a, Float3 b) => new Float3(
        a.X > b.X ? a.X : b.X,
        a.Y > b.Y ? a.Y : b.Y,
        a.Z > b.Z ? a.Z : b.Z);

    public static bool NearlyEqual(Float3 a, Float3 b, float epsilon = Epsilon) =>
        NearlyEqual(a.X, b.X, epsilon)
        && NearlyEqual(a.Y, b.Y, epsilon)
        && NearlyEqual(a.Z, b.Z, epsilon);
}
