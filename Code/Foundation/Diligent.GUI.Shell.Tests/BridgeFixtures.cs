using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Shell.Tests;

/// A keyboard whose modifiers a test sets; no key is ever down.
internal sealed class MockKeyboard : Diligent.Shell.IKeyboard
{
    public Diligent.Shell.KeyModifiers Mods { get; set; } = Diligent.Shell.KeyModifiers.None;

    public Diligent.Shell.KeyModifiers Modifiers => Mods;

    public bool IsKeyDown(Diligent.Shell.KeyCode key) => false;

    public bool IsKeyPressed(Diligent.Shell.KeyCode key) => false;

    public bool IsKeyReleased(Diligent.Shell.KeyCode key) => false;
}

/// A mouse at `At` (the origin by default) whose left press, right button and relative mode a test
/// sets, recording the cursor and visibility it is told.
internal sealed class MockMouse : Diligent.Shell.IMouse
{
    public bool LeftPressed { get; set; }

    public Float2 At { get; set; }

    public bool Relative { get; set; }

    public bool RightPressed { get; set; }

    public bool RightDown { get; set; }

    public bool RightReleased { get; set; }

    public Diligent.Shell.CursorType Cursor { get; set; } = Diligent.Shell.CursorType.Default;

    public int CursorSets { get; set; }

    public bool Visible { get; set; } = true;

    public int VisibilitySets { get; set; }

    public float X => At.X;

    public float Y => At.Y;

    public float GlobalX => 0.0f;

    public float GlobalY => 0.0f;

    public float DeltaX => 0.0f;

    public float DeltaY => 0.0f;

    public float ScrollX => 0.0f;

    public float ScrollY => 0.0f;

    public bool RelativeMode => Relative;

    public bool CursorVisible => Visible;

    public bool IsButtonDown(Diligent.Shell.MouseButton button) =>
        (button == Diligent.Shell.MouseButton.Right) && RightDown;

    public bool IsButtonPressed(Diligent.Shell.MouseButton button) =>
        ((button == Diligent.Shell.MouseButton.Left) && LeftPressed)
            || ((button == Diligent.Shell.MouseButton.Right) && RightPressed);

    public bool IsButtonReleased(Diligent.Shell.MouseButton button) =>
        (button == Diligent.Shell.MouseButton.Right) && RightReleased;

    /// The frame's steps from the flags: a move to `At`, then the presses, then the release.
    public Diligent.Shell.KeyModifiers Mods { get; set; } = Diligent.Shell.KeyModifiers.None;

    public uint Window { get; set; }

    private readonly List<Diligent.Shell.MouseStep> m_steps = [];

    public ReadOnlySpan<Diligent.Shell.MouseStep> Steps
    {
        get
        {
            m_steps.Clear();
            m_steps.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Move,
                Diligent.Shell.MouseButton.Left, At, Mods, Window));
            if (LeftPressed)
            {
                m_steps.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Down,
                    Diligent.Shell.MouseButton.Left, At, Mods, Window));
            }

            if (RightPressed)
            {
                m_steps.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Down,
                    Diligent.Shell.MouseButton.Right, At, Mods, Window));
            }

            if (RightReleased)
            {
                m_steps.Add(new Diligent.Shell.MouseStep(Diligent.Shell.MouseStepKind.Up,
                    Diligent.Shell.MouseButton.Right, At, Mods, Window));
            }

            return CollectionsMarshal.AsSpan(m_steps);
        }
    }

    public void SetRelativeMode(bool enabled)
    {
    }

    public void SetCursorVisible(bool visible)
    {
        Visible = visible;
        VisibilitySets++;
    }

    public void SetCursor(Diligent.Shell.CursorType cursor)
    {
        Cursor = cursor;
        CursorSets++;
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}

/// Fingers a test puts down and lifts.
internal sealed class MockTouch : Diligent.Shell.ITouch
{
    public List<Diligent.Shell.TouchPoint> Points { get; } = [];

    public int TouchCount => Points.Count;

    public bool HasTouch => Points.Count != 0;

    public bool GetTouchPoint(int index, out Diligent.Shell.TouchPoint point)
    {
        point = default;
        if ((index < 0) || (index >= TouchCount))
        {
            return false;
        }

        point = Points[index];
        return true;
    }
}

/// The devices a surface reads: the mock keyboard and mouse, and the mock touch when `withTouch`.
internal sealed class MockInputManager : Diligent.Shell.IInputManager
{
    private readonly bool m_withTouch;

    public MockInputManager(bool withTouch = false)
    {
        m_withTouch = withTouch;
    }

    public MockKeyboard KeyboardMock { get; } = new MockKeyboard();

    public MockMouse MouseMock { get; } = new MockMouse();

    public MockTouch TouchMock { get; } = new MockTouch();

    public Diligent.Shell.IKeyboard Keyboard => KeyboardMock;

    public Diligent.Shell.IMouse Mouse => MouseMock;

    // A manager with no touch at all: the surface hands the bridge null and it polls no fingers.
    // The Beef's interface let it answer null; C#'s is not nullable here, so the empty mock
    // stands in, which polls as no fingers do.
    public Diligent.Shell.ITouch Touch => m_withTouch ? TouchMock : EmptyTouch;

    public int GamepadCount => 0;

    public ReadOnlySpan<Diligent.Shell.InputEvent> Events => default;

    public uint HoverWindow => 0;

    public uint FocusedWindow => 0;

    private static MockTouch EmptyTouch { get; } = new MockTouch();

    public Diligent.Shell.IGamepad? GetGamepad(int index) => null;

    public void Update()
    {
    }
}

/// What the bridge tests share.
internal static class BridgeFixtures
{
    /// A root of a GUI of its own, `width` by `height`. NO RELEASE: the Beef's fixture released
    /// the context because the root's reference kept it, and the collector does both.
    public static SceneRoot NewScene(float width, float height)
    {
        SceneRoot root = new SceneRoot(new GUIContext())
        {
            Size = new Float2(width, height),
        };

        return root;
    }

    /// A plain node at `pos`, `size`.
    public static Node NewPanel(Float2 pos, Float2 size) => new Node
    {
        Size = size,
        Position = pos,
    };

    public static Diligent.Shell.InputEvent MouseMove(float x, float y) =>
        new Diligent.Shell.InputEvent
        {
            Kind = Diligent.Shell.InputEventKind.MouseMove,
            X = x,
            Y = y,
        };

    public static Diligent.Shell.InputEvent ButtonEvent(Diligent.Shell.InputEventKind kind,
        float x, float y, Diligent.Shell.MouseButton button,
        Diligent.Shell.KeyModifiers mods = Diligent.Shell.KeyModifiers.None) =>
        new Diligent.Shell.InputEvent
        {
            Kind = kind,
            X = x,
            Y = y,
            Button = button,
            Modifiers = mods,
        };

    public static Diligent.Shell.InputEvent Key(Diligent.Shell.InputEventKind kind,
        Diligent.Shell.KeyCode key,
        Diligent.Shell.KeyModifiers mods = Diligent.Shell.KeyModifiers.None) =>
        new Diligent.Shell.InputEvent
        {
            Kind = kind,
            Key = key,
            Modifiers = mods,
        };

    /// A TextInput (or `kind`) event carrying `text`, as UTF-8 bytes in its buffer.
    public static Diligent.Shell.InputEvent TextEvent(string text,
        Diligent.Shell.InputEventKind kind = Diligent.Shell.InputEventKind.TextInput)
    {
        Diligent.Shell.InputEvent e = new Diligent.Shell.InputEvent
        {
            Kind = kind,
        };

        Diligent.Shell.InputEvent.CopyEventText(ref e.Text, Encoding.UTF8.GetBytes(text));
        return e;
    }

    public static Diligent.Shell.InputEvent Pad(Diligent.Shell.InputEventKind kind,
        Diligent.Shell.GamepadButton button) =>
        new Diligent.Shell.InputEvent
        {
            Kind = kind,
            PadButton = button,
        };

    public static Diligent.Shell.InputEvent Stick(Diligent.Shell.GamepadAxis axis, float value) =>
        new Diligent.Shell.InputEvent
        {
            Kind = Diligent.Shell.InputEventKind.GamepadAxis,
            PadAxis = axis,
            Value = value,
        };

    /// A finger's event at (`nx`, `ny`), normalized over the window.
    public static Diligent.Shell.InputEvent Finger(Diligent.Shell.InputEventKind kind, ulong id,
        float nx, float ny) =>
        new Diligent.Shell.InputEvent
        {
            Kind = kind,
            TouchId = id,
            X = nx,
            Y = ny,
        };

    public static Diligent.Shell.DroppedFile Drop(uint window, float x, float y, string path) =>
        new Diligent.Shell.DroppedFile
        {
            Window = window,
            X = x,
            Y = y,
            Path = path,
        };

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        CoreMath.Abs(a - b) < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));
}
