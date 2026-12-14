using System;
using Diligent.Core;

namespace Diligent.Physics;

/// One shape. A body carries one or more, and more than one is a compound.
public struct ShapeDesc
{
    /// A height sample with NO surface, which is Jolt's own no collision value: every triangle
    /// touching it is not collidable, and that is the terrain holes rule.
    public const float NoCollisionHeight = 3.402823466e38f;

    public ShapeKind Kind;

    /// Box.
    public Float3 HalfExtents;

    /// Sphere and capsule.
    public float Radius;

    /// Capsule: the cylinder's half length, not counting the caps.
    public float HalfHeight;

    /// Where a compound's child sits.
    public Float3 LocalPosition;
    public Quaternion LocalRotation;

    /// Cooked: the geometry a cook made (a hull may be dynamic; a triangle mesh must be static or
    /// kinematic), and the cache beside it when this backend made one (empty: built from the
    /// geometry; a cache that does not load is built from the geometry too).
    ///
    /// BORROWED, and only read while the body is created. A `ReadOnlyMemory` rather than the
    /// Beef's span, because a struct field cannot be a span: the lifetime is the same promise and
    /// it is still only read during CreateBody.
    public ShapeGeometryView Geometry;
    public ReadOnlyMemory<byte> Cache;

    /// Cooked: a shape the world prepared from this data before (IPhysicsWorld.CreateShape), used
    /// in place of building it again; the world then reads neither Geometry nor Cache. The scale
    /// and placement are still this description's.
    public ShapeHandle Shape;

    /// The shape's own scale, for cooked geometry authored at unit scale. One is none. A triangle
    /// mesh takes any scale; a hull takes a roughly uniform one.
    public Float3 Scale;

    /// Plane: dot(normal, p) + distance = 0, with the NEGATIVE half space solid. It is infinite
    /// in principle but only collidable within this much of the shape's origin, so keep it as
    /// tight as the scene allows: it is broad phase cost. Static or kinematic only.
    public Float3 PlaneNormal;
    public float PlaneDistance;
    public float PlaneHalfExtent;

    /// Heightfield: a SQUARE grid of world Y heights, row major, spanning HeightWorldSize over XZ
    /// and centred on the shape's origin.
    ///
    /// The sample count is passed through as it is: Jolt pads it to its own block size with no
    /// collision values, and the footprint stays exactly the size asked for. BORROWED, like the
    /// cooked geometry. Static or kinematic only.
    public ReadOnlyMemory<float> HeightSamples;
    public uint HeightSampleCount;
    public Float2 HeightWorldSize;

    public ShapeDesc()
    {
        Kind = ShapeKind.Box;
        HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
        Radius = 0.5f;
        HalfHeight = 0.5f;
        LocalPosition = new Float3(0, 0, 0);
        LocalRotation = Quaternion.Identity;
        Geometry = new ShapeGeometryView();
        Cache = default;
        Shape = new ShapeHandle();
        Scale = new Float3(1, 1, 1);
        PlaneNormal = new Float3(0, 1, 0);
        PlaneDistance = 0.0f;
        PlaneHalfExtent = 1000.0f;
        HeightSamples = default;
        HeightSampleCount = 0;
        HeightWorldSize = new Float2(0, 0);
    }
}
