
namespace Diligent.Editor.Scene;

/// A gizmo handle: an axis, the plane perpendicular to one, or the view aligned centre.
public enum GizmoAxis : byte
{
    None,
    X,
    Y,
    Z,
    PlaneX,
    PlaneY,
    PlaneZ,
    View,
}
