using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using JoltC;

using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Offline shape cooking, for the builder and the editor. The blobs feed ShapeKind.Cooked.
///
/// The blob format is the BACKEND'S own binary shape state: self describing, so a restore is
/// never told what it is holding, and versioned by the backend, so a cooked product is recooked
/// when the backend is upgraded. The asset pipeline's builder version is what handles that.
public static unsafe class ShapeCooking
{
    /// A convex hull from a point cloud.
    ///
    /// The tolerance trades vertex count for fidelity: a point may sit that far outside the hull,
    /// and larger is a simpler hull. False on degenerate input, which is fewer than four points
    /// or four that share a plane.
    public static bool CookConvexHull(ReadOnlySpan<Float3> points, List<byte> outBlob,
        float hullTolerance = 1.0e-3f)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        if (points.Length < 4)
        {
            return false;
        }

        // The factory has to exist before a shape can be built, and a cooker has no world to
        // have brought it up.
        JoltRuntime.Acquire();
        try
        {
            JPH_Vec3[] hull = new JPH_Vec3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                hull[i] = new JPH_Vec3 { x = points[i].X, y = points[i].Y, z = points[i].Z };
            }

            fixed (JPH_Vec3* first = hull)
            {
                JPH_ConvexHullShapeSettings* settings = JPH_ConvexHullShapeSettings_Create(
                    first, (uint)hull.Length, JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS);
                if (settings is null)
                {
                    return false;
                }

                try
                {
                    jcb_convex_hull_settings_set_hull_tolerance(settings, hullTolerance);
                    JPH_Shape* shape =
                        (JPH_Shape*)JPH_ConvexHullShapeSettings_CreateShape(settings);
                    if (shape is null)
                    {
                        return false;
                    }

                    try
                    {
                        return Save(shape, outBlob);
                    }
                    finally
                    {
                        JPH_Shape_Destroy(shape);
                    }
                }
                finally
                {
                    JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
                }
            }
        }
        finally
        {
            JoltRuntime.Release();
        }
    }

    /// A static triangle mesh.
    ///
    /// The material slots carry one index per triangle and are surfaced on a ray hit as its
    /// surface; empty is all nought. The index count must be a multiple of three. False on empty
    /// or malformed input.
    public static bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
        ReadOnlySpan<uint> triangleMaterialSlots, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(outBlob);

        if (positions.IsEmpty || indices.IsEmpty || ((indices.Length % 3) != 0))
        {
            return false;
        }

        int triangleCount = indices.Length / 3;
        if (!triangleMaterialSlots.IsEmpty && (triangleMaterialSlots.Length != triangleCount))
        {
            return false;
        }

        JoltRuntime.Acquire();
        try
        {
            JPH_Vec3[] vertices = new JPH_Vec3[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                vertices[i] = new JPH_Vec3
                {
                    x = positions[i].X,
                    y = positions[i].Y,
                    z = positions[i].Z,
                };
            }

            JPH_IndexedTriangle[] triangles = new JPH_IndexedTriangle[triangleCount];
            for (int t = 0; t < triangleCount; t++)
            {
                // The material slot rides in the per triangle USER DATA rather than in the
                // backend's own material index, which stays nought: we use no backend materials,
                // and the user data is what a ray hit reads back.
                triangles[t] = new JPH_IndexedTriangle
                {
                    i1 = indices[(t * 3) + 0],
                    i2 = indices[(t * 3) + 1],
                    i3 = indices[(t * 3) + 2],
                    materialIndex = 0,
                    userData = triangleMaterialSlots.IsEmpty ? 0 : triangleMaterialSlots[t],
                };
            }

            fixed (JPH_Vec3* firstVertex = vertices)
            fixed (JPH_IndexedTriangle* firstTriangle = triangles)
            {
                JPH_MeshShapeSettings* settings = JPH_MeshShapeSettings_Create2(firstVertex,
                    (uint)vertices.Length, firstTriangle, (uint)triangles.Length);
                if (settings is null)
                {
                    return false;
                }

                try
                {
                    JPH_MeshShapeSettings_SetPerTriangleUserData(settings, 1);
                    JPH_Shape* shape = (JPH_Shape*)JPH_MeshShapeSettings_CreateShape(settings);
                    if (shape is null)
                    {
                        return false;
                    }

                    try
                    {
                        return Save(shape, outBlob);
                    }
                    finally
                    {
                        JPH_Shape_Destroy(shape);
                    }
                }
                finally
                {
                    JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
                }
            }
        }
        finally
        {
            JoltRuntime.Release();
        }
    }

    /// The triangles of a cooked blob, three positions per triangle, which is the outline
    /// geometry a debug gizmo draws. False if the blob does not restore.
    public static bool ExtractShapeTriangles(ReadOnlySpan<byte> blob, List<Float3> outTriangles)
    {
        ArgumentNullException.ThrowIfNull(outTriangles);

        JoltRuntime.Acquire();
        try
        {
            JPH_Shape* shape = Restore(blob);
            if (shape is null)
            {
                return false;
            }

            try
            {
                jcb_blob* triangles = jcb_shape_triangles(shape);
                if (triangles is null)
                {
                    return false;
                }

                try
                {
                    int count = (int)jcb_blob_size(triangles) / sizeof(float);
                    float* values = (float*)jcb_blob_data(triangles);
                    for (int i = 0; i < count; i += 3)
                    {
                        outTriangles.Add(new Float3(values[i], values[i + 1], values[i + 2]));
                    }
                }
                finally
                {
                    jcb_blob_destroy(triangles);
                }
            }
            finally
            {
                JPH_Shape_Destroy(shape);
            }

            return outTriangles.Count > 0;
        }
        finally
        {
            JoltRuntime.Release();
        }
    }

    /// Restores a blob into a live shape. Null when the bytes are not a shape this build can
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

    private static bool Save(JPH_Shape* shape, List<byte> outBlob)
    {
        jcb_blob* blob = jcb_shape_save(shape);
        if (blob is null)
        {
            return false;
        }

        try
        {
            int size = (int)jcb_blob_size(blob);
            int from = outBlob.Count;
            CollectionsMarshal.SetCount(outBlob, from + size);
            new ReadOnlySpan<byte>(jcb_blob_data(blob), size)
                .CopyTo(CollectionsMarshal.AsSpan(outBlob)[from..]);
            return true;
        }
        finally
        {
            jcb_blob_destroy(blob);
        }
    }
}
