namespace Diligent.Physics;

/// What a shape IS.
///
/// Heightfield is appended rather than inserted, which keeps every value already written into
/// cooked data meaning what it did.
public enum ShapeKind : byte
{
    Box,
    Sphere,
    Capsule,
    Cooked,
    Plane,
    Heightfield,
}
