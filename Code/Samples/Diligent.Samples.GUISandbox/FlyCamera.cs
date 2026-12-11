using Diligent.Core;
using Diligent.Shell;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Samples.GUISandbox;

/// The free fly camera every dev sample uses: WASD and QE to move, hold the right button or press
/// Tab to look, Shift to move fast, Alt with the left button to orbit, the middle button to pan and
/// the wheel to dolly.
///
/// It is driven from DEVICES rather than from a window, so passing an input surface's gated
/// keyboard and mouse confines it to one viewport: the camera stops the moment the pointer leaves,
/// with no knowledge of the viewport on its part.
///
/// IT LIVES HERE, not in a shared samples library: the Beef kept it in Samples.Common, which this
/// port has not brought over, and the sandbox's Viewport page is its only C# caller so far.
public struct FlyCamera
{
    public Float3 Position = new Float3(0.0f, 14.0f, 30.0f);

    /// Zero looks down negative Z.
    public float Yaw = 0.0f;
    public float Pitch = -0.3f;
    public bool MouseCaptured = false;

    public float MoveSpeed = 50.0f;
    public float FastSpeed = 200.0f;
    public float LookSensitivity = 0.003f;

    /// World units per wheel notch.
    public float ZoomSpeed = 3.0f;

    /// How far ahead the orbit pivot sits.
    public float FocusDistance = 20.0f;

    /// Scaled by the focus distance, so a pan feels the same however far out the camera is.
    public float PanSensitivity = 0.0015f;

    public FlyCamera()
    {
    }

    /// Yaw about world up, then pitch about the camera's own right.
    public readonly Quaternion Rotation =>
        Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), Yaw)
        * Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), Pitch);

    public readonly Float3 Up =>
        CoreMath.RotateVector(Rotation, new Float3(0.0f, 1.0f, 0.0f));

    public readonly Float3 Forward =>
        CoreMath.RotateVector(Rotation, new Float3(0.0f, 0.0f, -1.0f));

    public readonly Float3 Right =>
        CoreMath.RotateVector(Rotation, new Float3(1.0f, 0.0f, 0.0f));

    /// A frame of input. A null keyboard means the camera is not being driven at all this frame,
    /// which is what a gated surface hands over when the pointer is elsewhere.
    public void Update(IKeyboard? keyboard, IMouse? mouse, float deltaTime)
    {
        if (keyboard == null)
        {
            return;
        }

        if (mouse != null)
        {
            ApplyMouse(keyboard, mouse);
        }

        ApplyMovement(keyboard, deltaTime);
    }

    private void ApplyMouse(IKeyboard keyboard, IMouse mouse)
    {
        if (keyboard.IsKeyPressed(KeyCode.Tab))
        {
            MouseCaptured = !MouseCaptured;
            mouse.SetRelativeMode(MouseCaptured);
            mouse.SetCursorVisible(!MouseCaptured);
        }

        bool alt = keyboard.IsKeyDown(KeyCode.LeftAlt) || keyboard.IsKeyDown(KeyCode.RightAlt);
        if (alt && mouse.IsButtonDown(MouseButton.Left))
        {
            // Turntable orbit: the pivot ahead of the camera stays put while the camera swings
            // around it.
            Float3 focus = Position + (Forward * FocusDistance);
            Look(mouse);
            Position = focus - (Forward * FocusDistance);
        }
        else if (MouseCaptured || mouse.IsButtonDown(MouseButton.Right))
        {
            Look(mouse);
        }

        // The content follows the cursor, so the camera moves the other way.
        if (mouse.IsButtonDown(MouseButton.Middle))
        {
            float scale = PanSensitivity * FocusDistance;
            Position = Position - (Right * (mouse.DeltaX * scale))
                + (Up * (mouse.DeltaY * scale));
        }

        float scroll = mouse.ScrollY;
        if (scroll != 0.0f)
        {
            Position += Forward * (scroll * ZoomSpeed);

            // The pivot tracks the zoom, or orbiting after a dolly swings around nothing.
            FocusDistance = CoreMath.Max(1.0f, FocusDistance - (scroll * ZoomSpeed));
        }
    }

    private void Look(IMouse mouse)
    {
        Yaw -= mouse.DeltaX * LookSensitivity;
        Pitch -= mouse.DeltaY * LookSensitivity;

        // Just shy of straight up or down, because either flips the horizon.
        Pitch = CoreMath.Clamp(Pitch, -1.55f, 1.55f);
    }

    private void ApplyMovement(IKeyboard keyboard, float deltaTime)
    {
        Float3 forward = Forward;
        Float3 right = Right;
        float speed = (keyboard.IsKeyDown(KeyCode.LeftShift) ? FastSpeed : MoveSpeed) * deltaTime;

        Float3 move = Float3.Zero;
        if (keyboard.IsKeyDown(KeyCode.W))
        {
            move += forward;
        }

        if (keyboard.IsKeyDown(KeyCode.S))
        {
            move -= forward;
        }

        if (keyboard.IsKeyDown(KeyCode.D))
        {
            move += right;
        }

        if (keyboard.IsKeyDown(KeyCode.A))
        {
            move -= right;
        }

        if (keyboard.IsKeyDown(KeyCode.E))
        {
            move += new Float3(0.0f, 1.0f, 0.0f);
        }

        if (keyboard.IsKeyDown(KeyCode.Q))
        {
            move -= new Float3(0.0f, 1.0f, 0.0f);
        }

        // NORMALISED, so moving diagonally is not faster than moving straight.
        if (CoreMath.Dot(move, move) > 0.0f)
        {
            Position += CoreMath.Normalized(move) * speed;
        }
    }
}
