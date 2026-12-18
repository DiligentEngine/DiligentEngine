using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Shell;

namespace Diligent.Input.Tests;

/// A mouse whose deltas and buttons a test sets directly.
internal sealed class FakeMouse : IMouse
{
    private readonly bool[] m_down = new bool[8];
    private readonly bool[] m_pressed = new bool[8];

    public float DeltaX { get; set; }

    public float DeltaY { get; set; }

    public float ScrollY { get; set; }

    public float X { get; set; }

    public float Y { get; set; }

    public float GlobalX => 0.0f;

    public float GlobalY => 0.0f;

    public float ScrollX => 0.0f;

    /// What a pointer lock last set, and the SetRelativeMode calls (every one, and those that
    /// changed it).
    public bool Relative { get; set; }

    public int RelativeCalls { get; set; }

    public int RelativeChanges { get; set; }

    public bool Visible { get; set; } = true;

    public bool RelativeMode => Relative;

    public bool CursorVisible => Visible;

    public bool IsButtonDown(MouseButton button) => m_down[(uint)button & 7];

    public bool IsButtonPressed(MouseButton button) => m_pressed[(uint)button & 7];

    public bool IsButtonReleased(MouseButton button) => false;

    /// This frame's, as the test writes them.
    public List<MouseStep> StepList = new List<MouseStep>();

    public ReadOnlySpan<MouseStep> Steps => CollectionsMarshal.AsSpan(StepList);

    public void SetDown(MouseButton button, bool value = true) =>
        m_down[(uint)button & 7] = value;

    public void SetPressed(MouseButton button, bool value = true) =>
        m_pressed[(uint)button & 7] = value;

    public void SetRelativeMode(bool enabled)
    {
        RelativeCalls++;
        if (enabled != Relative)
        {
            RelativeChanges++;
        }

        Relative = enabled;
    }

    public void SetCursorVisible(bool visible) => Visible = visible;

    public void SetCursor(CursorType cursor)
    {
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}
