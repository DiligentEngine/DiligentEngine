using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// A centre and a Radius.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct BoundingSphere
{
    public Float3 Center;
    public float Radius;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public BoundingSphere(Float3 center, float radius)
    {
        Center = center;
        Radius = radius;
    }

    public static BoundingSphere FromCenterRadius(Float3 c, float r) => new BoundingSphere(c, r);

    /// The smallest sphere enclosing both.
    public static BoundingSphere Merge(BoundingSphere a, BoundingSphere b)
    {
        Float3 offset = b.Center - a.Center;
        float distance = Math.Length(offset);
        if (a.Radius + b.Radius >= distance)
        {
            if (distance <= a.Radius - b.Radius)
            {
                return a;
            }

            if (distance <= b.Radius - a.Radius)
            {
                return b;
            }
        }

        Float3 n = offset * (1.0f / distance);
        float mn = Math.Min(-a.Radius, distance - b.Radius);
        float mx = (Math.Max(a.Radius, distance + b.Radius) - mn) * 0.5f;
        return new BoundingSphere(a.Center + (n * (mx + mn)), mx);
    }

    /// Ritter-style enclosing sphere of a point set.
    ///
    /// The X-axis branch interpolates minX with maxX, not minY: an easy copy-paste slip that an
    /// earlier implementation had, and that the tests pin.
    ///
    /// Takes a ReadOnlySpan where the Beef took a Span, since it only reads.
    public static BoundingSphere FromPoints(ReadOnlySpan<Float3> points)
    {
        if (points.IsEmpty)
        {
            return new BoundingSphere(new Float3(0.0f, 0.0f, 0.0f), 0.0f);
        }

        Float3 minX = points[0];
        Float3 maxX = points[0];
        Float3 minY = points[0];
        Float3 maxY = points[0];
        Float3 minZ = points[0];
        Float3 maxZ = points[0];

        for (int i = 1; i < points.Length; i++)
        {
            Float3 p = points[i];
            if (p.X < minX.X)
            {
                minX = p;
            }

            if (p.X > maxX.X)
            {
                maxX = p;
            }

            if (p.Y < minY.Y)
            {
                minY = p;
            }

            if (p.Y > maxY.Y)
            {
                maxY = p;
            }

            if (p.Z < minZ.Z)
            {
                minZ = p;
            }

            if (p.Z > maxZ.Z)
            {
                maxZ = p;
            }
        }

        float dX = Math.Distance(minX, maxX);
        float dY = Math.Distance(minY, maxY);
        float dZ = Math.Distance(minZ, maxZ);

        Float3 center;
        float radius;
        if ((dX > dY) && (dX > dZ))
        {
            center = Math.Lerp(minX, maxX, 0.5f);
            radius = dX * 0.5f;
        }
        else if (dY > dZ)
        {
            center = Math.Lerp(minY, maxY, 0.5f);
            radius = dY * 0.5f;
        }
        else
        {
            center = Math.Lerp(minZ, maxZ, 0.5f);
            radius = dZ * 0.5f;
        }

        for (int i = 0; i < points.Length; i++)
        {
            Float3 rel = points[i] - center;
            float dist = Math.Length(rel);
            if (dist > radius)
            {
                radius = (radius + dist) * 0.5f;
                center += rel * (1.0f - (radius / dist));
            }
        }

        return new BoundingSphere(center, radius);
    }

    public void Expand(Float3 p)
    {
        Float3 rel = p - Center;
        float dist = Math.Length(rel);
        if (dist > Radius)
        {
            float nr = (Radius + dist) * 0.5f;
            Center += rel * (1.0f - (nr / dist));
            Radius = nr;
        }
    }

    /// STRICT: a point exactly on the surface is not contained.
    public readonly ContainmentType Contains(Float3 point) =>
        Math.LengthSquared(point - Center) < Radius * Radius
            ? ContainmentType.Contains
            : ContainmentType.Disjoint;

    /// Signed-distance plane test. Front means fully on the normal's positive side.
    public readonly PlaneIntersectionType Intersects(Plane plane)
    {
        float dist = Math.Dot(plane.Normal, Center) + plane.D;
        if (dist > Radius)
        {
            return PlaneIntersectionType.Front;
        }

        if (dist < -Radius)
        {
            return PlaneIntersectionType.Back;
        }

        return PlaneIntersectionType.Intersecting;
    }
}
