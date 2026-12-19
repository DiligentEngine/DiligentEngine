using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Input;

/// What one timeline entry does to the virtual devices.
public enum ScriptedInputKind
{
    /// A key goes down or up.
    Key,

    /// A mouse button goes down or up.
    MouseButton,

    /// The pointer moves to X, Y (window space).
    MouseMove,

    /// The wheel turns by X, Y.
    MouseWheel,

    /// A gamepad button goes down or up.
    PadButton,

    /// A gamepad axis takes Value.
    PadAxis,

    /// Text is typed: what a focused text field takes, as a platform's text input gives it. The
    /// keys that typed it are not pressed.
    Text,
}

/// One entry of a scripted input timeline: at At seconds since the script started, a key, button
/// or axis changes. Device level on purpose: a playtest goes through the project's input map the
/// way a player does.
public struct ScriptedInput
{
    public double At;
    public ScriptedInputKind Kind;
    public KeyCode Key;
    public MouseButton Button;
    public GamepadButton PadButton;
    public GamepadAxis PadAxis;
    public int Gamepad;
    public bool Down;
    public float X;
    public float Y;
    public float Value;

    /// Text: what is typed.
    public string? Text;
}

/// An input source driven by a timeline instead of devices: a virtual keyboard, mouse and
/// gamepads, and the event stream their changes make, for a playtest no one plays by hand.
///
/// Advance once per frame with the time since the script started: every entry due by then applies
/// in order, and the edges (pressed, released) and the events are that frame's, so a press and its
/// release landing in one frame still read as a press. Nothing real is merged in: where the user's
/// mouse is must not change a playtest.
public sealed class ScriptedInputSource : IInputSourceProvider
{
    /// The gamepads a timeline can address, 0 to 3.
    public const int MaxGamepads = 4;

    private readonly List<ScriptedInput> m_timeline = [];
    private readonly ScriptedKeyboard m_keyboard = new ScriptedKeyboard();
    private readonly ScriptedMouse m_mouse = new ScriptedMouse();
    private readonly ScriptedGamepad[] m_pads = new ScriptedGamepad[MaxGamepads];
    private readonly List<InputEvent> m_events = [];

    private int m_next;
    private int m_padCount;

    public ScriptedInputSource()
    {
        for (int i = 0; i < MaxGamepads; i++)
        {
            m_pads[i] = new ScriptedGamepad(i);
        }
    }

    public IKeyboard? Keyboard => m_keyboard;

    public IMouse? Mouse => m_mouse;

    /// The pads the timeline addresses: one past the highest index it names.
    public int GamepadCount => m_padCount;

    public ReadOnlySpan<InputEvent> Events => CollectionsMarshal.AsSpan(m_events);

    /// The time the last Advance moved to, in seconds since the script started.
    public double Time { get; private set; }

    /// Every entry has applied.
    public bool Finished => m_next >= m_timeline.Count;

    public int Count => m_timeline.Count;

    /// A key, mouse button, pad button or pad axis by its enum case name, case-insensitive: "D",
    /// "Space", "LeftShift"; "Left"; "South", "DPadUp"; "LeftX", "RightTrigger".
    public static bool ParseKey(string name, out KeyCode outKey) =>
        ParseName(name, out outKey);

    public static bool ParseMouseButton(string name, out MouseButton outButton) =>
        ParseName(name, out outButton);

    public static bool ParsePadButton(string name, out GamepadButton outButton) =>
        ParseName(name, out outButton);

    public static bool ParsePadAxis(string name, out GamepadAxis outAxis) =>
        ParseName(name, out outAxis);

    public IGamepad? GetGamepad(int index) =>
        ((index >= 0) && (index < m_padCount)) ? m_pads[index] : null;

    /// The window a MouseMove's x, y are measured in, so the pointer reads 0 to 1 over it; zero
    /// (the start) leaves the mouse no pointer.
    public Float2 PointerArea { get; set; }

    /// Adds an entry, kept in time order; entries at the same time apply in the order added.
    /// Refused (false) for a gamepad index outside 0 to MaxGamepads - 1.
    public bool Add(ScriptedInput input)
    {
        if (((input.Kind == ScriptedInputKind.PadButton)
                || (input.Kind == ScriptedInputKind.PadAxis))
            && ((input.Gamepad < 0) || (input.Gamepad >= MaxGamepads)))
        {
            return false;
        }

        int index = m_timeline.Count;
        while ((index > 0) && (m_timeline[index - 1].At > input.At))
        {
            index--;
        }

        m_timeline.Insert(index, input);
        if ((input.Kind == ScriptedInputKind.PadButton)
            || (input.Kind == ScriptedInputKind.PadAxis))
        {
            m_padCount = int.Max(m_padCount, input.Gamepad + 1);
        }

        return true;
    }

    /// One frame: this frame's edges and events are cleared, then every entry due by time applies.
    public void Advance(double time)
    {
        Time = time;
        m_events.Clear();
        m_keyboard.BeginFrame();
        m_mouse.BeginFrame();
        foreach (ScriptedGamepad pad in m_pads)
        {
            pad.BeginFrame();
        }

        while ((m_next < m_timeline.Count) && (m_timeline[m_next].At <= time))
        {
            Apply(m_timeline[m_next]);
            m_next++;
        }
    }

    /// Lets go of everything held, as a frame of its own: a run that ends with a key down must not
    /// leave the game believing it is still held.
    public void ReleaseAll()
    {
        m_events.Clear();
        m_keyboard.BeginFrame();
        m_mouse.BeginFrame();
        foreach (ScriptedGamepad pad in m_pads)
        {
            pad.BeginFrame();
        }

        for (int k = 0; k < (int)KeyCode.Count; k++)
        {
            if (m_keyboard.Down[k])
            {
                Apply(Entry(ScriptedInputKind.Key, (KeyCode)k, false));
            }
        }

        for (int b = 0; b < (int)MouseButton.Count; b++)
        {
            if (m_mouse.Down[b])
            {
                ScriptedInput input = default;
                input.Kind = ScriptedInputKind.MouseButton;
                input.Button = (MouseButton)b;
                Apply(input);
            }
        }

        foreach (ScriptedGamepad pad in m_pads)
        {
            for (int b = 0; b < (int)GamepadButton.Count; b++)
            {
                if (pad.Down[b])
                {
                    ScriptedInput input = default;
                    input.Kind = ScriptedInputKind.PadButton;
                    input.Gamepad = pad.Index;
                    input.PadButton = (GamepadButton)b;
                    Apply(input);
                }
            }

            for (int a = 0; a < (int)GamepadAxis.Count; a++)
            {
                if (pad.Axes[a] != 0)
                {
                    ScriptedInput input = default;
                    input.Kind = ScriptedInputKind.PadAxis;
                    input.Gamepad = pad.Index;
                    input.PadAxis = (GamepadAxis)a;
                    Apply(input);
                }
            }
        }
    }

    /// A control by its enum case name, case-insensitive.
    ///
    /// The Beef built a scratch String per case and compared it, stopping at each enum's Count so
    /// that only a real control parsed. Casting a loop counter to T is not available here: casting
    /// a boxed int unboxes, and every one of these enums is uint backed, so it throws. Walking the
    /// declared members instead gives the same set, and the one member they add is the Count
    /// sentinel, skipped by name because it is not a control.
    private static bool ParseName<T>(string name, out T outValue)
        where T : struct, Enum
    {
        outValue = default;
        foreach (T value in Enum.GetValues<T>())
        {
            string? text = Enum.GetName(value);
            if ((text == null) || string.Equals(text, "Count", StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(text, name, StringComparison.OrdinalIgnoreCase))
            {
                outValue = value;
                return true;
            }
        }

        return false;
    }

    private static ScriptedInput Entry(ScriptedInputKind kind, KeyCode key, bool down)
    {
        ScriptedInput input = default;
        input.Kind = kind;
        input.Key = key;
        input.Down = down;
        return input;
    }

    private void Apply(ScriptedInput input)
    {
        InputEvent e = default;
        switch (input.Kind)
        {
            case ScriptedInputKind.Key:
                if (!m_keyboard.Set(input.Key, input.Down))
                {
                    return;
                }

                e.Kind = input.Down ? InputEventKind.KeyDown : InputEventKind.KeyUp;
                e.Key = input.Key;
                e.Modifiers = m_keyboard.Modifiers;
                break;

            case ScriptedInputKind.MouseButton:
                if (!m_mouse.SetButton(input.Button, input.Down, m_keyboard.Modifiers))
                {
                    return;
                }

                e.Kind = input.Down
                    ? InputEventKind.MouseButtonDown : InputEventKind.MouseButtonUp;
                e.Button = input.Button;
                e.X = m_mouse.X;
                e.Y = m_mouse.Y;
                e.Modifiers = m_keyboard.Modifiers;
                break;

            case ScriptedInputKind.MouseMove:
                e.Kind = InputEventKind.MouseMove;
                e.DX = input.X - m_mouse.X;
                e.DY = input.Y - m_mouse.Y;
                m_mouse.MoveTo(input.X, input.Y, m_keyboard.Modifiers);
                e.X = input.X;
                e.Y = input.Y;
                break;

            case ScriptedInputKind.MouseWheel:
                m_mouse.Wheel(input.X, input.Y);
                e.Kind = InputEventKind.MouseWheel;
                e.X = input.X;
                e.Y = input.Y;
                break;

            case ScriptedInputKind.PadButton:
                if (!m_pads[input.Gamepad].SetButton(input.PadButton, input.Down))
                {
                    return;
                }

                e.Kind = input.Down
                    ? InputEventKind.GamepadButtonDown : InputEventKind.GamepadButtonUp;
                e.Gamepad = input.Gamepad;
                e.PadButton = input.PadButton;
                break;

            case ScriptedInputKind.PadAxis:
                m_pads[input.Gamepad].Axes[(int)input.PadAxis] = input.Value;
                e.Kind = InputEventKind.GamepadAxis;
                e.Gamepad = input.Gamepad;
                e.PadAxis = input.PadAxis;
                e.Value = input.Value;
                break;

            case ScriptedInputKind.Text:
                AddText(input.Text);
                return;

            default:
                return;
        }

        m_events.Add(e);
    }

    /// Typed text as TextInput events, as many as it takes: an event holds a few dozen bytes, and
    /// a platform's text input splits a long composition between whole characters as well.
    private void AddText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        int start = 0;
        while (start < bytes.Length)
        {
            InputEvent e = default;
            e.Kind = InputEventKind.TextInput;
            InputEvent.CopyEventText(ref e.Text, bytes.AsSpan(start));
            ReadOnlySpan<byte> copied = e.Text;
            int length = copied.IndexOf((byte)0);
            if (length <= 0)
            {
                return;
            }

            m_events.Add(e);
            start += length;
        }
    }
}

internal sealed class ScriptedKeyboard : IKeyboard
{
    private readonly bool[] m_pressed = new bool[(int)KeyCode.Count];
    private readonly bool[] m_released = new bool[(int)KeyCode.Count];

    public bool[] Down { get; } = new bool[(int)KeyCode.Count];

    public KeyModifiers Modifiers
    {
        get
        {
            KeyModifiers m = KeyModifiers.None;
            if (Down[(int)KeyCode.LeftShift])
            {
                m |= KeyModifiers.LeftShift;
            }

            if (Down[(int)KeyCode.RightShift])
            {
                m |= KeyModifiers.RightShift;
            }

            if (Down[(int)KeyCode.LeftCtrl])
            {
                m |= KeyModifiers.LeftCtrl;
            }

            if (Down[(int)KeyCode.RightCtrl])
            {
                m |= KeyModifiers.RightCtrl;
            }

            if (Down[(int)KeyCode.LeftAlt])
            {
                m |= KeyModifiers.LeftAlt;
            }

            if (Down[(int)KeyCode.RightAlt])
            {
                m |= KeyModifiers.RightAlt;
            }

            if (Down[(int)KeyCode.LeftGui])
            {
                m |= KeyModifiers.LeftGui;
            }

            if (Down[(int)KeyCode.RightGui])
            {
                m |= KeyModifiers.RightGui;
            }

            return m;
        }
    }

    public void BeginFrame()
    {
        Array.Clear(m_pressed);
        Array.Clear(m_released);
    }

    /// False when the key already was in that state: no edge, no event.
    public bool Set(KeyCode key, bool down)
    {
        int k = (int)key;
        if ((k <= 0) || (k >= (int)KeyCode.Count) || (Down[k] == down))
        {
            return false;
        }

        Down[k] = down;
        if (down)
        {
            m_pressed[k] = true;
        }
        else
        {
            m_released[k] = true;
        }

        return true;
    }

    public bool IsKeyDown(KeyCode key) =>
        ((int)key < (int)KeyCode.Count) && Down[(int)key];

    public bool IsKeyPressed(KeyCode key) =>
        ((int)key < (int)KeyCode.Count) && m_pressed[(int)key];

    public bool IsKeyReleased(KeyCode key) =>
        ((int)key < (int)KeyCode.Count) && m_released[(int)key];
}

internal sealed class ScriptedMouse : IMouse
{
    private readonly bool[] m_pressed = new bool[(int)MouseButton.Count];
    private readonly bool[] m_released = new bool[(int)MouseButton.Count];

    /// This frame's.
    private readonly MouseStepLog m_steps = new MouseStepLog();
    private float m_x;
    private float m_y;
    private float m_deltaX;
    private float m_deltaY;
    private float m_scrollX;
    private float m_scrollY;
    private bool m_relative;
    private bool m_cursorVisible = true;

    public bool[] Down { get; } = new bool[(int)MouseButton.Count];

    public float X => m_x;

    public float Y => m_y;

    public float GlobalX => m_x;

    public float GlobalY => m_y;

    public float DeltaX => m_deltaX;

    public float DeltaY => m_deltaY;

    public float ScrollX => m_scrollX;

    public float ScrollY => m_scrollY;

    public bool RelativeMode => m_relative;

    public bool CursorVisible => m_cursorVisible;

    public void BeginFrame()
    {
        Array.Clear(m_pressed);
        Array.Clear(m_released);
        m_steps.Clear();
        m_deltaX = 0;
        m_deltaY = 0;
        m_scrollX = 0;
        m_scrollY = 0;
    }

    /// Each goes to the frame's steps too, with the keyboard's modifiers at the time.
    public bool SetButton(MouseButton button, bool down, KeyModifiers modifiers)
    {
        int b = (int)button;
        if ((b >= (int)MouseButton.Count) || (Down[b] == down))
        {
            return false;
        }

        Down[b] = down;
        if (down)
        {
            m_pressed[b] = true;
        }
        else
        {
            m_released[b] = true;
        }

        m_steps.Button(button, down, new Float2(m_x, m_y), 0, modifiers);
        return true;
    }

    public void MoveTo(float x, float y, KeyModifiers modifiers)
    {
        m_deltaX += x - m_x;
        m_deltaY += y - m_y;
        m_x = x;
        m_y = y;
        m_steps.Move(new Float2(x, y), 0, modifiers);
    }

    public void Wheel(float x, float y)
    {
        m_scrollX += x;
        m_scrollY += y;
    }

    public bool IsButtonDown(MouseButton button) =>
        ((int)button < (int)MouseButton.Count) && Down[(int)button];

    public bool IsButtonPressed(MouseButton button) =>
        ((int)button < (int)MouseButton.Count) && m_pressed[(int)button];

    public bool IsButtonReleased(MouseButton button) =>
        ((int)button < (int)MouseButton.Count) && m_released[(int)button];

    public ReadOnlySpan<MouseStep> Steps => m_steps.View;

    public void SetRelativeMode(bool enabled) => m_relative = enabled;

    public void SetCursorVisible(bool visible) => m_cursorVisible = visible;

    public void SetCursor(CursorType cursor)
    {
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}

internal sealed class ScriptedGamepad : IGamepad
{
    private readonly bool[] m_pressed = new bool[(int)GamepadButton.Count];
    private readonly bool[] m_released = new bool[(int)GamepadButton.Count];

    public ScriptedGamepad(int index)
    {
        Index = index;
        Name = string.Create(CultureInfo.InvariantCulture, $"Scripted pad {index}");
    }

    public bool[] Down { get; } = new bool[(int)GamepadButton.Count];

    public float[] Axes { get; } = new float[(int)GamepadAxis.Count];

    public int Index { get; }

    public string Name { get; }

    public bool Connected => true;

    public void BeginFrame()
    {
        Array.Clear(m_pressed);
        Array.Clear(m_released);
    }

    public bool SetButton(GamepadButton button, bool down)
    {
        int b = (int)button;
        if ((b >= (int)GamepadButton.Count) || (Down[b] == down))
        {
            return false;
        }

        Down[b] = down;
        if (down)
        {
            m_pressed[b] = true;
        }
        else
        {
            m_released[b] = true;
        }

        return true;
    }

    public bool IsButtonDown(GamepadButton button) =>
        ((int)button < (int)GamepadButton.Count) && Down[(int)button];

    public bool IsButtonPressed(GamepadButton button) =>
        ((int)button < (int)GamepadButton.Count) && m_pressed[(int)button];

    public bool IsButtonReleased(GamepadButton button) =>
        ((int)button < (int)GamepadButton.Count) && m_released[(int)button];

    public float Axis(GamepadAxis axis) =>
        ((int)axis < (int)GamepadAxis.Count) ? Axes[(int)axis] : 0;

    public void SetRumble(float lowFrequency, float highFrequency, uint durationMs)
    {
    }
}
