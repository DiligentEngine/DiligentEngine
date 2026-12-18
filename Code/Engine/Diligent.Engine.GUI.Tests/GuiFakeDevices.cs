using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Input;
using Diligent.Shell;

namespace Diligent.Engine.GUI.Tests;

/// A mouse a test moves and presses; a press or release shows as an edge for one frame (the
/// fixture's Frame carries Down into WasDown after the frame's lane).
public sealed class GuiFakeMouse : IMouse
{
    public bool Down;

    public bool WasDown;

    public float X { get; set; } = -100.0f;

    public float Y { get; set; } = -100.0f;

    public float GlobalX => X;

    public float GlobalY => Y;

    public float DeltaX => 0.0f;

    public float DeltaY => 0.0f;

    public float ScrollX => 0.0f;

    public float ScrollY => 0.0f;

    public bool RelativeMode => false;

    public bool CursorVisible => true;

    public bool IsButtonDown(MouseButton button) => (button == MouseButton.Left) && Down;

    public bool IsButtonPressed(MouseButton button) =>
        (button == MouseButton.Left) && Down && !WasDown;

    public bool IsButtonReleased(MouseButton button) =>
        (button == MouseButton.Left) && !Down && WasDown;

    /// The frame's steps: those the test wrote out (a slow frame's), else a move to the place and
    /// the edge there.
    public List<MouseStep> Written { get; } = [];

    private readonly List<MouseStep> m_derived = [];

    public ReadOnlySpan<MouseStep> Steps
    {
        get
        {
            if (Written.Count != 0)
            {
                return CollectionsMarshal.AsSpan(Written);
            }

            m_derived.Clear();
            m_derived.Add(new MouseStep(MouseStepKind.Move, MouseButton.Left, new Float2(X, Y)));
            if (Down != WasDown)
            {
                m_derived.Add(new MouseStep(Down ? MouseStepKind.Down : MouseStepKind.Up,
                    MouseButton.Left, new Float2(X, Y)));
            }

            return CollectionsMarshal.AsSpan(m_derived);
        }
    }

    public void SetRelativeMode(bool enabled)
    {
    }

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

/// Fingers a test puts down (normalized over an 800 x 600 screen) and lifts.
public sealed class GuiFakeTouch : ITouch
{
    public List<TouchPoint> Points { get; } = [];

    public int TouchCount => Points.Count;

    public bool HasTouch => Points.Count != 0;

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        point = default;
        if ((index < 0) || (index >= Points.Count))
        {
            return false;
        }

        point = Points[index];
        return true;
    }

    public void Put(ulong id, float x, float y)
    {
        Points.Clear();
        Points.Add(new TouchPoint(id, x / 800.0f, y / 600.0f, 1.0f, x, y));
    }
}

/// The engine's active input source as a test drives it: the mouse, a touch screen when present,
/// and this frame's events.
public sealed class GuiFakeDevices : IInputSourceProvider
{
    public GuiFakeMouse FakeMouse { get; } = new GuiFakeMouse();

    public GuiFakeTouch FakeTouch { get; } = new GuiFakeTouch();

    /// A touch screen; off, the devices are a desktop's.
    public bool TouchPresent;

    public List<InputEvent> Queue { get; } = [];

    public IKeyboard? Keyboard => null;

    public IMouse? Mouse => FakeMouse;

    public ITouch? Touch => TouchPresent ? FakeTouch : null;

    public int GamepadCount => 0;

    public IGamepad? GetGamepad(int index) => null;

    public Float2 PointerArea => new Float2(0.0f, 0.0f);

    public ReadOnlySpan<InputEvent> Events => System.Runtime.InteropServices
        .CollectionsMarshal.AsSpan(Queue);

    /// `key` pressed and let go this frame.
    public void Key(KeyCode key)
    {
        InputEvent down = default;
        down.Kind = InputEventKind.KeyDown;
        down.Key = key;
        Queue.Add(down);
        InputEvent up = down;
        up.Kind = InputEventKind.KeyUp;
        Queue.Add(up);
    }

    /// The frame read: its events gone, the mouse's buttons its last.
    public void EndOfFrame()
    {
        Queue.Clear();
        FakeMouse.WasDown = FakeMouse.Down;
        FakeMouse.Written.Clear();
    }
}
