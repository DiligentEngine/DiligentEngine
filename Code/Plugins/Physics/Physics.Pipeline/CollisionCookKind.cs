using Diligent.Core;

namespace Diligent.Physics.Pipeline;

/// What kind of shape a mesh is cooked into.
///
/// The Beef also marked it [Scriptable]; the script surface went with the no-scripting decision,
/// and the domain is a plain string here.
[TypeDomain("pipeline")]
public enum CollisionCookKind : byte
{
    /// A simplified hull, which a dynamic body can use.
    ConvexHull = 0,

    /// The exact static geometry, carrying a material slot per face.
    TriangleMesh,
}
