using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene.Tests;

/// A camera ten units up the Z axis looking down it, and rays cast from it.
internal static class GizmoFixture
{
    internal static Float3 CamPos => new Float3(0.0f, 0.0f, 10.0f);

    internal static Float3 CamFwd => new Float3(0.0f, 0.0f, -1.0f);

    internal static GizmoRay RayThrough(Float3 point) =>
        new GizmoRay(CamPos, Normalized(point - CamPos));

    internal static TransformGizmo MakeGizmo()
    {
        TransformGizmo g = new TransformGizmo
        {
            Position = Float3.Zero,
            Size = 1.0f,
        };

        g.SetCamera(CamPos, CamFwd);
        return g;
    }

    internal static GizmoFrameInput Frame(Float3 through, bool pressed, bool down, bool released,
        bool snap = false) => new GizmoFrameInput
        {
            Ray = RayThrough(through),
            CameraPosition = CamPos,
            CameraForward = CamFwd,
            LeftPressed = pressed,
            LeftDown = down,
            LeftReleased = released,
            Snap = snap,
        };

    internal static Diligent.Editor.ViewportTools.ViewportToolInput ToolFrame(Float3 through,
        bool pressed, bool down, bool released, bool ctrl = false)
    {
        Diligent.Editor.ViewportTools.ViewportToolInput input =
            new Diligent.Editor.ViewportTools.ViewportToolInput
            {
                CameraPosition = CamPos,
                CameraForward = CamFwd,
                LeftPressed = pressed,
                LeftDown = down,
                LeftReleased = released,
                Ctrl = ctrl,
            };

        input.Ray.Origin = CamPos;
        input.Ray.Direction = Normalized(through - CamPos);
        return input;
    }

    internal static bool Near(float a, float b, float eps = 0.01f) =>
        System.Math.Abs(a - b) <= eps;
}
