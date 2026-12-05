using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// 3x3 row-major matrix under the row-vector convention: rotation and normal matrices.
///
/// Element access is a two-argument indexer, M[row, col]. The storage is reachable as M[row][col]
/// as well, which is what the Beef's `float[3][3]` gave and what its call sites use.
[StructLayout(LayoutKind.Sequential)]
public struct Float3x3
{
    /// One row: three floats, laid out contiguously.
    [InlineArray(3)]
    public struct Row
    {
        private float _element0;
    }

    /// Three rows, so the whole thing is nine contiguous floats, 36 bytes, as Beef's
    /// `float[3][3]` and Raptor's `f32 m[3][3]` are.
    [InlineArray(3)]
    public struct RowSet
    {
        private Row _element0;
    }

    public RowSet M;

    /// Row-major, reading left to right and top to bottom.
    public Float3x3(
        float m00, float m01, float m02,
        float m10, float m11, float m12,
        float m20, float m21, float m22)
    {
        M[0][0] = m00;
        M[0][1] = m01;
        M[0][2] = m02;
        M[1][0] = m10;
        M[1][1] = m11;
        M[1][2] = m12;
        M[2][0] = m20;
        M[2][1] = m21;
        M[2][2] = m22;
    }

    public float this[int row, int col]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly get
        {
            Debug.Assert((row >= 0) && (row < 3) && (col >= 0) && (col < 3));
            return M[row][col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            Debug.Assert((row >= 0) && (row < 3) && (col >= 0) && (col < 3));
            M[row][col] = value;
        }
    }

    /// A method, not a property, as the Beef and Raptor both have it.
    public static Float3x3 Identity() => new Float3x3(
        1.0f, 0.0f, 0.0f,
        0.0f, 1.0f, 0.0f,
        0.0f, 0.0f, 1.0f);

    /// The upper-left 3x3 of a Float4x4: the rotation and scale part, dropping translation.
    public static Float3x3 FromMat4(in Float4x4 mat) => new Float3x3(
        mat.M[0][0], mat.M[0][1], mat.M[0][2],
        mat.M[1][0], mat.M[1][1], mat.M[1][2],
        mat.M[2][0], mat.M[2][1], mat.M[2][2]);

    public static Float3x3 operator *(in Float3x3 a, in Float3x3 b)
    {
        Float3x3 result = default;
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                float sum = 0.0f;
                for (int k = 0; k < 3; k++)
                {
                    sum += a.M[row][k] * b.M[k][col];
                }

                result.M[row][col] = sum;
            }
        }

        return result;
    }

    /// Row-vector transform: v' = v * M.
    public static Float3 operator *(Float3 v, in Float3x3 m) => new Float3(
        (v.X * m.M[0][0]) + (v.Y * m.M[1][0]) + (v.Z * m.M[2][0]),
        (v.X * m.M[0][1]) + (v.Y * m.M[1][1]) + (v.Z * m.M[2][1]),
        (v.X * m.M[0][2]) + (v.Y * m.M[1][2]) + (v.Z * m.M[2][2]));
}

/// Float3x3's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    public static Float3x3 Transpose(in Float3x3 a)
    {
        Float3x3 result = default;
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                result.M[row][col] = a.M[col][row];
            }
        }

        return result;
    }

    public static float Determinant(in Float3x3 m) =>
        (m.M[0][0] * ((m.M[1][1] * m.M[2][2]) - (m.M[1][2] * m.M[2][1])))
        - (m.M[0][1] * ((m.M[1][0] * m.M[2][2]) - (m.M[1][2] * m.M[2][0])))
        + (m.M[0][2] * ((m.M[1][0] * m.M[2][1]) - (m.M[1][1] * m.M[2][0])));

    /// Adjugate over determinant. Returns Identity when singular.
    public static Float3x3 Inverse(in Float3x3 m)
    {
        float det = Determinant(m);
        if (NearlyZero(det))
        {
            return Float3x3.Identity();
        }

        float invDet = 1.0f / det;

        Float3x3 result = default;
        result.M[0][0] = ((m.M[1][1] * m.M[2][2]) - (m.M[1][2] * m.M[2][1])) * invDet;
        result.M[0][1] = ((m.M[0][2] * m.M[2][1]) - (m.M[0][1] * m.M[2][2])) * invDet;
        result.M[0][2] = ((m.M[0][1] * m.M[1][2]) - (m.M[0][2] * m.M[1][1])) * invDet;
        result.M[1][0] = ((m.M[1][2] * m.M[2][0]) - (m.M[1][0] * m.M[2][2])) * invDet;
        result.M[1][1] = ((m.M[0][0] * m.M[2][2]) - (m.M[0][2] * m.M[2][0])) * invDet;
        result.M[1][2] = ((m.M[0][2] * m.M[1][0]) - (m.M[0][0] * m.M[1][2])) * invDet;
        result.M[2][0] = ((m.M[1][0] * m.M[2][1]) - (m.M[1][1] * m.M[2][0])) * invDet;
        result.M[2][1] = ((m.M[0][1] * m.M[2][0]) - (m.M[0][0] * m.M[2][1])) * invDet;
        result.M[2][2] = ((m.M[0][0] * m.M[1][1]) - (m.M[0][1] * m.M[1][0])) * invDet;
        return result;
    }

    public static bool NearlyEqual(in Float3x3 a, in Float3x3 b, float epsilon = Epsilon)
    {
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                if (!NearlyEqual(a.M[row][col], b.M[row][col], epsilon))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
