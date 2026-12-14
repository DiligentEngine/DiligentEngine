using System;
using Diligent.Core;
using Diligent.Shell;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Editor.Camera.Tests;

/// Just enough for the camera's Update to read.
public sealed class StubKeyboard : IKeyboard
{
    public bool WDown { get; set; }

    public bool ShiftDown { get; set; }

    public KeyModifiers Modifiers => KeyModifiers.None;

    public bool IsKeyDown(KeyCode key) =>
        ((key == KeyCode.W) && WDown) || ((key == KeyCode.LeftShift) && ShiftDown);

    public bool IsKeyPressed(KeyCode key) => false;

    public bool IsKeyReleased(KeyCode key) => false;
}

public sealed class StubMouse : IMouse
{
    public bool Rmb { get; set; }

    public float Dx { get; set; }

    public float Dy { get; set; }

    public float Scroll { get; set; }

    /// The camera never sets the window's mouse for a drag itself.
    public int RelativeCalls { get; private set; }

    public float X => 0.0f;

    public float Y => 0.0f;

    public float GlobalX => 0.0f;

    public float GlobalY => 0.0f;

    public float DeltaX => Dx;

    public float DeltaY => Dy;

    public float ScrollX => 0.0f;

    public float ScrollY => Scroll;

    public bool RelativeMode => false;

    public bool CursorVisible => true;

    public bool IsButtonDown(MouseButton button) => (button == MouseButton.Right) && Rmb;

    public bool IsButtonPressed(MouseButton button) => false;

    public bool IsButtonReleased(MouseButton button) => false;

    public ReadOnlySpan<MouseStep> Steps => ReadOnlySpan<MouseStep>.Empty;

    public void SetRelativeMode(bool enabled) => RelativeCalls++;

    public void SetCursorVisible(bool visible)
    {
    }

    public void SetCursor(CursorType cursor)
    {
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}

/// LookAt aims with a level horizon, the basis is orthonormal, FrameBounds backs off, the right
/// button turns by delta times sensitivity, W flies only while the button is held.
public sealed class EditorCameraTests
{
    [Fact]
    public void LookAtAimsForwardAtTheTargetWithALevelHorizon()
    {
        EditorCamera cam = new EditorCamera();
        cam.Position = new Float3(4.0f, 3.0f, 6.0f);
        cam.LookAt(Float3.Zero);
        Float3 want = Normalized(Float3.Zero - cam.Position);
        Float3 fwd = cam.Forward;
        Assert.True(Near(fwd.X, want.X));
        Assert.True(Near(fwd.Y, want.Y));
        Assert.True(Near(fwd.Z, want.Z));

        // The range to the target.
        Assert.True(Near(cam.FocusDistance, Sqrt(16.0f + 9.0f + 36.0f)));

        // No roll.
        Assert.True(Near(cam.Right.Y, 0.0f));
    }

    [Fact]
    public void TheBasisIsOrthonormal()
    {
        EditorCamera cam = new EditorCamera();
        cam.Position = new Float3(2.0f, -1.0f, 5.0f);
        cam.LookAt(new Float3(0.0f, 1.0f, 0.0f));
        Float3 f = cam.Forward;
        Float3 r = cam.Right;
        Float3 u = cam.Up;
        Assert.True(Near(Dot(f, f), 1.0f));
        Assert.True(Near(Dot(r, r), 1.0f));
        Assert.True(Near(Dot(u, u), 1.0f));
        Assert.True(Near(Dot(f, r), 0.0f));
        Assert.True(Near(Dot(f, u), 0.0f));
        Assert.True(Near(Dot(r, u), 0.0f));
    }

    [Fact]
    public void FrameBoundsLooksAtTheCentreFromOutsideTheSphere()
    {
        EditorCamera cam = new EditorCamera();
        Float3 center = new Float3(5.0f, 2.0f, -3.0f);
        cam.FrameBounds(center, 4.0f);
        float dist = Length(cam.Position - center);
        Assert.True(dist > 4.0f);
        Float3 toCenter = Normalized(center - cam.Position);
        Float3 fwd = cam.Forward;
        Assert.True(Near(fwd.X, toCenter.X));
        Assert.True(Near(fwd.Y, toCenter.Y));
        Assert.True(Near(fwd.Z, toCenter.Z));

        // The pivot is the framed centre.
        Assert.True(Near(cam.FocusDistance, dist));
        EditorCamera tiny = new EditorCamera();
        tiny.FrameBounds(Float3.Zero, 0.0f);

        // A tiny radius is floored.
        Assert.True(Length(tiny.Position) > 0.1f);
    }

    [Fact]
    public void WheelDollyKeepsTheOrbitPivotFixedAtAnyZoom()
    {
        EditorCamera cam = new EditorCamera();
        cam.Position = new Float3(0.0f, 0.0f, 5.0f);

        // The pivot is the origin, five away.
        cam.LookAt(Float3.Zero);
        StubKeyboard keyboard = new StubKeyboard();
        StubMouse mouse = new StubMouse();

        // One notch in.
        mouse.Scroll = 1.0f;

        // Far past where a fixed step dolly would start dragging the pivot: it stays at the origin
        // every step, and the camera never crosses to the far side.
        for (int i = 0; i < 40; i++)
        {
            cam.Update(keyboard, mouse, 1.0f / 60.0f);
            Float3 stepPivot = cam.Position + (cam.Forward * cam.FocusDistance);
            Assert.True(Length(stepPivot) < 0.001f);
            Assert.True(cam.Position.Z > 0.0f);
        }

        // Closer than a unit floor would allow, but never through the pivot.
        Assert.True(cam.FocusDistance < 1.0f);
        Assert.True(cam.FocusDistance >= 0.05f);

        // Zooming back out retreats along the same axis, the pivot still fixed.
        mouse.Scroll = -1.0f;
        for (int i = 0; i < 40; i++)
        {
            cam.Update(keyboard, mouse, 1.0f / 60.0f);
        }

        Float3 pivot = cam.Position + (cam.Forward * cam.FocusDistance);
        Assert.True(Length(pivot) < 0.001f);

        // Roughly back out, exponentially.
        Assert.True(cam.FocusDistance > 4.0f);
    }

    /// An Update says when it zoomed on the wheel, and only then: the scene view's zoom readout
    /// shows on it.
    [Fact]
    public void AnUpdateSaysWhenItZoomedOnTheWheelAndOnlyThen()
    {
        EditorCamera cam = new EditorCamera();
        StubKeyboard keyboard = new StubKeyboard();
        StubMouse mouse = new StubMouse();
        float before = cam.FocusDistance;
        mouse.Scroll = 1.0f;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.True(cam.ZoomedThisUpdate);
        Assert.True(cam.FocusDistance < before);

        // The next frame without a notch clears it.
        mouse.Scroll = 0.0f;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.ZoomedThisUpdate);

        // A wheel a modal tool owns is no zoom.
        mouse.Scroll = 1.0f;
        cam.Update(keyboard, mouse, 0.016f, false);
        Assert.False(cam.ZoomedThisUpdate);

        // Turning the camera is no zoom either.
        mouse.Scroll = 0.0f;
        mouse.Rmb = true;
        mouse.Dx = 40.0f;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.ZoomedThisUpdate);
    }

    /// FrameSphere stands back along its view until the sphere fits, pivoting on it: at once, or
    /// eased over GlideSeconds; the user taking the camera stops a glide.
    [Fact]
    public void FrameSphereStandsBackAlongItsViewUntilTheSphereFits()
    {
        EditorCamera cam = new EditorCamera();
        cam.Position = Float3.Zero;

        // Looking down -Z.
        cam.LookAt(new Float3(0.0f, 0.0f, -1.0f));
        Float3 forward = cam.Forward;
        const float FovY = 1.0472f;
        Float3 center = new Float3(10.0f, 2.0f, -30.0f);

        // At once: the direction kept, the pivot on the centre, the sphere inside the view.
        cam.FrameSphere(center, 2.0f, FovY, false);
        Assert.False(cam.IsGliding);
        Assert.True(Near(Dot(cam.Forward, forward), 1.0f));
        Float3 pivot = cam.Position + (cam.Forward * cam.FocusDistance);
        Assert.True(Near(pivot.X, center.X));
        Assert.True(Near(pivot.Y, center.Y));
        Assert.True(Near(pivot.Z, center.Z));

        // The sphere's angle fits the half view.
        Assert.True(2.0f / cam.FocusDistance <= Sin(0.5f * FovY));

        // Eased: there over GlideSeconds, not before, wherever it started.
        cam.Position = Float3.Zero;
        cam.FrameSphere(center, 2.0f, FovY);
        Assert.True(cam.IsGliding);
        cam.Advance(cam.GlideSeconds * 0.5f);
        Assert.True(cam.IsGliding);
        Float3 halfway = cam.Position;
        cam.Advance(cam.GlideSeconds);
        Assert.False(cam.IsGliding);

        // Half way was not there yet.
        Assert.True(Length(cam.Position - halfway) > 0.01f);
        Float3 settled = cam.Position + (cam.Forward * cam.FocusDistance);
        Assert.True(Near(settled.X, center.X));
        Assert.True(Near(settled.Z, center.Z));

        // The user taking the camera (a wheel notch) stops a glide where it is.
        cam.FrameSphere(new Float3(-50.0f, 0.0f, 0.0f), 1.0f, FovY);
        StubKeyboard keyboard = new StubKeyboard();
        StubMouse mouse = new StubMouse();
        mouse.Scroll = 1.0f;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.IsGliding);
    }

    [Fact]
    public void RightButtonFreeLookTurnsByDeltaTimesSensitivity()
    {
        EditorCamera cam = new EditorCamera();
        float yaw0 = cam.Yaw;
        float pitch0 = cam.Pitch;
        StubKeyboard keyboard = new StubKeyboard();
        StubMouse mouse = new StubMouse();
        mouse.Rmb = true;
        mouse.Dx = 100.0f;
        mouse.Dy = 50.0f;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.True(Near(cam.Yaw, yaw0 - (100.0f * cam.LookSensitivity)));
        Assert.True(Near(cam.Pitch, pitch0 - (50.0f * cam.LookSensitivity)));
    }

    [Fact]
    public void FliesAlongForwardForWWhileTheRightButtonIsHeld()
    {
        EditorCamera cam = new EditorCamera();
        cam.Position = Float3.Zero;
        Float3 fwd = cam.Forward;
        StubKeyboard keyboard = new StubKeyboard { WDown = true };
        StubMouse mouse = new StubMouse { Rmb = true };
        cam.Update(keyboard, mouse, 0.5f);
        Float3 expect = fwd * (cam.MoveSpeed * 0.5f);
        Assert.True(Near(cam.Position.X, expect.X));
        Assert.True(Near(cam.Position.Y, expect.Y));
        Assert.True(Near(cam.Position.Z, expect.Z));
    }

    [Fact]
    public void DoesNotFlyWhenTheRightButtonIsUp()
    {
        // W belongs to the gizmo shortcuts then.
        EditorCamera cam = new EditorCamera();
        cam.Position = new Float3(1.0f, 2.0f, 3.0f);
        StubKeyboard keyboard = new StubKeyboard { WDown = true };
        StubMouse mouse = new StubMouse();
        cam.Update(keyboard, mouse, 0.5f);
        Assert.True(Near(cam.Position.X, 1.0f));
        Assert.True(Near(cam.Position.Y, 2.0f));
        Assert.True(Near(cam.Position.Z, 3.0f));
    }

    /// The orthographic height is what the view spans at the pivot, and follows the zoom; switching
    /// keeps the eye and the pivot, and only the projection changes, to that height.
    [Fact]
    public void AnOrthographicHeightIsWhatTheViewSpansAtThePivotAndFollowsTheZoom()
    {
        EditorCamera cam = new EditorCamera();
        cam.FocusDistance = 10.0f;
        Assert.True(Near(cam.OrthoHeight, 2.0f * 10.0f * Tan(0.5f * cam.FovY)));

        // A zoom in halves it.
        cam.FocusDistance = 5.0f;
        Assert.True(Near(cam.OrthoHeight, 2.0f * 5.0f * Tan(0.5f * cam.FovY)));

        Float3 eye = cam.Position;
        cam.SetOrthographic(true);
        Assert.True(Near(cam.Position.X, eye.X));
        Assert.True(Near(cam.Position.Z, eye.Z));
        Float4x4 ortho = cam.Projection(2.0f);
        Assert.True(ortho.IsOrthographic);
        Assert.True(Near(2.0f / ortho.M[1][1], cam.OrthoHeight));
        Assert.True(Near(2.0f / ortho.M[0][0], cam.OrthoHeight * 2.0f));
        cam.SetOrthographic(false);
        Assert.False(cam.Projection(2.0f).IsOrthographic);
    }

    /// An orthographic ray runs along the view, from a point that moves with the pixel; a
    /// perspective one starts at the eye and fans out.
    [Fact]
    public void AnOrthographicRayRunsAlongTheViewFromAPointThatMovesWithThePixel()
    {
        EditorCamera cam = new EditorCamera();
        cam.LookAt(Float3.Zero);
        cam.SetOrthographic(true);
        cam.RayThrough(0.0f, 0.0f, 1.5f, out Float3 originA, out Float3 directionA);
        cam.RayThrough(1.0f, 1.0f, 1.5f, out Float3 originB, out Float3 directionB);
        Assert.True(Near(Dot(directionA, cam.Forward), 1.0f));
        Assert.True(Near(Dot(directionB, cam.Forward), 1.0f));

        // The corner's ray starts half the view up and half its width across from the centre's.
        Float3 offset = originB - originA;
        Assert.True(Near(Dot(offset, cam.Up), 0.5f * cam.OrthoHeight));
        Assert.True(Near(Dot(offset, cam.Right), 0.5f * cam.OrthoHeight * 1.5f));

        cam.SetOrthographic(false);
        cam.RayThrough(1.0f, 1.0f, 1.5f, out Float3 eyeOrigin, out directionB);
        Assert.True(Near(eyeOrigin.X, cam.Position.X));
        Assert.True(Dot(directionB, cam.Forward) < 0.95f);
    }

    /// Under orthographic the view draws from one view height behind its eye, showing the ground
    /// below the eye. An eye 12 m up, tipped 35 degrees down, zoomed out: the view is 34.6 m tall,
    /// so at the eye's plane its bottom edge lies under the ground, and the ground there is nearer
    /// than that plane, which a volume starting at it cut away.
    [Fact]
    public void AnOrthographicViewDrawsFromAViewHeightBackShowingTheGroundBelowTheEye()
    {
        EditorCamera cam = new EditorCamera();
        cam.Position = new Float3(0.0f, 12.0f, 10.0f);
        cam.Yaw = 0.0f;
        cam.Pitch = -0.61f;
        cam.FocusDistance = 30.0f;

        // Perspective draws from the eye.
        Assert.True(Near(cam.DrawPullBack, 0.0f));
        Assert.True(Near(cam.DrawEye.Z, cam.Position.Z));
        Assert.True(Near(cam.DrawFar, cam.FarZ));

        cam.SetOrthographic(true);
        Assert.True(Near(cam.DrawPullBack, cam.OrthoHeight));
        Float3 drawEye = cam.DrawEye;
        Assert.True(Near(Dot(cam.Position - drawEye, cam.Forward), cam.OrthoHeight));

        // The eye stays put, the far plane keeps its reach past it, and the projection says so.
        Assert.True(Near(cam.Position.Y, 12.0f));
        Assert.True(Near(cam.DrawFar, cam.FarZ + cam.OrthoHeight));
        Assert.True(Abs(cam.Projection(1.5f).ProjectionFarPlane - cam.DrawFar)
            < 0.001f * cam.DrawFar);

        // A ray through the bottom of the view starts on the draw eye's plane, so it finds the
        // ground below the eye, behind the eye's own plane.
        cam.RayThrough(0.0f, -1.0f, 1.5f, out Float3 origin, out Float3 direction);
        Assert.True(direction.Y < 0.0f);

        // Starting there matters to a pick, which takes the first hit past the origin: from the
        // eye's own plane it would never meet the ground behind that plane.
        Assert.True(Near(Dot(origin - drawEye, cam.Forward), 0.0f));
        Float3 hit = origin + (direction * (-origin.Y / direction.Y));

        // Behind the eye's plane, and past the near plane.
        Assert.True(Dot(hit - cam.Position, cam.Forward) < 0.0f);
        Assert.True(Dot(hit - drawEye, cam.Forward) >= cam.NearZ);

        // What stands two view heights behind the eye stays clipped.
        Float3 farBehind = cam.Position - (cam.Forward * (2.0f * cam.OrthoHeight));
        Assert.True(Dot(farBehind - drawEye, cam.Forward) < cam.NearZ);

        // Zooming in brings it closer: the reach follows the view height.
        cam.FocusDistance = 10.0f;
        Assert.True(Near(cam.DrawPullBack, cam.OrthoHeight));
    }

    /// A snap to an axis turns orthographic and looks straight down for a top view; a look away
    /// turns it back. Chosen by hand it stays through a look, and with the preference off a snap
    /// leaves the projection alone.
    [Fact]
    public void ASnapToAnAxisTurnsOrthographicAndTurningAwayTurnsItOff()
    {
        EditorCamera cam = new EditorCamera();

        // The top view.
        cam.SnapToAxis(0.0f, -EditorCamera.StraightPitch);
        Assert.True(cam.Orthographic);
        Assert.True(cam.IsOrthographicFromSnap);

        // Straight down, past the mouse look's limit.
        Assert.True(Near(cam.Forward.Y, -1.0f));

        StubKeyboard keyboard = new StubKeyboard();
        StubMouse mouse = new StubMouse { Rmb = true };

        // Held still: stays.
        cam.Update(keyboard, mouse, 0.016f);
        Assert.True(cam.Orthographic);
        mouse.Dx = 20.0f;

        // A look away: back to perspective.
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.Orthographic);

        cam.SetOrthographic(true);
        cam.Update(keyboard, mouse, 0.016f);

        // Chosen by hand, it stays through a look.
        Assert.True(cam.Orthographic);
        EditorCamera manual = new EditorCamera { AutoOrthographic = false };
        manual.SnapToAxis(0.0f, 0.0f);
        Assert.False(manual.Orthographic);
    }

    /// It asks for the pointer locked while its mouse drags it, and never locks the mouse itself:
    /// the viewport's router does that, for that surface alone.
    [Fact]
    public void ItAsksForThePointerLockedWhileItsMouseDragsItAndNeverLocksItItself()
    {
        EditorCamera cam = new EditorCamera();
        StubKeyboard keyboard = new StubKeyboard();
        StubMouse mouse = new StubMouse();
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.WantsPointerLock);

        // A look drag.
        mouse.Rmb = true;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.True(cam.WantsPointerLock);
        cam.Update(keyboard, mouse, 0.016f);
        Assert.True(cam.WantsPointerLock);

        // The viewport's router locks it.
        Assert.Equal(0, mouse.RelativeCalls);

        // Let go.
        mouse.Rmb = false;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.WantsPointerLock);

        // Held by Tab, the mouse is locked already: no ask for a drag.
        cam.MouseCaptured = true;
        mouse.Rmb = true;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.False(cam.WantsPointerLock);

        // The drag let go with no keyboard (the view never had the focus): no ask left over.
        cam.MouseCaptured = false;
        cam.Update(keyboard, mouse, 0.016f);
        Assert.True(cam.WantsPointerLock);
        mouse.Rmb = false;
        cam.Update(null, mouse, 0.016f);
        Assert.False(cam.WantsPointerLock);
    }

    [Fact]
    public void TheMouseWorksItWithNoKeyboardTheWheelZoomsTheKeysWait()
    {
        EditorCamera cam = new EditorCamera();
        StubMouse mouse = new StubMouse();
        float before = cam.FocusDistance;
        mouse.Scroll = 1.0f;
        cam.Update(null, mouse, 0.016f);
        Assert.True(cam.FocusDistance < before);
        Assert.True(cam.ZoomedThisUpdate);
        mouse.Scroll = 0.0f;

        // A right-button look turns it; with no keyboard there is no fly.
        Float3 at = cam.Position;
        float yaw = cam.Yaw;
        mouse.Rmb = true;
        mouse.Dx = 10.0f;
        cam.Update(null, mouse, 0.5f);
        Assert.NotEqual(yaw, cam.Yaw);
        Assert.Equal(at.X, cam.Position.X);
        Assert.Equal(at.Z, cam.Position.Z);
    }

    private static bool Near(float a, float b) => Abs(a - b) < 1e-3f;
}
