using Diligent.Core;

namespace Diligent.Editor.Scene;

/// One frame of pointer and key state for the gizmo controller.
public struct GizmoFrameInput
{
    public GizmoRay Ray = new GizmoRay();
    public Float3 CameraPosition = Float3.Zero;
    public Float3 CameraForward = new Float3(0, 0, -1);
    public float FovY = 1.0472f;

    /// Above nought: an orthographic view this tall, in world units.
    public float OrthoHeight;

    public bool LeftPressed;
    public bool LeftDown;
    public bool LeftReleased;

    /// Held Ctrl.
    public bool Snap;

    /// Held V (the controller's VertexSnapMode does the same while on): a translate drag puts the
    /// pivot on the vertex nearest where the cursor meets the scene's drawn surfaces, whichever
    /// handle it holds (an absolute place, where Ctrl's snap steps the drag's distance).
    public bool VertexSnap;

    /// Q (no handles, a click only picks), W, E, R and X, as edges.
    public bool KeySelect;
    public bool KeyTranslate;
    public bool KeyRotate;
    public bool KeyScale;
    public bool KeyToggleSpace;

    /// False while the pointer is off the viewport or editing is locked: the pose still syncs,
    /// nothing is hovered, and an in-flight drag closes out.
    public bool PointerValid = true;

    public GizmoFrameInput()
    {
    }
}
