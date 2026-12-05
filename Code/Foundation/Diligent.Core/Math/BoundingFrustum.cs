using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Six Planes and eight Corners derived from a view-projection matrix.
///
/// The Planes point OUTWARD, so a point is inside when it is on the negative side of every one.
/// That sign convention is the thing to get right: inverted, culling either keeps everything or
/// discards everything, and both look plausible in a profiler.
[StructLayout(LayoutKind.Sequential)]
public struct BoundingFrustum
{
    public const int CornerCount = 8;
    public const int PlaneCount = 6;

    /// The six planes, inline, as Beef's `Plane[PlaneCount]` was. The count is spelled out
    /// because an attribute argument must be a literal constant.
    [InlineArray(6)]
    public struct PlaneSet
    {
        private Plane _element0;
    }

    /// The eight corners, inline, as Beef's `Float3[CornerCount]` was.
    [InlineArray(8)]
    public struct CornerSet
    {
        private Float3 _element0;
    }

    public Float4x4 Matrix;
    public PlaneSet Planes;
    public CornerSet Corners;

    public BoundingFrustum(in Float4x4 m)
    {
        Matrix = default;
        Planes = default;
        Corners = default;
        SetMatrix(m);
    }

    public readonly Plane Near => Planes[0];

    public readonly Plane Far => Planes[1];

    public readonly Plane Left => Planes[2];

    public readonly Plane Right => Planes[3];

    public readonly Plane Top => Planes[4];

    public readonly Plane Bottom => Planes[5];

    /// Gribb-Hartmann plane extraction for a row-vector, row-major view-projection with NDC z in
    /// [0,1]. The Planes come out pointing outward. REVERSE-Z (see Projection): the near plane is
    /// where z' = w' (depth 1) and the far plane where z' = 0, so the two column combinations are
    /// the swap of the standard-Z extraction; the side planes are unaffected.
    public void SetMatrix(in Float4x4 m)
    {
        Matrix = m;

        // Near (z' <= w')
        Planes[0] = new Plane(
            new Float3(m[0, 2] - m[0, 3], m[1, 2] - m[1, 3], m[2, 2] - m[2, 3]),
            m[3, 2] - m[3, 3]);

        // Far (z' >= 0)
        Planes[1] = new Plane(new Float3(-m[0, 2], -m[1, 2], -m[2, 2]), -m[3, 2]);

        // Left
        Planes[2] = new Plane(
            new Float3(-m[0, 3] - m[0, 0], -m[1, 3] - m[1, 0], -m[2, 3] - m[2, 0]),
            -m[3, 3] - m[3, 0]);

        // Right
        Planes[3] = new Plane(
            new Float3(m[0, 0] - m[0, 3], m[1, 0] - m[1, 3], m[2, 0] - m[2, 3]),
            m[3, 0] - m[3, 3]);

        // Top
        Planes[4] = new Plane(
            new Float3(m[0, 1] - m[0, 3], m[1, 1] - m[1, 3], m[2, 1] - m[2, 3]),
            m[3, 1] - m[3, 3]);

        // Bottom
        Planes[5] = new Plane(
            new Float3(-m[0, 3] - m[0, 1], -m[1, 3] - m[1, 1], -m[2, 3] - m[2, 1]),
            -m[3, 3] - m[3, 1]);

        for (int i = 0; i < PlaneCount; i++)
        {
            NormalizePlane(ref Planes[i]);
        }

        Ray nl = PlaneRay(Planes[0], Planes[2]);   // near meets left
        Ray rn = PlaneRay(Planes[3], Planes[0]);   // right meets near
        Ray lf = PlaneRay(Planes[2], Planes[1]);   // left meets far
        Ray fr = PlaneRay(Planes[1], Planes[3]);   // far meets right
        Corners[0] = PlanePoint(Planes[4], nl);
        Corners[1] = PlanePoint(Planes[4], rn);
        Corners[2] = PlanePoint(Planes[5], rn);
        Corners[3] = PlanePoint(Planes[5], nl);
        Corners[4] = PlanePoint(Planes[4], lf);
        Corners[5] = PlanePoint(Planes[4], fr);
        Corners[6] = PlanePoint(Planes[5], fr);
        Corners[7] = PlanePoint(Planes[5], lf);
    }

    public readonly ContainmentType Contains(Float3 point)
    {
        for (int i = 0; i < PlaneCount; i++)
        {
            if (Math.ApproxGreater(Math.Dot(Planes[i].Normal, point) + Planes[i].D, 0.0f))
            {
                return ContainmentType.Disjoint;
            }
        }

        return ContainmentType.Contains;
    }

    public readonly PlaneIntersectionType Intersects(Plane plane)
    {
        bool front = false;
        bool back = false;
        for (int i = 0; i < CornerCount; i++)
        {
            if (Math.Dot(Corners[i], plane.Normal) + plane.D > 0.0f)
            {
                front = true;
            }
            else
            {
                back = true;
            }

            if (front && back)
            {
                return PlaneIntersectionType.Intersecting;
            }
        }

        return front ? PlaneIntersectionType.Front : PlaneIntersectionType.Back;
    }

    private static void NormalizePlane(ref Plane p)
    {
        float len = Math.Length(p.Normal);
        p.Normal /= len;
        p.D /= len;
    }

    /// The line where two Planes meet.
    private static Ray PlaneRay(Plane p1, Plane p2)
    {
        Float3 dir = Math.Cross(p1.Normal, p2.Normal);
        Float3 a = (p1.Normal * p2.D) - (p2.Normal * p1.D);
        Float3 pos = Math.Cross(a, dir) * (1.0f / Math.LengthSquared(dir));
        return new Ray(pos, dir);
    }

    /// Where a ray meets a plane.
    private static Float3 PlanePoint(Plane p, Ray r)
    {
        float dist = (-p.D - Math.Dot(p.Normal, r.Position)) / Math.Dot(p.Normal, r.Direction);
        return r.Position + (r.Direction * dist);
    }
}
