using System;
using Diligent.Core;

namespace Diligent.GUI;

/// A 2D affine transform, the primitive Transformable composes and hands to the VG backed
/// DrawContext. Stored as 6 floats in column-vector affine form (eepp/SFML style):
///
///     | a  c  tx |          x' = a*x + c*y + tx
///     | b  d  ty |          y' = b*x + d*y + ty
///     | 0  0  1  |
///
/// ToMatrix lays those into a Float4x4 in the exact convention VG's TransformPoint2D reads
/// (row vectors, translation in row 3), so a subtree transform feeds DrawContext losslessly and
/// rotation matches Float4x4's. Derived from eepp's Transform; angles are RADIANS (VG's
/// convention, not eepp's degrees).
///
/// ONE DIVERGENCE, in the composers. The Beef's Combine, Translate, Rotate and Scale each mutated
/// the transform and returned `ref this` so calls could chain, as its tests did
/// (`t.Translate(10, 0).Scale(2, 2)`). A C# struct method cannot return a reference to itself, so
/// they return nothing and a chain becomes successive statements, which applies exactly the same
/// mutations in the same order to the same value. Returning a Transform2D BY VALUE would have
/// kept the chain's spelling and broken its meaning, the second call composing into a copy that
/// is then discarded, so the spelling is what gives way here.
public struct Transform2D : IEquatable<Transform2D>
{
    // Column-vector affine coefficients (see above).
    public float A = 1.0f;
    public float B = 0.0f;
    public float C = 0.0f;
    public float D = 1.0f;
    public float Tx = 0.0f;
    public float Ty = 0.0f;

    public Transform2D()
    {
    }

    public Transform2D(float a, float b, float c, float d, float tx, float ty)
    {
        A = a;
        B = b;
        C = c;
        D = d;
        Tx = tx;
        Ty = ty;
    }

    public static Transform2D Identity => new Transform2D();

    public readonly bool IsIdentity =>
        (A == 1.0f) && (B == 0.0f) && (C == 0.0f) && (D == 1.0f) && (Tx == 0.0f) && (Ty == 0.0f);

    /// p' = a * (b * p): the result applies b first, then a.
    public static Transform2D Multiply(Transform2D a, Transform2D b) => new Transform2D(
        (a.A * b.A) + (a.C * b.B),
        (a.B * b.A) + (a.D * b.B),
        (a.A * b.C) + (a.C * b.D),
        (a.B * b.C) + (a.D * b.D),
        (a.A * b.Tx) + (a.C * b.Ty) + a.Tx,
        (a.B * b.Tx) + (a.D * b.Ty) + a.Ty);

    public static Transform2D operator *(Transform2D a, Transform2D b) => Multiply(a, b);

    public static bool operator ==(Transform2D l, Transform2D r) =>
        (l.A == r.A) && (l.B == r.B) && (l.C == r.C) && (l.D == r.D) && (l.Tx == r.Tx)
        && (l.Ty == r.Ty);

    public static bool operator !=(Transform2D l, Transform2D r) => !(l == r);

    /// Each coefficient within `epsilon` of the other's.
    ///
    /// A static method on the type, where the Beef had a free function in a `static { }` block:
    /// C# has no free functions, and this is where a reader looks for it.
    public static bool NearlyEqual(Transform2D x, Transform2D y,
        float epsilon = Diligent.Core.Math.Epsilon) =>
        (System.Math.Abs(x.A - y.A) <= epsilon) && (System.Math.Abs(x.B - y.B) <= epsilon)
        && (System.Math.Abs(x.C - y.C) <= epsilon) && (System.Math.Abs(x.D - y.D) <= epsilon)
        && (System.Math.Abs(x.Tx - y.Tx) <= epsilon)
        && (System.Math.Abs(x.Ty - y.Ty) <= epsilon);

    // ---- point and rect application ----

    public readonly Float2 TransformPoint(Float2 p) =>
        new Float2((A * p.X) + (C * p.Y) + Tx, (B * p.X) + (D * p.Y) + Ty);

    public readonly Float2 TransformPoint(float px, float py) =>
        new Float2((A * px) + (C * py) + Tx, (B * px) + (D * py) + Ty);

    /// The axis-aligned bounding box of the four transformed corners.
    public readonly Rect TransformRect(Rect r)
    {
        Float2 p0 = TransformPoint(r.Left, r.Top);
        Float2 p1 = TransformPoint(r.Right, r.Top);
        Float2 p2 = TransformPoint(r.Left, r.Bottom);
        Float2 p3 = TransformPoint(r.Right, r.Bottom);
        float minX = Min4(p0.X, p1.X, p2.X, p3.X);
        float maxX = Max4(p0.X, p1.X, p2.X, p3.X);
        float minY = Min4(p0.Y, p1.Y, p2.Y, p3.Y);
        float maxY = Max4(p0.Y, p1.Y, p2.Y, p3.Y);
        return new Rect(minX, minY, maxX - minX, maxY - minY);
    }

    // ---- composition ----

    /// this = this * rhs (post-multiply, eepp's Transform::combine): applying the result to p
    /// equals this.TransformPoint(rhs.TransformPoint(p)).
    public void Combine(Transform2D r) => this = Multiply(this, r);

    public void Translate(float x, float y) =>
        Combine(new Transform2D(1.0f, 0.0f, 0.0f, 1.0f, x, y));

    public void Translate(Float2 offset) => Translate(offset.X, offset.Y);

    public void Rotate(float radians)
    {
        float cs = MathF.Cos(radians);
        float sn = MathF.Sin(radians);
        Combine(new Transform2D(cs, sn, -sn, cs, 0.0f, 0.0f));
    }

    public void Rotate(float radians, float centerX, float centerY)
    {
        float cs = MathF.Cos(radians);
        float sn = MathF.Sin(radians);
        Combine(new Transform2D(cs, sn, -sn, cs,
            (centerX * (1.0f - cs)) + (centerY * sn),
            (-centerX * sn) + (centerY * (1.0f - cs))));
    }

    public void Rotate(float radians, Float2 center) => Rotate(radians, center.X, center.Y);

    public void Scale(float sx, float sy) =>
        Combine(new Transform2D(sx, 0.0f, 0.0f, sy, 0.0f, 0.0f));

    public void Scale(Float2 factors) => Scale(factors.X, factors.Y);

    public void Scale(float sx, float sy, float centerX, float centerY) =>
        Combine(new Transform2D(sx, 0.0f, 0.0f, sy, centerX * (1.0f - sx), centerY * (1.0f - sy)));

    public void Scale(Float2 factors, Float2 center) =>
        Scale(factors.X, factors.Y, center.X, center.Y);

    // ---- inverse ----

    /// The inverse, or the identity when this has none.
    public readonly Transform2D GetInverse()
    {
        float det = (A * D) - (C * B);
        if (Diligent.Core.Math.NearlyZero(det))
        {
            return Identity;
        }

        float invDet = 1.0f / det;
        float ia = D * invDet;
        float ic = -C * invDet;
        float ib = -B * invDet;
        float id = A * invDet;
        return new Transform2D(ia, ib, ic, id,
            -((ia * Tx) + (ic * Ty)),
            -((ib * Tx) + (id * Ty)));
    }

    // ---- Float4x4 for the VG DrawContext (row vectors, translation in row 3) ----

    public readonly Float4x4 ToMatrix()
    {
        Float4x4 m = Float4x4.Identity();
        m[0, 0] = A;
        m[0, 1] = B;
        m[1, 0] = C;
        m[1, 1] = D;
        m[3, 0] = Tx;
        m[3, 1] = Ty;
        return m;
    }

    public readonly bool Equals(Transform2D other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is Transform2D other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(A, B, C, D, Tx, Ty);

    private static float Min4(float w, float x, float y, float z)
    {
        float a = (w < x) ? w : x;
        float b = (y < z) ? y : z;
        return (a < b) ? a : b;
    }

    private static float Max4(float w, float x, float y, float z)
    {
        float a = (w > x) ? w : x;
        float b = (y > z) ? y : z;
        return (a > b) ? a : b;
    }
}
