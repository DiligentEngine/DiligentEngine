using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Offline shape cooking, for the builder and the editor; what it makes feeds ShapeKind.Cooked.
///
/// The geometry is the cooked shape's truth. The cache beside it is the backend's own binary
/// shape state, versioned by the backend, so a cooked product is recooked when the backend is
/// upgraded; the asset pipeline's builder version is what handles that.
public static unsafe class ShapeCooking
{
    /// A convex hull from a point cloud: its corners and faces, and the backend's shape as the
    /// cache.
    ///
    /// The tolerance trades vertex count for fidelity: a point may sit that far outside the hull,
    /// and larger is a simpler hull. False on degenerate input, which is fewer than four points
    /// or four that share a plane.
    public static bool CookConvexHull(ReadOnlySpan<Float3> points, CookedShape outShape,
        float hullTolerance = 1.0e-3f)
    {
        ArgumentNullException.ThrowIfNull(outShape);

        outShape.Clear();
        // The factory has to exist before a shape can be built, and a cooker has no world to
        // have brought it up.
        JoltRuntime.Acquire();
        try
        {
            JPH_Shape* shape = MakeHull(points, hullTolerance);
            if (shape is null)
            {
                return false;
            }

            try
            {
                // The backend keeps the corners about the centre of mass; the geometry is in the
                // points' own space. Each face is a counter-clockwise polygon, fanned into
                // triangles.
                JPH_ConvexHullShape* hull = (JPH_ConvexHullShape*)shape;
                JPH_Vec3 centre = default;
                JPH_Shape_GetCenterOfMass(shape, &centre);
                ShapeGeometry geometry = outShape.Geometry;
                geometry.Convex = true;
                uint pointCount = JPH_ConvexHullShape_GetNumPoints(hull);
                Float3[] corners = new Float3[pointCount];
                for (uint i = 0; i < pointCount; i++)
                {
                    JPH_Vec3 corner = default;
                    JPH_ConvexHullShape_GetPoint(hull, i, &corner);
                    corners[i] = new Float3(centre.x + corner.x, centre.y + corner.y,
                        centre.z + corner.z);
                }

                geometry.Points = corners;
                List<uint> indices = [];
                List<uint> face = [];
                uint faceCount = JPH_ConvexHullShape_GetNumFaces(hull);
                for (uint f = 0; f < faceCount; f++)
                {
                    CollectionsMarshal.SetCount(face,
                        (int)JPH_ConvexHullShape_GetNumVerticesInFace(hull, f));
                    if (face.Count == 0)
                    {
                        continue;
                    }

                    uint count;
                    fixed (uint* vertices = CollectionsMarshal.AsSpan(face))
                    {
                        count = JPH_ConvexHullShape_GetFaceVertices(hull, f, (uint)face.Count,
                            vertices);
                    }

                    for (int v = 1; (v + 1) < count; v++)
                    {
                        indices.Add(face[0]);
                        indices.Add(face[v]);
                        indices.Add(face[v + 1]);
                    }
                }

                geometry.Indices = indices.ToArray();
                outShape.CacheBackend = JoltPhysics.BackendId;
                if (!Save(shape, outShape))
                {
                    outShape.Clear();
                    return false;
                }

                return true;
            }
            finally
            {
                JPH_Shape_Destroy(shape);
            }
        }
        finally
        {
            JoltRuntime.Release();
        }
    }

    /// A static triangle mesh: its geometry, and the backend's shape as the cache.
    ///
    /// The material slots carry one index per triangle and are surfaced on a ray hit as its
    /// surface; empty is all nought. The index count must be a multiple of three. Triangles with
    /// no area are left out: a repeated corner or three in a line collides with nothing, on any
    /// backend. False on empty or malformed input, or when no triangle has area.
    public static bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
        ReadOnlySpan<uint> triangleMaterialSlots, CookedShape outShape)
    {
        ArgumentNullException.ThrowIfNull(outShape);

        outShape.Clear();
        if (positions.IsEmpty || indices.IsEmpty || ((indices.Length % 3) != 0))
        {
            return false;
        }

        int triangleCount = indices.Length / 3;
        if (!triangleMaterialSlots.IsEmpty && (triangleMaterialSlots.Length != triangleCount))
        {
            return false;
        }

        List<uint> kept = [];
        List<uint> keptSlots = [];
        for (int t = 0; t < triangleCount; t++)
        {
            uint a = indices[(t * 3) + 0];
            uint b = indices[(t * 3) + 1];
            uint c = indices[(t * 3) + 2];
            if ((a >= (uint)positions.Length) || (b >= (uint)positions.Length)
                || (c >= (uint)positions.Length))
            {
                return false;
            }

            Float3 normal = Cross(positions[(int)b] - positions[(int)a],
                positions[(int)c] - positions[(int)a]);
            if ((a == b) || (b == c) || (a == c) || (Dot(normal, normal) <= 1.0e-20f))
            {
                continue;
            }

            kept.Add(a);
            kept.Add(b);
            kept.Add(c);
            if (!triangleMaterialSlots.IsEmpty)
            {
                keptSlots.Add(triangleMaterialSlots[t]);
            }
        }

        if (kept.Count == 0)
        {
            return false;
        }

        ShapeGeometry geometry = outShape.Geometry;
        geometry.Points = positions.ToArray();
        geometry.Indices = kept.ToArray();
        geometry.TriangleSlots = keptSlots.ToArray();

        JoltRuntime.Acquire();
        try
        {
            JPH_Shape* shape = MakeMesh(geometry.Points, geometry.Indices, geometry.TriangleSlots);
            if (shape is null)
            {
                outShape.Clear();
                return false;
            }

            try
            {
                outShape.CacheBackend = JoltPhysics.BackendId;
                if (!Save(shape, outShape))
                {
                    outShape.Clear();
                    return false;
                }

                return true;
            }
            finally
            {
                JPH_Shape_Destroy(shape);
            }
        }
        finally
        {
            JoltRuntime.Release();
        }
    }

    /// A cooked shape for a body: from the cache when there is one that loads, else built from
    /// the geometry. The geometry's hull points are already a hull's corners: the least tolerance
    /// keeps them. THE CALLER OWNS what comes back; null when neither builds.
    public static JPH_Shape* Build(ShapeGeometryView geometry, ReadOnlySpan<byte> cache)
    {
        if (!cache.IsEmpty)
        {
            JPH_Shape* cached = Restore(cache);
            if (cached is not null)
            {
                return cached;
            }
        }

        if (geometry.Convex)
        {
            return MakeHull(geometry.Points.Span, 1.0e-3f);
        }

        return MakeMesh(geometry.Points.Span, geometry.Indices.Span, geometry.TriangleSlots.Span);
    }

    // A convex hull over `points`; the backend reduces them to the hull's corners within
    // `tolerance`. The caller owns it; null when there is none.
    private static JPH_Shape* MakeHull(ReadOnlySpan<Float3> points, float tolerance)
    {
        if (points.Length < 4)
        {
            return null;
        }

        JPH_Vec3[] hull = new JPH_Vec3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            hull[i] = new JPH_Vec3 { x = points[i].X, y = points[i].Y, z = points[i].Z };
        }

        fixed (JPH_Vec3* first = hull)
        {
            JPH_ConvexHullShapeSettings* settings = JPH_ConvexHullShapeSettings_Create(first,
                (uint)hull.Length, JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS);
            if (settings is null)
            {
                return null;
            }

            try
            {
                jcb_convex_hull_settings_set_hull_tolerance(settings, tolerance);
                return (JPH_Shape*)JPH_ConvexHullShapeSettings_CreateShape(settings);
            }
            finally
            {
                JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
            }
        }
    }

    // A triangle mesh. The material slot rides in the per triangle USER DATA rather than in the
    // backend's own material index, which stays nought: we use no backend materials, and the user
    // data is what a ray hit reads back. The caller owns it; null when there is none.
    private static JPH_Shape* MakeMesh(ReadOnlySpan<Float3> points, ReadOnlySpan<uint> indices,
        ReadOnlySpan<uint> slots)
    {
        int triangleCount = indices.Length / 3;
        if (points.IsEmpty || (triangleCount == 0) || ((indices.Length % 3) != 0)
            || (!slots.IsEmpty && (slots.Length != triangleCount)))
        {
            return null;
        }

        JPH_Vec3[] vertices = new JPH_Vec3[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            vertices[i] = new JPH_Vec3 { x = points[i].X, y = points[i].Y, z = points[i].Z };
        }

        JPH_IndexedTriangle[] triangles = new JPH_IndexedTriangle[triangleCount];
        for (int t = 0; t < triangleCount; t++)
        {
            triangles[t] = new JPH_IndexedTriangle
            {
                i1 = indices[(t * 3) + 0],
                i2 = indices[(t * 3) + 1],
                i3 = indices[(t * 3) + 2],
                materialIndex = 0,
                userData = slots.IsEmpty ? 0 : slots[t],
            };
        }

        fixed (JPH_Vec3* firstVertex = vertices)
        fixed (JPH_IndexedTriangle* firstTriangle = triangles)
        {
            JPH_MeshShapeSettings* settings = JPH_MeshShapeSettings_Create2(firstVertex,
                (uint)vertices.Length, firstTriangle, (uint)triangles.Length);
            if (settings is null)
            {
                return null;
            }

            try
            {
                JPH_MeshShapeSettings_SetPerTriangleUserData(settings, 1);
                return (JPH_Shape*)JPH_MeshShapeSettings_CreateShape(settings);
            }
            finally
            {
                JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
            }
        }
    }

    /// Restores a cache into a live shape. Null when the bytes are not a shape this build can
    /// restore. THE CALLER OWNS what comes back.
    public static JPH_Shape* Restore(ReadOnlySpan<byte> blob)
    {
        if (blob.IsEmpty)
        {
            return null;
        }

        fixed (byte* bytes = blob)
        {
            return jcb_shape_restore(bytes, (nuint)blob.Length);
        }
    }

    private static bool Save(JPH_Shape* shape, CookedShape outShape)
    {
        jcb_blob* blob = jcb_shape_save(shape);
        if (blob is null)
        {
            return false;
        }

        try
        {
            outShape.Cache = new ReadOnlySpan<byte>(jcb_blob_data(blob), (int)jcb_blob_size(blob))
                .ToArray();
            return true;
        }
        finally
        {
            jcb_blob_destroy(blob);
        }
    }
}
