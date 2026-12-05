using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// 2D float vector: arithmetic, Dot/Length/Normalized, Lerp, component constants.
///
/// Sequential layout because these reach GPU buffers and file formats, where the layout is part
/// of the contract rather than an implementation detail. Float2Tests pins the size and every
/// field offset for that reason.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Float2 : IEquatable<Float2>
{
    public float X;
    public float Y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float2(float x, float y)
    {
        X = x;
        Y = y;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Float2(float s)
    {
        X = s;
        Y = s;
    }

    // The Beef had these as const, which C# allows only for the primitives. A static readonly
    // field is the counterpart. The Beef's test folded Float2.UnitX at COMPILE time through
    // Compiler.Assert; here the same facts are checked at run time with the rest.
    public static readonly Float2 Zero = new Float2(0.0f, 0.0f);
    public static readonly Float2 One = new Float2(1.0f, 1.0f);
    public static readonly Float2 UnitX = new Float2(1.0f, 0.0f);
    public static readonly Float2 UnitY = new Float2(0.0f, 1.0f);

    /// Debug.Assert, as the Beef had, so a release build pays nothing: an out of range index
    /// reads or writes Y rather than throwing. Callers index with a loop bound, not with input.
    public float this[int i]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            Debug.Assert((i >= 0) && (i < 2));
            return (i == 0) ? X : Y;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            Debug.Assert((i >= 0) && (i < 2));
            if (i == 0)
            {
                X = value;
            }
            else
            {
                Y = value;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator -(Float2 v) => new Float2(-v.X, -v.Y);

    // The Beef spelled out operator+= and the other three because its compound assignments are
    // not derived. C# derives `a += b` from operator+ for a value type, with the same result and
    // no second copy of the arithmetic to keep in step, so those four declarations are gone.
    // (C# 14 does allow a user-defined compound assignment, but only an in-place mutation of a
    // large value would earn one, and these are two floats.)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator +(Float2 a, Float2 b) => new Float2(a.X + b.X, a.Y + b.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator -(Float2 a, Float2 b) => new Float2(a.X - b.X, a.Y - b.Y);

    /// Component-wise, not a dot or a scale.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator *(Float2 a, Float2 b) => new Float2(a.X * b.X, a.Y * b.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator *(Float2 v, float s) => new Float2(v.X * s, v.Y * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator *(float s, Float2 v) => new Float2(v.X * s, v.Y * s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 operator /(Float2 v, float s) => new Float2(v.X / s, v.Y / s);

    /// Exact, component by component. The Beef wrote one [Commutable] operator== and had != and
    /// Equals derived; C# needs all four spelled out, and warns if they disagree.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Float2 other) => X == other.X && Y == other.Y;

    public override bool Equals(object? obj) => obj is Float2 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y);

    public static bool operator ==(Float2 a, Float2 b) => a.Equals(b);

    public static bool operator !=(Float2 a, Float2 b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({X}, {Y})");
}

/// Float2's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Float2 a, Float2 b) => (a.X * b.X) + (a.Y * b.Y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float LengthSquared(Float2 v) => Dot(v, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Length(Float2 v) => Sqrt(LengthSquared(v));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DistanceSquared(Float2 a, Float2 b) => LengthSquared(b - a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(Float2 a, Float2 b) => Length(b - a);

    /// A unit vector, or Zero when the input is near-zero length.
    public static Float2 Normalized(Float2 v)
    {
        float lengthSq = LengthSquared(v);
        if (lengthSq <= Epsilon * Epsilon)
        {
            return Float2.Zero;
        }

        return v / Sqrt(lengthSq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Float2 Lerp(Float2 a, Float2 b, float t) => a + ((b - a) * t);

    public static bool NearlyEqual(Float2 a, Float2 b, float epsilon = Epsilon) =>
        NearlyEqual(a.X, b.X, epsilon) && NearlyEqual(a.Y, b.Y, epsilon);
}
