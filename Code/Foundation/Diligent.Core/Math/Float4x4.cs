using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// 4x4 row-major matrix: transforms, projections, multiply, Transpose/Determinant/Inverse, point
/// and direction transforms.
///
/// Conventions: row-major storage M[row][col]; row vectors, so v' = v * M; composition reads left
/// to right; XNA style right-handed projections with NDC depth in [0, 1]; translation in the last
/// row.
///
/// Element access is a two-argument indexer, M[row, col]. Matrices are taken by `in`, which is
/// what Raptor's `const Float4x4&amp;` is and what the Beef's comment asked for without a way to
/// say it. The storage is reachable as M[row][col] as well, which is what the Beef's
/// `float[4][4]` gave and what its 668 call sites use.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Float4x4 : IEquatable<Float4x4>
{
    /// One row: four floats, laid out contiguously.
    [InlineArray(4)]
    public struct Row
    {
        private float _element0;
    }

    /// Four rows, so the whole thing is sixteen contiguous floats, 64 bytes, as Beef's
    /// `float[4][4]` and Raptor's `f32 m[4][4]` are.
    [InlineArray(4)]
    public struct RowSet
    {
        private Row _element0;
    }

    public RowSet M;

    /// Row-major, reading left to right and top to bottom.
    public Float4x4(
        float m00, float m01, float m02, float m03,
        float m10, float m11, float m12, float m13,
        float m20, float m21, float m22, float m23,
        float m30, float m31, float m32, float m33)
    {
        M[0][0] = m00;
        M[0][1] = m01;
        M[0][2] = m02;
        M[0][3] = m03;
        M[1][0] = m10;
        M[1][1] = m11;
        M[1][2] = m12;
        M[1][3] = m13;
        M[2][0] = m20;
        M[2][1] = m21;
        M[2][2] = m22;
        M[2][3] = m23;
        M[3][0] = m30;
        M[3][1] = m31;
        M[3][2] = m32;
        M[3][3] = m33;
    }

    /// The sixteen row-major floats as a span, for GPU upload and for a raw copy in either
    /// direction.
    ///
    /// This is the Beef's `float* Data`, which a C# caller should not be handed: a span carries
    /// its length, so a copy cannot run off the end, and it needs no pinning because the matrix
    /// is a value the caller already holds.
    [UnscopedRef]
    public Span<float> AsSpan() =>
        MemoryMarshal.CreateSpan(ref Unsafe.As<Float4x4, float>(ref this), 16);

    [UnscopedRef]
    public readonly ReadOnlySpan<float> AsReadOnlySpan() =>
        MemoryMarshal.CreateReadOnlySpan(
            in Unsafe.As<Float4x4, float>(ref Unsafe.AsRef(in this)), 16);

    public float this[int row, int col]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly get
        {
            Debug.Assert((row >= 0) && (row < 4) && (col >= 0) && (col < 4));
            return M[row][col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            Debug.Assert((row >= 0) && (row < 4) && (col >= 0) && (col < 4));
            M[row][col] = value;
        }
    }

    /// Whether this is an orthographic projection: one keeps w at one (its last column is
    /// 0, 0, 0, 1), where a perspective one moves view depth into w and leaves M[3][3] nought.
    public readonly bool IsOrthographic => M[3][3] != 0.0f;

    /// The far plane a projection was built with, read back from its z column (the TAA jitter, in
    /// row 2 or 3's x and y, leaves it alone): m22 = n / (f - n) and m32 = f n / (f - n) in a
    /// perspective one, m22 = 1 / (f - n) and m32 = f / (f - n) in an orthographic one, so
    /// f = m32 / m22 in both. Nought when m22 is.
    public readonly float ProjectionFarPlane => (M[2][2] != 0.0f) ? (M[3][2] / M[2][2]) : 0.0f;

    /// The near plane, read back as ProjectionFarPlane is: n = m22 f / (1 + m22) in a perspective
    /// projection, n = f - 1 / m22 in an orthographic one. Nought when m22 is.
    public readonly float ProjectionNearPlane
    {
        get
        {
            float a = M[2][2];
            if (a == 0.0f)
            {
                return 0.0f;
            }

            float zFar = M[3][2] / a;
            return IsOrthographic ? (zFar - (1.0f / a)) : (a * zFar / (1.0f + a));
        }
    }

    public static Float4x4 Identity() => new Float4x4(
        1.0f, 0.0f, 0.0f, 0.0f,
        0.0f, 1.0f, 0.0f, 0.0f,
        0.0f, 0.0f, 1.0f, 0.0f,
        0.0f, 0.0f, 0.0f, 1.0f);

    public static Float4x4 Translation(Float3 t) => new Float4x4(
        1.0f, 0.0f, 0.0f, 0.0f,
        0.0f, 1.0f, 0.0f, 0.0f,
        0.0f, 0.0f, 1.0f, 0.0f,
        t.X, t.Y, t.Z, 1.0f);

    public static Float4x4 Scale(Float3 s) => new Float4x4(
        s.X, 0.0f, 0.0f, 0.0f,
        0.0f, s.Y, 0.0f, 0.0f,
        0.0f, 0.0f, s.Z, 0.0f,
        0.0f, 0.0f, 0.0f, 1.0f);

    public static Float4x4 RotationX(float radians)
    {
        float c = Math.Cos(radians);
        float s = Math.Sin(radians);
        return new Float4x4(
            1.0f, 0.0f, 0.0f, 0.0f,
            0.0f, c, s, 0.0f,
            0.0f, -s, c, 0.0f,
            0.0f, 0.0f, 0.0f, 1.0f);
    }

    public static Float4x4 RotationY(float radians)
    {
        float c = Math.Cos(radians);
        float s = Math.Sin(radians);
        return new Float4x4(
            c, 0.0f, -s, 0.0f,
            0.0f, 1.0f, 0.0f, 0.0f,
            s, 0.0f, c, 0.0f,
            0.0f, 0.0f, 0.0f, 1.0f);
    }

    public static Float4x4 RotationZ(float radians)
    {
        float c = Math.Cos(radians);
        float s = Math.Sin(radians);
        return new Float4x4(
            c, s, 0.0f, 0.0f,
            -s, c, 0.0f, 0.0f,
            0.0f, 0.0f, 1.0f, 0.0f,
            0.0f, 0.0f, 0.0f, 1.0f);
    }

    /// Right-handed perspective, REVERSE-Z: NDC z in [0, 1] with the NEAR plane at 1 and the FAR
    /// plane at 0, the engine's one depth convention (see Projection). With a float depth buffer
    /// this spends the float's precision where a perspective divide starves it, far away: the
    /// resolvable depth step grows linearly with distance instead of quadratically. Derivation,
    /// row vector, view z negative forward (ze = -d):
    /// ndc = n (f - d) / ((f - n) d), so z' = ze * n/(f-n) + n f/(f-n) and w' = -ze.
    public static Float4x4 PerspectiveFovRH(
        float fovYRadians, float aspect, float zNear, float zFar)
    {
        float yScale = 1.0f / Math.Tan(fovYRadians * 0.5f);
        float xScale = yScale / aspect;
        float zRange = zNear / (zFar - zNear);
        return new Float4x4(
            xScale, 0.0f, 0.0f, 0.0f,
            0.0f, yScale, 0.0f, 0.0f,
            0.0f, 0.0f, zRange, -1.0f,
            0.0f, 0.0f, zFar * zRange, 0.0f);
    }

    /// Right-handed orthographic, REVERSE-Z (near to 1, far to 0), the same convention as the
    /// perspective builder so shadow cascades, thumbnails and the camera share one depth reading:
    /// ndc = (f - d) / (f - n), so z' = ze / (f - n) + f / (f - n).
    public static Float4x4 OrthographicRH(float width, float height, float zNear, float zFar)
    {
        float zRange = 1.0f / (zFar - zNear);
        return new Float4x4(
            2.0f / width, 0.0f, 0.0f, 0.0f,
            0.0f, 2.0f / height, 0.0f, 0.0f,
            0.0f, 0.0f, zRange, 0.0f,
            0.0f, 0.0f, zFar * zRange, 1.0f);
    }

    public static Float4x4 LookAtRH(Float3 eye, Float3 target, Float3 up)
    {
        Float3 zAxis = Math.Normalized(eye - target);   // the camera looks down -z
        Float3 xAxis = Math.Normalized(Math.Cross(up, zAxis));
        Float3 yAxis = Math.Cross(zAxis, xAxis);
        return new Float4x4(
            xAxis.X, yAxis.X, zAxis.X, 0.0f,
            xAxis.Y, yAxis.Y, zAxis.Y, 0.0f,
            xAxis.Z, yAxis.Z, zAxis.Z, 0.0f,
            -Math.Dot(xAxis, eye), -Math.Dot(yAxis, eye), -Math.Dot(zAxis, eye), 1.0f);
    }

    public static Float4x4 operator *(in Float4x4 a, in Float4x4 b)
    {
        Float4x4 result = default;
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                float sum = 0.0f;
                for (int k = 0; k < 4; k++)
                {
                    sum += a.M[row][k] * b.M[k][col];
                }

                result.M[row][col] = sum;
            }
        }

        return result;
    }

    /// Row-vector transform: v' = v * M.
    public static Float4 operator *(Float4 v, in Float4x4 m) => new Float4(
        (v.X * m.M[0][0]) + (v.Y * m.M[1][0]) + (v.Z * m.M[2][0]) + (v.W * m.M[3][0]),
        (v.X * m.M[0][1]) + (v.Y * m.M[1][1]) + (v.Z * m.M[2][1]) + (v.W * m.M[3][1]),
        (v.X * m.M[0][2]) + (v.Y * m.M[1][2]) + (v.Z * m.M[2][2]) + (v.W * m.M[3][2]),
        (v.X * m.M[0][3]) + (v.Y * m.M[1][3]) + (v.Z * m.M[2][3]) + (v.W * m.M[3][3]));

    /// Exact element-wise equality, for an identity fast path.
    public readonly bool Equals(Float4x4 other)
    {
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                if (M[row][col] != other.M[row][col])
                {
                    return false;
                }
            }
        }

        return true;
    }

    public override readonly bool Equals(object? obj) => obj is Float4x4 other && Equals(other);

    public override readonly int GetHashCode()
    {
        HashCode hash = default;
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                hash.Add(M[row][col]);
            }
        }

        return hash.ToHashCode();
    }

    public static bool operator ==(in Float4x4 a, in Float4x4 b) => a.Equals(b);

    public static bool operator !=(in Float4x4 a, in Float4x4 b) => !a.Equals(b);
}

/// Float4x4's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    public static Float4x4 Transpose(in Float4x4 a)
    {
        Float4x4 result = default;
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                result.M[row][col] = a.M[col][row];
            }
        }

        return result;
    }

    /// Transforms a position: implicit w = 1, so translation applies.
    public static Float3 TransformPoint(Float3 p, in Float4x4 m) => new Float3(
        (p.X * m.M[0][0]) + (p.Y * m.M[1][0]) + (p.Z * m.M[2][0]) + m.M[3][0],
        (p.X * m.M[0][1]) + (p.Y * m.M[1][1]) + (p.Z * m.M[2][1]) + m.M[3][1],
        (p.X * m.M[0][2]) + (p.Y * m.M[1][2]) + (p.Z * m.M[2][2]) + m.M[3][2]);

    /// Transforms a direction: implicit w = 0, so translation is ignored.
    public static Float3 TransformDirection(Float3 d, in Float4x4 m) => new Float3(
        (d.X * m.M[0][0]) + (d.Y * m.M[1][0]) + (d.Z * m.M[2][0]),
        (d.X * m.M[0][1]) + (d.Y * m.M[1][1]) + (d.Z * m.M[2][1]),
        (d.X * m.M[0][2]) + (d.Y * m.M[1][2]) + (d.Z * m.M[2][2]));

    /// Transforms a 2D position held in a 4x4 affine transform: implicit z = 0, w = 1, translation
    /// applies, and the result projects back to 2D.
    public static Float2 TransformPoint2D(Float2 p, in Float4x4 m) => new Float2(
        (p.X * m.M[0][0]) + (p.Y * m.M[1][0]) + m.M[3][0],
        (p.X * m.M[0][1]) + (p.Y * m.M[1][1]) + m.M[3][1]);

    public static bool NearlyEqual(in Float4x4 a, in Float4x4 b, float epsilon = Epsilon)
    {
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                if (!NearlyEqual(a.M[row][col], b.M[row][col], epsilon))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public static float Determinant(in Float4x4 mat)
    {
        ReadOnlySpan<float> m = mat.AsReadOnlySpan();
        float s0 = (m[0] * m[5]) - (m[1] * m[4]);
        float s1 = (m[0] * m[6]) - (m[2] * m[4]);
        float s2 = (m[0] * m[7]) - (m[3] * m[4]);
        float s3 = (m[1] * m[6]) - (m[2] * m[5]);
        float s4 = (m[1] * m[7]) - (m[3] * m[5]);
        float s5 = (m[2] * m[7]) - (m[3] * m[6]);
        float c5 = (m[10] * m[15]) - (m[11] * m[14]);
        float c4 = (m[9] * m[15]) - (m[11] * m[13]);
        float c3 = (m[9] * m[14]) - (m[10] * m[13]);
        float c2 = (m[8] * m[15]) - (m[11] * m[12]);
        float c1 = (m[8] * m[14]) - (m[10] * m[12]);
        float c0 = (m[8] * m[13]) - (m[9] * m[12]);
        return (s0 * c5) - (s1 * c4) + (s2 * c3) + (s3 * c2) - (s4 * c1) + (s5 * c0);
    }

    /// Full inverse by adjugate over determinant. Returns Identity for a singular matrix rather
    /// than producing infinities.
    ///
    /// The Beef held the adjugate in a `float[16]` local, which is stack storage there; a
    /// stackalloc span is the counterpart, so this allocates nothing either.
    public static Float4x4 Inverse(in Float4x4 mat)
    {
        ReadOnlySpan<float> m = mat.AsReadOnlySpan();
        Span<float> inv = stackalloc float[16];

        inv[0] = (m[5] * m[10] * m[15]) - (m[5] * m[11] * m[14]) - (m[9] * m[6] * m[15]) +
            (m[9] * m[7] * m[14]) + (m[13] * m[6] * m[11]) - (m[13] * m[7] * m[10]);
        inv[4] = -(m[4] * m[10] * m[15]) + (m[4] * m[11] * m[14]) + (m[8] * m[6] * m[15]) -
            (m[8] * m[7] * m[14]) - (m[12] * m[6] * m[11]) + (m[12] * m[7] * m[10]);
        inv[8] = (m[4] * m[9] * m[15]) - (m[4] * m[11] * m[13]) - (m[8] * m[5] * m[15]) +
            (m[8] * m[7] * m[13]) + (m[12] * m[5] * m[11]) - (m[12] * m[7] * m[9]);
        inv[12] = -(m[4] * m[9] * m[14]) + (m[4] * m[10] * m[13]) + (m[8] * m[5] * m[14]) -
            (m[8] * m[6] * m[13]) - (m[12] * m[5] * m[10]) + (m[12] * m[6] * m[9]);
        inv[1] = -(m[1] * m[10] * m[15]) + (m[1] * m[11] * m[14]) + (m[9] * m[2] * m[15]) -
            (m[9] * m[3] * m[14]) - (m[13] * m[2] * m[11]) + (m[13] * m[3] * m[10]);
        inv[5] = (m[0] * m[10] * m[15]) - (m[0] * m[11] * m[14]) - (m[8] * m[2] * m[15]) +
            (m[8] * m[3] * m[14]) + (m[12] * m[2] * m[11]) - (m[12] * m[3] * m[10]);
        inv[9] = -(m[0] * m[9] * m[15]) + (m[0] * m[11] * m[13]) + (m[8] * m[1] * m[15]) -
            (m[8] * m[3] * m[13]) - (m[12] * m[1] * m[11]) + (m[12] * m[3] * m[9]);
        inv[13] = (m[0] * m[9] * m[14]) - (m[0] * m[10] * m[13]) - (m[8] * m[1] * m[14]) +
            (m[8] * m[2] * m[13]) + (m[12] * m[1] * m[10]) - (m[12] * m[2] * m[9]);
        inv[2] = (m[1] * m[6] * m[15]) - (m[1] * m[7] * m[14]) - (m[5] * m[2] * m[15]) +
            (m[5] * m[3] * m[14]) + (m[13] * m[2] * m[7]) - (m[13] * m[3] * m[6]);
        inv[6] = -(m[0] * m[6] * m[15]) + (m[0] * m[7] * m[14]) + (m[4] * m[2] * m[15]) -
            (m[4] * m[3] * m[14]) - (m[12] * m[2] * m[7]) + (m[12] * m[3] * m[6]);
        inv[10] = (m[0] * m[5] * m[15]) - (m[0] * m[7] * m[13]) - (m[4] * m[1] * m[15]) +
            (m[4] * m[3] * m[13]) + (m[12] * m[1] * m[7]) - (m[12] * m[3] * m[5]);
        inv[14] = -(m[0] * m[5] * m[14]) + (m[0] * m[6] * m[13]) + (m[4] * m[1] * m[14]) -
            (m[4] * m[2] * m[13]) - (m[12] * m[1] * m[6]) + (m[12] * m[2] * m[5]);
        inv[3] = -(m[1] * m[6] * m[11]) + (m[1] * m[7] * m[10]) + (m[5] * m[2] * m[11]) -
            (m[5] * m[3] * m[10]) - (m[9] * m[2] * m[7]) + (m[9] * m[3] * m[6]);
        inv[7] = (m[0] * m[6] * m[11]) - (m[0] * m[7] * m[10]) - (m[4] * m[2] * m[11]) +
            (m[4] * m[3] * m[10]) + (m[8] * m[2] * m[7]) - (m[8] * m[3] * m[6]);
        inv[11] = -(m[0] * m[5] * m[11]) + (m[0] * m[7] * m[9]) + (m[4] * m[1] * m[11]) -
            (m[4] * m[3] * m[9]) - (m[8] * m[1] * m[7]) + (m[8] * m[3] * m[5]);
        inv[15] = (m[0] * m[5] * m[10]) - (m[0] * m[6] * m[9]) - (m[4] * m[1] * m[10]) +
            (m[4] * m[2] * m[9]) + (m[8] * m[1] * m[6]) - (m[8] * m[2] * m[5]);

        float det = (m[0] * inv[0]) + (m[1] * inv[4]) + (m[2] * inv[8]) + (m[3] * inv[12]);
        if (NearlyZero(det))
        {
            return Float4x4.Identity();
        }

        float invDet = 1.0f / det;
        Float4x4 result = default;
        Span<float> outp = result.AsSpan();
        for (int i = 0; i < 16; i++)
        {
            outp[i] = inv[i] * invDet;
        }

        return result;
    }
}
