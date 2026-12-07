using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Geometry;

/// Where a ray met a mesh, in the mesh's space.
public struct MeshRayHit
{
    /// Along the ray, in units of the ray's direction.
    public float Distance;

    public Float3 Position;

    /// The triangle's, facing the ray.
    public Float3 Normal;

    /// The hit triangle's corners.
    ///
    /// The Beef wrote `Float3[3]`, a value array held inline. Core's inline array sizes cover 2,
    /// 4, 8 and 16 rather than 3, so the three corners are named: a Buffer4 would leave a fourth
    /// a reader has to know to ignore.
    public Float3 CornerA;

    public Float3 CornerB;

    public Float3 CornerC;

    /// Corner i, 0 to 2, for the loop NearestCorner runs.
    public readonly Float3 Corner(int i) => i switch
    {
        0 => CornerA,
        1 => CornerB,
        _ => CornerC,
    };
}

/// A ray against a mesh's triangles on the CPU: the nearest hit on its base level (LOD 0, the
/// shape every coarser level approximates), both faces counted, with the triangle's corners, so a
/// caller can take the nearest corner (vertex snapping). The ray is in the mesh's own space; a
/// caller with a world ray transforms it by the inverse world matrix WITHOUT normalizing the
/// direction, so the hit's distance stays the world distance along the world ray.
public static class MeshRaycast
{
    /// The ray's intersection with triangle (a, b, c), both faces: the distance in units of
    /// direction, or a negative value when it misses (Moller-Trumbore).
    public static float RayTriangle(Float3 origin, Float3 direction, Float3 a, Float3 b, Float3 c)
    {
        Float3 ab = b - a;
        Float3 ac = c - a;
        Float3 p = Cross(direction, ac);
        float det = Dot(ab, p);
        if (Abs(det) < 1e-12f)
        {
            // Parallel to the triangle (or a degenerate one).
            return -1.0f;
        }

        float inv = 1.0f / det;
        Float3 s = origin - a;
        float u = Dot(s, p) * inv;
        if ((u < 0.0f) || (u > 1.0f))
        {
            return -1.0f;
        }

        Float3 q = Cross(s, ab);
        float v = Dot(direction, q) * inv;
        if ((v < 0.0f) || (u + v > 1.0f))
        {
            return -1.0f;
        }

        return Dot(ac, q) * inv;
    }

    /// The nearest hit of the ray on mesh's LOD 0 triangles within maxDistance (in units of
    /// direction); false when it misses or the mesh has no triangles on the CPU.
    public static bool Raycast(StaticMesh mesh, Float3 origin, Float3 direction, float maxDistance,
        out MeshRayHit outHit)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        outHit = default;
        bool hit = false;
        float best = maxDistance;
        if (mesh.SubMeshes.Count == 0)
        {
            Test(mesh, 0, (mesh.IndexCount > 0) ? mesh.IndexCount : mesh.VertexCount, origin,
                direction, ref best, ref hit, ref outHit);
        }

        foreach (SubMesh sub in mesh.SubMeshes)
        {
            if ((sub.Primitive == PrimitiveType.Triangles) && (sub.StartIndex >= 0)
                && (sub.IndexCount > 0))
            {
                Test(mesh, (uint)sub.StartIndex, (uint)sub.IndexCount, origin, direction, ref best,
                    ref hit, ref outHit);
            }
        }

        return hit;
    }

    /// The corner of the hit triangle nearest the hit point.
    public static Float3 NearestCorner(MeshRayHit hit)
    {
        Float3 nearest = hit.CornerA;
        float bestDistance = LengthSquared(hit.CornerA - hit.Position);
        for (int i = 1; i < 3; i++)
        {
            float d = LengthSquared(hit.Corner(i) - hit.Position);
            if (d < bestDistance)
            {
                bestDistance = d;
                nearest = hit.Corner(i);
            }
        }

        return nearest;
    }

    /// The vertex index the indexth corner names; false past the vertices (a malformed index never
    /// reads past them).
    private static bool VertexIndex(StaticMesh mesh, uint index, out uint outVertex)
    {
        outVertex = (mesh.IndexCount > 0) ? mesh.Indices.Get(index) : index;
        return outVertex < mesh.VertexCount;
    }

    /// The triangles of [first, first + count), nearer than best.
    private static void Test(StaticMesh mesh, uint first, uint count, Float3 origin,
        Float3 direction, ref float best, ref bool hit, ref MeshRayHit outHit)
    {
        uint limit = (mesh.IndexCount > 0) ? mesh.IndexCount : mesh.VertexCount;
        for (uint i = first; (i + 2 < first + count) && (i + 2 < limit); i += 3)
        {
            bool okA = VertexIndex(mesh, i, out uint ia);
            bool okB = VertexIndex(mesh, i + 1, out uint ib);
            bool okC = VertexIndex(mesh, i + 2, out uint ic);
            if (!okA || !okB || !okC)
            {
                continue;
            }

            Float3 a = mesh.Vertices[(int)ia].Position;
            Float3 b = mesh.Vertices[(int)ib].Position;
            Float3 c = mesh.Vertices[(int)ic].Position;
            float t = RayTriangle(origin, direction, a, b, c);
            if ((t < 0.0f) || (t >= best))
            {
                continue;
            }

            best = t;
            hit = true;
            outHit.Distance = t;
            outHit.Position = origin + (direction * t);
            Float3 n = Cross(b - a, c - a);
            n = (LengthSquared(n) > 0.0f) ? Normalized(n) : Float3.UnitY;
            outHit.Normal = (Dot(n, direction) > 0.0f) ? -n : n;
            outHit.CornerA = a;
            outHit.CornerB = b;
            outHit.CornerC = c;
        }
    }
}
