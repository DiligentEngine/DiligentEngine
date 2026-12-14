using System;
using System.Collections.Generic;
using Diligent.Core;
using JoltC;

using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// The collision geometry a consumer outside the simulation reads, such as a navigation bake.
///
/// The Beef wrote this as an `extension PhysicsWorld`, a declaration reopened from another file; a
/// C# partial class is the same thing.
public sealed unsafe partial class PhysicsWorld
{
    /// The world space triangles of bodies' collision shapes that touch `bounds`, appended to
    /// `outTriangles` (three positions per triangle, counter clockwise seen from outside). Each
    /// shape is built as CreateBody builds it (compounds, scale, cooked meshes, a plane as wide as
    /// its half extent, heightfields without their holes) and placed as the body is, a compound
    /// giving its leaves' triangles, so a consumer such as the navigation bake sees exactly what
    /// the bodies collide with. Triangles are not cut at `bounds`: one that touches it comes whole
    /// (Recast clips to its own bounds as it rasterizes). Needs no world.
    ///
    /// Returns the number of bodies whose shape did not build.
    public static int AppendBodyTriangles(ReadOnlySpan<BodyDesc> bodies, AABB bounds,
        List<Float3> outTriangles)
    {
        ArgumentNullException.ThrowIfNull(outTriangles);

        JoltRuntime.Acquire();
        try
        {
            JPH_Vec3 boxMin = ToJolt(bounds.Min);
            JPH_Vec3 boxMax = ToJolt(bounds.Max);
            int failed = 0;
            foreach (BodyDesc body in bodies)
            {
                // No world: a shared shape is built from its data.
                JPH_Shape* shape = BuildShape(body, null, out _);
                if (shape is null)
                {
                    failed++;
                    continue;
                }

                try
                {
                    JPH_Vec3 position = ToJolt(body.Position);
                    JPH_Quat rotation = ToJolt(body.Rotation);
                    jcb_blob* triangles = jcb_shape_world_triangles(shape, &position, &rotation,
                        &boxMin, &boxMax);
                    if (triangles is null)
                    {
                        continue;
                    }

                    try
                    {
                        int count = (int)jcb_blob_size(triangles) / sizeof(float);
                        float* values = (float*)jcb_blob_data(triangles);
                        for (int i = 0; (i + 2) < count; i += 3)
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
            }

            return failed;
        }
        finally
        {
            JoltRuntime.Release();
        }
    }
}
