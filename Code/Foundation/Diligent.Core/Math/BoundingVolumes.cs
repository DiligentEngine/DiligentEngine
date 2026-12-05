using System;
using System.Diagnostics;

namespace Diligent.Core;

/// The cross-type bounding volume tests.
///
/// These relate two types apiece, so they have no single home under the one-type-per-file rule and
/// live together here. The types themselves are in Ray, BoundingSphere, BoundingFrustum, AABB and
/// Plane. The Beef wrote them as a namespace-scope static block, which is this partial class.
///
/// Frustum planes point OUTWARD throughout: a volume is inside when it is on the negative side of
/// all six.
public static partial class Math
{
    /// The float comparison tolerance these predicates work to, carried over unchanged so the
    /// ported tests answer exactly as they did.
    public const float BoundsApprox = 1.0e-7f;

    public static bool ApproxZero(float v) => Abs(v) < BoundsApprox;

    public static bool ApproxNonZero(float v) => Abs(v) >= BoundsApprox;

    /// Exact equality counts as true; otherwise it needs both a real gap and the ordering.
    public static bool ApproxGreater(float a, float b) =>
        (a == b) || ((Abs(a - b) >= BoundsApprox) && (a > b));

    public static Float3 ClampVec(Float3 v, Float3 lo, Float3 hi) => Max(Min(v, hi), lo);

    // ---- frustum against sphere ----

    public static ContainmentType Contains(in BoundingFrustum f, BoundingSphere s)
    {
        bool intersects = false;
        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            switch (s.Intersects(f.Planes[i]))
            {
                case PlaneIntersectionType.Front:
                    return ContainmentType.Disjoint;
                case PlaneIntersectionType.Intersecting:
                    intersects = true;
                    break;
                default:
                    break;
            }
        }

        return intersects ? ContainmentType.Intersects : ContainmentType.Contains;
    }

    public static bool Intersects(in BoundingFrustum f, BoundingSphere s) =>
        Contains(f, s) != ContainmentType.Disjoint;

    // ---- AABB helpers ----

    public static AABB BoundingBoxFromSphere(BoundingSphere s)
    {
        Float3 c = new Float3(s.Radius, s.Radius, s.Radius);
        return new AABB(s.Center - c, s.Center + c);
    }

    /// The corner order is part of the contract: index 0 is (min.X, max.Y, max.Z) through to 7
    /// being (min.X, min.Y, min.Z).
    ///
    /// Takes a span where the Beef took `ref Float3[8]`, so a caller can pass a stackalloc, an
    /// inline array or a slice of a larger buffer. The length is asserted rather than encoded in
    /// the type, which is what a fixed-size array parameter gave for free.
    public static void GetCorners(in AABB b, Span<Float3> corners)
    {
        Debug.Assert(corners.Length >= 8);
        corners[0] = new Float3(b.Min.X, b.Max.Y, b.Max.Z);
        corners[1] = new Float3(b.Max.X, b.Max.Y, b.Max.Z);
        corners[2] = new Float3(b.Max.X, b.Min.Y, b.Max.Z);
        corners[3] = new Float3(b.Min.X, b.Min.Y, b.Max.Z);
        corners[4] = new Float3(b.Min.X, b.Max.Y, b.Min.Z);
        corners[5] = new Float3(b.Max.X, b.Max.Y, b.Min.Z);
        corners[6] = new Float3(b.Max.X, b.Min.Y, b.Min.Z);
        corners[7] = new Float3(b.Min.X, b.Min.Y, b.Min.Z);
    }

    /// AABB.Contains already answers this as a bool; this is the ContainmentType form, which
    /// cannot be an overload because only the return type differs.
    public static ContainmentType ContainsCT(in AABB b, Float3 p) =>
        b.Contains(p) ? ContainmentType.Contains : ContainmentType.Disjoint;

    public static PlaneIntersectionType Intersects(in AABB b, Plane plane)
    {
        Float3 pos = new Float3(
            plane.Normal.X >= 0.0f ? b.Min.X : b.Max.X,
            plane.Normal.Y >= 0.0f ? b.Min.Y : b.Max.Y,
            plane.Normal.Z >= 0.0f ? b.Min.Z : b.Max.Z);
        Float3 neg = new Float3(
            plane.Normal.X >= 0.0f ? b.Max.X : b.Min.X,
            plane.Normal.Y >= 0.0f ? b.Max.Y : b.Min.Y,
            plane.Normal.Z >= 0.0f ? b.Max.Z : b.Min.Z);

        if (Dot(plane.Normal, pos) + plane.D > 0.0f)
        {
            return PlaneIntersectionType.Front;
        }

        if (Dot(plane.Normal, neg) + plane.D < 0.0f)
        {
            return PlaneIntersectionType.Back;
        }

        return PlaneIntersectionType.Intersecting;
    }

    public static bool Intersects(in AABB b, BoundingSphere s)
    {
        Float3 clamped = ClampVec(s.Center, b.Min, b.Max);
        return LengthSquared(s.Center - clamped) <= s.Radius * s.Radius;
    }

    /// The transformed bounds that encloses the transformed original: the centre moves and the
    /// extents pick up the absolute row sums.
    public static AABB TransformAABB(in AABB b, in Float4x4 m)
    {
        Float3 c = b.Center();
        Float3 e = b.Extents();
        Float3 nc = new Float3(
            (c.X * m[0, 0]) + (c.Y * m[1, 0]) + (c.Z * m[2, 0]) + m[3, 0],
            (c.X * m[0, 1]) + (c.Y * m[1, 1]) + (c.Z * m[2, 1]) + m[3, 1],
            (c.X * m[0, 2]) + (c.Y * m[1, 2]) + (c.Z * m[2, 2]) + m[3, 2]);
        Float3 ne = new Float3(
            (Abs(m[0, 0]) * e.X) + (Abs(m[1, 0]) * e.Y) + (Abs(m[2, 0]) * e.Z),
            (Abs(m[0, 1]) * e.X) + (Abs(m[1, 1]) * e.Y) + (Abs(m[2, 1]) * e.Z),
            (Abs(m[0, 2]) * e.X) + (Abs(m[1, 2]) * e.Y) + (Abs(m[2, 2]) * e.Z));
        return new AABB(nc - ne, nc + ne);
    }

    // ---- frustum against bounds ----

    public static ContainmentType Contains(in BoundingFrustum f, in AABB b)
    {
        bool intersects = false;
        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            switch (Intersects(b, f.Planes[i]))
            {
                case PlaneIntersectionType.Front:
                    return ContainmentType.Disjoint;
                case PlaneIntersectionType.Intersecting:
                    intersects = true;
                    break;
                default:
                    break;
            }
        }

        return intersects ? ContainmentType.Intersects : ContainmentType.Contains;
    }

    public static bool Intersects(in BoundingFrustum f, in AABB b) =>
        Contains(f, b) != ContainmentType.Disjoint;

    public static ContainmentType ContainsCT(in AABB b, BoundingSphere s)
    {
        Float3 clamped = ClampVec(s.Center, b.Min, b.Max);
        if (s.Radius * s.Radius <= LengthSquared(s.Center - clamped))
        {
            return ContainmentType.Disjoint;
        }

        if ((s.Center.X > b.Max.X - s.Radius) || (s.Center.Y > b.Max.Y - s.Radius) ||
            (s.Center.Z > b.Max.Z - s.Radius) || (b.Min.X + s.Radius > s.Center.X) ||
            (b.Min.Y + s.Radius > s.Center.Y) || (b.Min.Z + s.Radius > s.Center.Z) ||
            (b.Max.X - b.Min.X <= s.Radius) || (b.Max.Y - b.Min.Y <= s.Radius) ||
            (b.Max.Z - b.Min.Z <= s.Radius))
        {
            return ContainmentType.Intersects;
        }

        return ContainmentType.Contains;
    }

    // ---- sphere cross-type ----

    public static bool Intersects(BoundingSphere a, BoundingSphere b)
    {
        float combined = a.Radius + b.Radius;
        return LengthSquared(a.Center - b.Center) <= combined * combined;
    }

    public static bool Intersects(BoundingSphere s, in AABB b) => Intersects(b, s);

    public static bool Intersects(BoundingSphere s, in BoundingFrustum f) => Intersects(f, s);

    public static ContainmentType Contains(BoundingSphere s, in BoundingFrustum f)
    {
        if (!Intersects(f, s))
        {
            return ContainmentType.Disjoint;
        }

        for (int i = 0; i < BoundingFrustum.CornerCount; i++)
        {
            if (s.Contains(f.Corners[i]) == ContainmentType.Disjoint)
            {
                return ContainmentType.Intersects;
            }
        }

        return ContainmentType.Contains;
    }

    /// The Beef had to copy the frustum's corners to a local and build a Span over its address;
    /// an inline array converts to a span directly.
    public static BoundingSphere BoundingSphereFromFrustum(in BoundingFrustum f) =>
        BoundingSphere.FromPoints(f.Corners);

    // ---- ray intersections; false means no hit, and outT is only set on a hit ----

    public static bool Intersects(Ray ray, Plane plane, out float outT)
    {
        outT = 0.0f;
        float nDotDir = Dot(plane.Normal, ray.Direction);
        if (ApproxZero(nDotDir))
        {
            return false;
        }

        float dist = -(Dot(plane.Normal, ray.Position) + plane.D) / nDotDir;
        if (ApproxZero(dist))
        {
            outT = 0.0f;
            return true;
        }

        if (dist < 0.0f)
        {
            return false;
        }

        outT = dist;
        return true;
    }

    public static bool Intersects(Ray ray, BoundingSphere sphere, out float outT)
    {
        outT = 0.0f;
        float r2 = sphere.Radius * sphere.Radius;
        Float3 offset = sphere.Center - ray.Position;
        float offLen2 = LengthSquared(offset);
        if (offLen2 < r2)
        {
            outT = 0.0f;   // the ray starts inside
            return true;
        }

        float toCenter = Dot(ray.Direction, offset);
        if (toCenter < 0.0f)
        {
            return false;
        }

        float toSphere = r2 + (toCenter * toCenter) - offLen2;
        if (toSphere < 0.0f)
        {
            return false;
        }

        outT = toCenter - Sqrt(toSphere);
        return true;
    }

    /// Slab test. The max accumulator takes the LARGER of the candidate exits rather than the
    /// smaller, which is not the textbook form; both source trees do it, and it only feeds the
    /// starts-inside shortcut below, never the returned distance. Left as it is on purpose.
    public static bool Intersects(Ray ray, in AABB bounds, out float outT)
    {
        outT = 0.0f;
        bool hasMin = false;
        bool hasMax = false;
        float mn = 0.0f;
        float mx = 0.0f;

        if (ApproxZero(ray.Direction.X))
        {
            if ((ray.Position.X < bounds.Min.X) || (ray.Position.X > bounds.Max.X))
            {
                return false;
            }
        }
        else
        {
            mn = (bounds.Min.X - ray.Position.X) / ray.Direction.X;
            mx = (bounds.Max.X - ray.Position.X) / ray.Direction.X;
            if (mn > mx)
            {
                (mn, mx) = (mx, mn);
            }

            hasMin = true;
            hasMax = true;
        }

        if (ApproxZero(ray.Direction.Y))
        {
            if ((ray.Position.Y < bounds.Min.Y) || (ray.Position.Y > bounds.Max.Y))
            {
                return false;
            }
        }
        else
        {
            float y0 = (bounds.Min.Y - ray.Position.Y) / ray.Direction.Y;
            float y1 = (bounds.Max.Y - ray.Position.Y) / ray.Direction.Y;
            if (y0 > y1)
            {
                (y0, y1) = (y1, y0);
            }

            if (!hasMin || (y0 > mn))
            {
                mn = y0;
                hasMin = true;
            }

            if (!hasMax || (y1 > mx))
            {
                mx = y1;
                hasMax = true;
            }
        }

        if (ApproxZero(ray.Direction.Z))
        {
            if ((ray.Position.Z < bounds.Min.Z) || (ray.Position.Z > bounds.Max.Z))
            {
                return false;
            }
        }
        else
        {
            float z0 = (bounds.Min.Z - ray.Position.Z) / ray.Direction.Z;
            float z1 = (bounds.Max.Z - ray.Position.Z) / ray.Direction.Z;
            if (z0 > z1)
            {
                (z0, z1) = (z1, z0);
            }

            if (!hasMin || (z0 > mn))
            {
                mn = z0;
                hasMin = true;
            }

            if (!hasMax || (z1 > mx))
            {
                mx = z1;
                hasMax = true;
            }
        }

        if (hasMin && (mn < 0.0f) && (mx > 0.0f))
        {
            outT = 0.0f;
            return true;
        }

        if (mn < 0.0f)
        {
            return false;
        }

        outT = mn;
        return true;
    }

    public static bool Intersects(in BoundingFrustum f, Ray ray, out float outT)
    {
        outT = 0.0f;
        if (f.Contains(ray.Position) == ContainmentType.Contains)
        {
            outT = 0.0f;
            return true;
        }

        float mx = -FloatMax;
        float mn = FloatMax;
        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            Float3 n = f.Planes[i].Normal;
            float dirDotN = Dot(ray.Direction, n);
            float posDotN = Dot(ray.Position, n) + f.Planes[i].D;

            if (ApproxNonZero(dirDotN))
            {
                float value = -posDotN / dirDotN;
                if (dirDotN < 0.0f)
                {
                    if (value > mn)
                    {
                        return false;
                    }

                    if (value > mx)
                    {
                        mx = value;
                    }
                }
                else
                {
                    if (value < mx)
                    {
                        return false;
                    }

                    if (value < mn)
                    {
                        mn = value;
                    }
                }
            }
            else if (posDotN > 0.0f)
            {
                return false;
            }
        }

        float dist = mx >= 0.0f ? mx : mn;
        if (dist < 0.0f)
        {
            return false;
        }

        outT = dist;
        return true;
    }

    public static bool Intersects(Ray ray, in BoundingFrustum f, out float outT) =>
        Intersects(f, ray, out outT);

    // ---- the remaining Contains and Intersects overloads ----

    public static ContainmentType Contains(BoundingSphere a, BoundingSphere b)
    {
        float d2 = LengthSquared(a.Center - b.Center);
        float combined = a.Radius + b.Radius;
        if (d2 > combined * combined)
        {
            return ContainmentType.Disjoint;
        }

        float sub = a.Radius - b.Radius;
        return (sub * sub < d2) ? ContainmentType.Intersects : ContainmentType.Contains;
    }

    /// Corner test first, then the closest-point distance.
    public static ContainmentType Contains(BoundingSphere s, in AABB bounds)
    {
        Span<Float3> c = stackalloc Float3[8];
        GetCorners(bounds, c);

        bool inside = true;
        for (int i = 0; i < 8; i++)
        {
            if (s.Contains(c[i]) == ContainmentType.Disjoint)
            {
                inside = false;
                break;
            }
        }

        if (inside)
        {
            return ContainmentType.Contains;
        }

        float dist = 0.0f;
        if (s.Center.X < bounds.Min.X)
        {
            dist += (s.Center.X - bounds.Min.X) * (s.Center.X - bounds.Min.X);
        }
        else if (s.Center.X > bounds.Max.X)
        {
            dist += (s.Center.X - bounds.Max.X) * (s.Center.X - bounds.Max.X);
        }

        if (s.Center.Y < bounds.Min.Y)
        {
            dist += (s.Center.Y - bounds.Min.Y) * (s.Center.Y - bounds.Min.Y);
        }
        else if (s.Center.Y > bounds.Max.Y)
        {
            dist += (s.Center.Y - bounds.Max.Y) * (s.Center.Y - bounds.Max.Y);
        }

        if (s.Center.Z < bounds.Min.Z)
        {
            dist += (s.Center.Z - bounds.Min.Z) * (s.Center.Z - bounds.Min.Z);
        }
        else if (s.Center.Z > bounds.Max.Z)
        {
            dist += (s.Center.Z - bounds.Max.Z) * (s.Center.Z - bounds.Max.Z);
        }

        return (dist <= s.Radius * s.Radius)
            ? ContainmentType.Intersects
            : ContainmentType.Disjoint;
    }

    public static ContainmentType ContainsCT(in AABB b, in AABB o)
    {
        if ((o.Max.X < b.Min.X) || (o.Min.X > b.Max.X) ||
            (o.Max.Y < b.Min.Y) || (o.Min.Y > b.Max.Y) ||
            (o.Max.Z < b.Min.Z) || (o.Min.Z > b.Max.Z))
        {
            return ContainmentType.Disjoint;
        }

        if ((o.Min.X >= b.Min.X) && (o.Max.X <= b.Max.X) &&
            (o.Min.Y >= b.Min.Y) && (o.Max.Y <= b.Max.Y) &&
            (o.Min.Z >= b.Min.Z) && (o.Max.Z <= b.Max.Z))
        {
            return ContainmentType.Contains;
        }

        return ContainmentType.Intersects;
    }

    public static ContainmentType ContainsCT(in AABB b, in BoundingFrustum f)
    {
        if (!Intersects(f, b))
        {
            return ContainmentType.Disjoint;
        }

        for (int i = 0; i < BoundingFrustum.CornerCount; i++)
        {
            if (ContainsCT(b, f.Corners[i]) == ContainmentType.Disjoint)
            {
                return ContainmentType.Intersects;
            }
        }

        return ContainmentType.Contains;
    }

    public static bool Intersects(in AABB b, in BoundingFrustum f) => Intersects(f, b);

    public static ContainmentType Contains(in BoundingFrustum f, in BoundingFrustum g)
    {
        bool intersection = false;
        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            switch (g.Intersects(f.Planes[i]))
            {
                case PlaneIntersectionType.Front:
                    return ContainmentType.Disjoint;
                case PlaneIntersectionType.Intersecting:
                    intersection = true;
                    break;
                default:
                    break;
            }
        }

        return intersection ? ContainmentType.Intersects : ContainmentType.Contains;
    }

    public static bool Intersects(in BoundingFrustum f, in BoundingFrustum g) =>
        Contains(f, g) != ContainmentType.Disjoint;
}
