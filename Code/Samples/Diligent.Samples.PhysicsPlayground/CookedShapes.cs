using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Physics.Resource;

namespace Diligent.Samples.PhysicsPlayground;

/// The two shapes this sample cooks at startup.
///
/// Cooked rather than primitive because that is the whole point of them: a triangle mesh
/// carries per triangle material slots a ray reports back, and a hull is the only cooked shape
/// allowed to move.
public static class CookedShapes
{
    /// A two panel ramp, a sloped one and a flat top, in MATERIAL SLOTS one and two so the
    /// crosshair ray can say which it hit. Null if cooking fails.
    public static CollisionShape? Ramp()
    {
        Float3[] positions =
        [
            // The low edge.
            new Float3(6.0f, 0.0f, -3.0f), new Float3(6.0f, 0.0f, 3.0f),

            // The high edge.
            new Float3(12.0f, 3.0f, 3.0f), new Float3(12.0f, 3.0f, -3.0f),

            // The flat top end.
            new Float3(18.0f, 3.0f, 3.0f), new Float3(18.0f, 3.0f, -3.0f),
        ];

        // The sloped panel, then the flat one.
        uint[] indices = [0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5];
        uint[] slots = [1, 1, 2, 2];

        List<byte> blob = [];
        return ShapeCooking.CookTriangleMesh(positions, indices, slots, blob)
            ? Wrap(blob, false)
            : null;
    }

    /// A lumpy hull dropped onto the ramp.
    public static CollisionShape? Boulder()
    {
        List<Float3> points = [];
        Float3[] axes =
            [new Float3(0.9f, 0, 0), new Float3(0, 0.7f, 0), new Float3(0, 0, 0.8f)];
        foreach (Float3 axis in axes)
        {
            points.Add(axis);
            points.Add(new Float3(-axis.X, -axis.Y, -axis.Z));
        }

        points.Add(new Float3(0.5f, 0.5f, 0.5f));
        points.Add(new Float3(-0.5f, 0.5f, -0.5f));

        List<byte> blob = [];
        return ShapeCooking.CookConvexHull(CollectionsMarshal.AsSpan(points), blob)
            ? Wrap(blob, true)
            : null;
    }

    /// The blob plus its OUTLINE, because a cooked shape has no primitive the debug drawer
    /// could fall back to: without the triangles it is invisible.
    private static CollisionShape Wrap(List<byte> blob, bool convex)
    {
        CollisionShape shape = new CollisionShape
        {
            Convex = convex,
            Blob = blob.ToArray(),
        };
        _ = ShapeCooking.ExtractShapeTriangles(shape.Bytes, shape.Outline);
        return shape;
    }
}
