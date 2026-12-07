using System;
using JoltC;
using Xunit;

using static JoltC.JoltCNative;

namespace Diligent.Physics.Tests;

/// The shape cooking seam joltc itself does not expose: a shape's binary state out to a blob and
/// back, and the triangles of one for a debug outline.
///
/// These run against the LIBRARY rather than against anything of ours, so a joltc or Jolt upgrade
/// that moves the seam fails here rather than somewhere downstream.
[Collection("Physics")]
public sealed unsafe class JoltCookingTests
{
    [Fact]
    public void AConvexHullSavesAndRestoresAsItself()
    {
        using JoltScope jolt = new JoltScope();

        JPH_Vec3[] points = CubePoints();
        fixed (JPH_Vec3* first = points)
        {
            JPH_ConvexHullShapeSettings* settings = JPH_ConvexHullShapeSettings_Create(first,
                (uint)points.Length, JoltCConstants.JPH_DEFAULT_CONVEX_RADIUS);
            Assert.True(settings != null);
            jcb_convex_hull_settings_set_hull_tolerance(settings, 1.0e-3f);

            JPH_Shape* shape = (JPH_Shape*)JPH_ConvexHullShapeSettings_CreateShape(settings);
            JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
            Assert.True(shape != null);
            try
            {
                jcb_blob* blob = jcb_shape_save(shape);
                Assert.True(blob != null);
                try
                {
                    Assert.True(jcb_blob_size(blob) > 0);

                    // The blob is SELF DESCRIBING: what comes back knows it is a hull without
                    // being told.
                    JPH_Shape* restored = jcb_shape_restore(jcb_blob_data(blob),
                        jcb_blob_size(blob));
                    Assert.True(restored != null);
                    try
                    {
                        Assert.Equal(JPH_ShapeSubType.JPH_ShapeSubType_ConvexHull,
                            JPH_Shape_GetSubType(restored));

                        float volume = JPH_Shape_GetVolume(restored);
                        Assert.InRange(volume, 0.9f, 1.2f);
                    }
                    finally
                    {
                        JPH_Shape_Destroy(restored);
                    }
                }
                finally
                {
                    jcb_blob_destroy(blob);
                }
            }
            finally
            {
                JPH_Shape_Destroy(shape);
            }
        }
    }

    /// A triangle mesh carries a material slot per triangle in Jolt's per triangle USER DATA,
    /// which is what a ray hit reads back as its surface. It has to survive the round trip, or a
    /// cooked level loses its surface types.
    [Fact]
    public void ATriangleMeshKeepsItsPerTriangleUserData()
    {
        using JoltScope jolt = new JoltScope();

        JPH_Vec3[] vertices = QuadVertices();
        JPH_IndexedTriangle[] triangles =
        [
            new JPH_IndexedTriangle { i1 = 0, i2 = 1, i3 = 2, materialIndex = 0, userData = 7 },
            new JPH_IndexedTriangle { i1 = 0, i2 = 2, i3 = 3, materialIndex = 0, userData = 9 },
        ];

        JPH_Shape* shape = BuildMesh(vertices, triangles, perTriangleUserData: true);
        Assert.True(shape != null);
        try
        {
            jcb_blob* blob = jcb_shape_save(shape);
            Assert.True(blob != null);
            try
            {
                JPH_Shape* restored = jcb_shape_restore(jcb_blob_data(blob),
                    jcb_blob_size(blob));
                Assert.True(restored != null);
                try
                {
                    Assert.Equal(JPH_ShapeSubType.JPH_ShapeSubType_Mesh,
                        JPH_Shape_GetSubType(restored));

                    // Cast down at the quad and read the slot the hit face was cooked with.
                    JPH_Vec3 origin = new JPH_Vec3 { x = 0.5f, y = 1.0f, z = 0.5f };
                    JPH_Vec3 direction = new JPH_Vec3 { x = 0.0f, y = -2.0f, z = 0.0f };
                    JPH_RayCastResult hit = default;
                    Assert.NotEqual(0, JPH_Shape_CastRay(restored, &origin, &direction, &hit));

                    uint remainder = 0;
                    JPH_Shape* leaf = JPH_Shape_GetLeafShape(restored, hit.subShapeID2,
                        &remainder);
                    Assert.True(leaf != null);
                    uint slot = JPH_MeshShape_GetTriangleUserData((JPH_MeshShape*)leaf,
                        remainder);
                    Assert.True((slot == 7) || (slot == 9),
                        $"the cooked slot, whichever half was hit, got {slot}");
                }
                finally
                {
                    JPH_Shape_Destroy(restored);
                }
            }
            finally
            {
                jcb_blob_destroy(blob);
            }
        }
        finally
        {
            JPH_Shape_Destroy(shape);
        }
    }

    /// The triangles come back as float triples, three vertices per triangle, which is the shape
    /// a debug outline draws.
    [Fact]
    public void AMeshGivesUpItsTrianglesForAnOutline()
    {
        using JoltScope jolt = new JoltScope();

        JPH_Vec3[] vertices = QuadVertices();
        JPH_IndexedTriangle[] triangles =
        [
            new JPH_IndexedTriangle { i1 = 0, i2 = 1, i3 = 2 },
            new JPH_IndexedTriangle { i1 = 0, i2 = 2, i3 = 3 },
        ];

        JPH_Shape* shape = BuildMesh(vertices, triangles, perTriangleUserData: false);
        Assert.True(shape != null);
        try
        {
            jcb_blob* blob = jcb_shape_triangles(shape);
            Assert.True(blob != null);
            try
            {
                // Nine floats per triangle, and the quad is two of them.
                int floats = (int)jcb_blob_size(blob) / sizeof(float);
                Assert.Equal(2 * 9, floats);

                // Every vertex sits on the quad's own plane.
                float* values = (float*)jcb_blob_data(blob);
                for (int i = 1; i < floats; i += 3)
                {
                    Assert.True(System.Math.Abs(values[i]) < 0.001f, "the quad is flat in Y");
                }
            }
            finally
            {
                jcb_blob_destroy(blob);
            }
        }
        finally
        {
            JPH_Shape_Destroy(shape);
        }
    }

    /// A blob that is not a shape is REFUSED rather than read: Jolt indexes its construct table
    /// with the leading byte unvalidated, so bytes from anywhere else would be read as whatever
    /// that byte happened to say.
    [Fact]
    public void BytesThatAreNotAShapeAreRefused()
    {
        using JoltScope jolt = new JoltScope();

        Assert.True(jcb_shape_restore(null, 0) == null);

        byte* empty = stackalloc byte[4];
        Assert.True(jcb_shape_restore(empty, 0) == null);

        // Past the last subtype Jolt knows.
        byte* foreign = stackalloc byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
        Assert.True(jcb_shape_restore(foreign, 8) == null);

        // A valid leading byte with nothing behind it: the read runs off the end and the restore
        // fails rather than trusting a short blob.
        byte* truncated = stackalloc byte[]
        {
            (byte)JPH_ShapeSubType.JPH_ShapeSubType_ConvexHull,
        };
        Assert.True(jcb_shape_restore(truncated, 1) == null);
    }

    /// The corners of a unit cube, which is the smallest hull worth building.
    private static JPH_Vec3[] CubePoints()
    {
        JPH_Vec3[] points = new JPH_Vec3[8];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = new JPH_Vec3
            {
                x = ((i & 1) != 0) ? 0.5f : -0.5f,
                y = ((i & 2) != 0) ? 0.5f : -0.5f,
                z = ((i & 4) != 0) ? 0.5f : -0.5f,
            };
        }

        return points;
    }

    private static JPH_Vec3[] QuadVertices() =>
    [
        new JPH_Vec3 { x = -1, y = 0, z = -1 },
        new JPH_Vec3 { x = 1, y = 0, z = -1 },
        new JPH_Vec3 { x = 1, y = 0, z = 1 },
        new JPH_Vec3 { x = -1, y = 0, z = 1 },
    ];

    private static JPH_Shape* BuildMesh(JPH_Vec3[] vertices, JPH_IndexedTriangle[] triangles,
        bool perTriangleUserData)
    {
        fixed (JPH_Vec3* firstVertex = vertices)
        fixed (JPH_IndexedTriangle* firstTriangle = triangles)
        {
            JPH_MeshShapeSettings* settings = JPH_MeshShapeSettings_Create2(firstVertex,
                (uint)vertices.Length, firstTriangle, (uint)triangles.Length);
            Assert.True(settings != null);
            if (perTriangleUserData)
            {
                JPH_MeshShapeSettings_SetPerTriangleUserData(settings, 1);
            }

            JPH_Shape* shape = (JPH_Shape*)JPH_MeshShapeSettings_CreateShape(settings);
            JPH_ShapeSettings_Destroy((JPH_ShapeSettings*)settings);
            return shape;
        }
    }

    /// Jolt's factory and type registry must exist before a shape is built or restored, and
    /// bringing them up twice is not allowed, so every case brackets its own. The Beef wrote this
    /// as a `defer:mixin`; a `using` is the same bracket.
    private readonly struct JoltScope : IDisposable
    {
        public JoltScope() => Assert.NotEqual(0, JPH_Init());

        public void Dispose() => JPH_Shutdown();
    }
}
