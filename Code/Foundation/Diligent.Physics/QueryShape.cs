using Diligent.Core;

namespace Diligent.Physics;

/// A PRIMITIVE volume to sweep or overlap with.
///
/// Sphere, box and capsule only: cooked, plane and heightfield are body shapes rather than query
/// shapes. Convex, so it needs no mass or density.
public struct QueryShape
{
    public ShapeKind Kind;

    /// Sphere and capsule.
    public float Radius;

    /// Box.
    public Float3 HalfExtents;

    /// Capsule: the cylinder's half length.
    public float HalfHeight;

    public QueryShape()
    {
        Kind = ShapeKind.Sphere;
        Radius = 0.5f;
        HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
        HalfHeight = 0.5f;
    }
}
