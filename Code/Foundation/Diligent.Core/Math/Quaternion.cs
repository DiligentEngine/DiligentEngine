using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Unit quaternion rotation, stored (X, Y, Z, W).
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Quaternion : IEquatable<Quaternion>
{
    public float X;
    public float Y;
    public float Z;
    public float W;

    /// Identity, which is what the Beef's field initialisers gave a default constructed one.
    /// A `default(Quaternion)` is NOT that: it is all zeros, which is not a rotation at all.
    /// Inverse and Normalized both answer Identity for it rather than dividing by zero.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Quaternion()
    {
        X = 0.0f;
        Y = 0.0f;
        Z = 0.0f;
        W = 1.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Quaternion(float x, float y, float z, float w)
    {
        X = x;
        Y = y;
        Z = z;
        W = w;
    }

    public static readonly Quaternion Identity = new Quaternion(0.0f, 0.0f, 0.0f, 1.0f);

    public static Quaternion FromAxisAngle(Float3 axis, float radians)
    {
        float half = radians * 0.5f;
        float s = Math.Sin(half);
        Float3 a = Math.Normalized(axis);
        return new Quaternion(a.X * s, a.Y * s, a.Z * s, Math.Cos(half));
    }

    /// Hamilton product: applies b, then a, to a vector.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Quaternion operator *(Quaternion a, Quaternion b) => new Quaternion(
        (a.W * b.X) + (a.X * b.W) + (a.Y * b.Z) - (a.Z * b.Y),
        (a.W * b.Y) - (a.X * b.Z) + (a.Y * b.W) + (a.Z * b.X),
        (a.W * b.Z) + (a.X * b.Y) - (a.Y * b.X) + (a.Z * b.W),
        (a.W * b.W) - (a.X * b.X) - (a.Y * b.Y) - (a.Z * b.Z));

    /// Exact, component by component. The Beef had no equality operator on this type at all,
    /// only NearlyEqual, which is what rotation code should compare with; these exist because
    /// C# warns on a value type that does not carry them, and because `==` on two quaternions
    /// that name the same orientation can still be false (q and -q are the same rotation).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Equals(Quaternion other) =>
        X == other.X && Y == other.Y && Z == other.Z && W == other.W;

    public override readonly bool Equals(object? obj) => obj is Quaternion other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(X, Y, Z, W);

    public static bool operator ==(Quaternion a, Quaternion b) => a.Equals(b);

    public static bool operator !=(Quaternion a, Quaternion b) => !a.Equals(b);

    [MayAlloc("A string is the whole of what it returns, and it is for a log line or a "
        + "debugger, not for a loop.")]
    public override readonly string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({X}, {Y}, {Z}, {W})");
}

/// Quaternion's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    public static Quaternion Conjugate(Quaternion q) => new Quaternion(-q.X, -q.Y, -q.Z, q.W);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Quaternion a, Quaternion b) =>
        (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);

    /// General inverse, conjugate over the squared length. Equals the conjugate for a unit
    /// quaternion.
    public static Quaternion Inverse(Quaternion q)
    {
        float lengthSq = Dot(q, q);
        if (lengthSq <= Epsilon * Epsilon)
        {
            return Quaternion.Identity;
        }

        float inv = 1.0f / lengthSq;
        return new Quaternion(-q.X * inv, -q.Y * inv, -q.Z * inv, q.W * inv);
    }

    public static Quaternion Normalized(Quaternion q)
    {
        float lengthSq = Dot(q, q);
        if (lengthSq <= Epsilon * Epsilon)
        {
            return Quaternion.Identity;
        }

        float inv = 1.0f / Sqrt(lengthSq);
        return new Quaternion(q.X * inv, q.Y * inv, q.Z * inv, q.W * inv);
    }

    public static Float3 RotateVector(Quaternion q, Float3 v)
    {
        Float3 u = new Float3(q.X, q.Y, q.Z);
        float s = q.W;
        return (u * (2.0f * Dot(u, v)))
            + (v * ((s * s) - Dot(u, u)))
            + (Cross(u, v) * (2.0f * s));
    }

    public static bool NearlyEqual(Quaternion a, Quaternion b, float epsilon = Epsilon) =>
        NearlyEqual(a.X, b.X, epsilon)
        && NearlyEqual(a.Y, b.Y, epsilon)
        && NearlyEqual(a.Z, b.Z, epsilon)
        && NearlyEqual(a.W, b.W, epsilon);

    /// Spherical linear interpolation along the shortest arc; the result is unit.
    public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
    {
        float cosTheta = Dot(a, b);
        if (cosTheta < 0.0f)   // shortest path
        {
            b = new Quaternion(-b.X, -b.Y, -b.Z, -b.W);
            cosTheta = -cosTheta;
        }

        if (cosTheta > 0.9995f) // nearly parallel: lerp and normalize
        {
            return Normalized(new Quaternion(
                a.X + ((b.X - a.X) * t),
                a.Y + ((b.Y - a.Y) * t),
                a.Z + ((b.Z - a.Z) * t),
                a.W + ((b.W - a.W) * t)));
        }

        float theta0 = Acos(cosTheta);
        float theta = theta0 * t;
        float sinTheta = Sin(theta);
        float sinTheta0 = Sin(theta0);
        float s1 = sinTheta / sinTheta0;
        float s0 = Cos(theta) - (cosTheta * s1);
        return new Quaternion(
            (a.X * s0) + (b.X * s1),
            (a.Y * s0) + (b.Y * s1),
            (a.Z * s0) + (b.Z * s1),
            (a.W * s0) + (b.W * s1));
    }

    /// Rotation matrix for a unit quaternion, row-vector convention, XNA layout.
    public static Float4x4 RotationMatrix(Quaternion q)
    {
        float xx = q.X * q.X;
        float yy = q.Y * q.Y;
        float zz = q.Z * q.Z;
        float xy = q.X * q.Y;
        float xz = q.X * q.Z;
        float yz = q.Y * q.Z;
        float wx = q.W * q.X;
        float wy = q.W * q.Y;
        float wz = q.W * q.Z;
        return new Float4x4(
            1.0f - (2.0f * (yy + zz)), 2.0f * (xy + wz), 2.0f * (xz - wy), 0.0f,
            2.0f * (xy - wz), 1.0f - (2.0f * (xx + zz)), 2.0f * (yz + wx), 0.0f,
            2.0f * (xz + wy), 2.0f * (yz - wx), 1.0f - (2.0f * (xx + yy)), 0.0f,
            0.0f, 0.0f, 0.0f, 1.0f);
    }

    /// Yaw (Y), pitch (X), roll (Z) in radians. XNA convention: q = qY * qX * qZ.
    public static Quaternion FromYawPitchRoll(float yaw, float pitch, float roll)
    {
        float sr = Sin(roll * 0.5f);
        float cr = Cos(roll * 0.5f);
        float sp = Sin(pitch * 0.5f);
        float cp = Cos(pitch * 0.5f);
        float sy = Sin(yaw * 0.5f);
        float cy = Cos(yaw * 0.5f);
        return new Quaternion(
            (cy * sp * cr) + (sy * cp * sr),
            (sy * cp * cr) - (cy * sp * sr),
            (cy * cp * sr) - (sy * sp * cr),
            (cy * cp * cr) + (sy * sp * sr));
    }

    /// FromYawPitchRoll's inverse, pitch clamped to plus or minus 90 degrees. At the gimbal poles
    /// yaw and roll are not unique. This is the editor's rotation-as-euler seam.
    public static void ToYawPitchRoll(
        Quaternion q, out float yaw, out float pitch, out float roll)
    {
        pitch = Asin(Clamp(2.0f * ((q.W * q.X) - (q.Y * q.Z)), -1.0f, 1.0f));
        yaw = Atan2(
            2.0f * ((q.W * q.Y) + (q.X * q.Z)),
            1.0f - (2.0f * ((q.X * q.X) + (q.Y * q.Y))));
        roll = Atan2(
            2.0f * ((q.W * q.Z) + (q.X * q.Y)),
            1.0f - (2.0f * ((q.X * q.X) + (q.Z * q.Z))));
    }

    /// RotationMatrix's inverse: the unit quaternion of a pure rotation matrix, using Shepperd's
    /// method over the trace and the dominant diagonal element.
    public static Quaternion QuaternionFromRotationMatrix(in Float4x4 m)
    {
        float trace = m.M[0][0] + m.M[1][1] + m.M[2][2];
        Quaternion result = default;
        if (trace > 0.0f)
        {
            float s = Sqrt(trace + 1.0f);
            result.W = s * 0.5f;
            s = 0.5f / s;
            result.X = (m.M[1][2] - m.M[2][1]) * s;
            result.Y = (m.M[2][0] - m.M[0][2]) * s;
            result.Z = (m.M[0][1] - m.M[1][0]) * s;
        }
        else if ((m.M[0][0] >= m.M[1][1]) && (m.M[0][0] >= m.M[2][2]))
        {
            float s = Sqrt(1.0f + m.M[0][0] - m.M[1][1] - m.M[2][2]);
            float invS = 0.5f / s;
            result.X = 0.5f * s;
            result.Y = (m.M[0][1] + m.M[1][0]) * invS;
            result.Z = (m.M[0][2] + m.M[2][0]) * invS;
            result.W = (m.M[1][2] - m.M[2][1]) * invS;
        }
        else if (m.M[1][1] > m.M[2][2])
        {
            float s = Sqrt(1.0f + m.M[1][1] - m.M[0][0] - m.M[2][2]);
            float invS = 0.5f / s;
            result.X = (m.M[1][0] + m.M[0][1]) * invS;
            result.Y = 0.5f * s;
            result.Z = (m.M[2][1] + m.M[1][2]) * invS;
            result.W = (m.M[2][0] - m.M[0][2]) * invS;
        }
        else
        {
            float s = Sqrt(1.0f + m.M[2][2] - m.M[0][0] - m.M[1][1]);
            float invS = 0.5f / s;
            result.X = (m.M[2][0] + m.M[0][2]) * invS;
            result.Y = (m.M[2][1] + m.M[1][2]) * invS;
            result.Z = 0.5f * s;
            result.W = (m.M[0][1] - m.M[1][0]) * invS;
        }

        return result;
    }

    /// TRS decompose of a row-vector S*R*T matrix: translation from row 3, per-axis scale from the
    /// basis row lengths, rotation from the normalized basis. Returns false with identity outputs
    /// when a scale axis is zero, since the rotation is then unrecoverable. A mirrored matrix
    /// lands the sign on an arbitrary axis.
    public static bool Decompose(
        in Float4x4 m, out Float3 translation, out Quaternion rotation, out Float3 scale)
    {
        translation = new Float3(m.M[3][0], m.M[3][1], m.M[3][2]);

        scale = new Float3(
            Sqrt((m.M[0][0] * m.M[0][0]) + (m.M[0][1] * m.M[0][1]) + (m.M[0][2] * m.M[0][2])),
            Sqrt((m.M[1][0] * m.M[1][0]) + (m.M[1][1] * m.M[1][1]) + (m.M[1][2] * m.M[1][2])),
            Sqrt((m.M[2][0] * m.M[2][0]) + (m.M[2][1] * m.M[2][1]) + (m.M[2][2] * m.M[2][2])));

        if ((scale.X == 0.0f) || (scale.Y == 0.0f) || (scale.Z == 0.0f))
        {
            scale = Float3.One;
            rotation = Quaternion.Identity;
            return false;
        }

        // A mirrored basis has a negative determinant and cannot be a pure rotation, so one axis
        // takes the sign.
        float det =
            (m.M[0][0] * ((m.M[1][1] * m.M[2][2]) - (m.M[1][2] * m.M[2][1])))
            - (m.M[0][1] * ((m.M[1][0] * m.M[2][2]) - (m.M[1][2] * m.M[2][0])))
            + (m.M[0][2] * ((m.M[1][0] * m.M[2][1]) - (m.M[1][1] * m.M[2][0])));
        if (det < 0.0f)
        {
            scale.Z = -scale.Z;
        }

        Float4x4 r = Float4x4.Identity();
        for (int c = 0; c < 3; c++)
        {
            r.M[0][c] = m.M[0][c] / scale.X;
            r.M[1][c] = m.M[1][c] / scale.Y;
            r.M[2][c] = m.M[2][c] / scale.Z;
        }

        rotation = QuaternionFromRotationMatrix(r);
        return true;
    }
}
