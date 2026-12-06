using System;
using System.Collections.Generic;
using Diligent.Shell;

namespace Diligent.Input;

/// The kind of input the player is using now.
///
/// A game shows a button prompt for the device in hand, hides the cursor on a pad and the focus
/// ring under a mouse. None of that needs a GUI (a prompt in the 3D world), so the tracker lives
/// here, beside the actions, and a GUI's host passes its kind on. What to show for an action on
/// that kind (ShownBinding) lives here too.
public enum InputKind : byte
{
    /// The mouse, or a finger.
    Pointer,
    Keyboard,
    Pad,
}

/// The name a sheet or a script uses for an input kind.
///
/// The Beef put this on the enum itself; a C# enum holds nothing but its members, so it is an
/// extension beside it.
public static class InputKindNames
{
    /// "pointer", "keyboard" or "pad".
    public static string Name(this InputKind kind) => kind switch
    {
        InputKind.Keyboard => "keyboard",
        InputKind.Pad => "pad",
        InputKind.Pointer => "pointer",
        _ => "pointer",
    };
}

/// The binding to show for an action: what the player presses for it on the device in hand. One
/// answer for a GUI's prompts and a script's describe, so a sentence names the control a prompt
/// beside it shows.
public static class ShownBinding
{
    /// The kind of input a binding is for: a pad's sources are for the pad, touch is for the
    /// pointer, and the rest (keys, the mouse) are for the keyboard and the pointer alike.
    public static InputKind KindOf(Binding binding) => binding.Source switch
    {
        BindingSource.GamepadButton or BindingSource.GamepadAxis
            or BindingSource.GamepadStick => InputKind.Pad,
        BindingSource.TouchButton or BindingSource.TouchStick
            or BindingSource.TouchDrag => InputKind.Pointer,
        _ => InputKind.Keyboard,
    };

    /// The binding to show for action in set (empty: the highest-priority enabled set that has the
    /// action), for input of kind: the action's first binding of that kind (the keyboard's for the
    /// pointer, which has no keys of its own), else its first binding, else none.
    public static Binding? For(ActionRuntime? runtime, string action, string set, InputKind kind)
    {
        if ((runtime == null) || string.IsNullOrEmpty(action))
        {
            return null;
        }

        InputAction? found = null;
        int priority = 0;
        foreach (ActionSet candidate in runtime.Map.Sets)
        {
            if ((set.Length != 0)
                ? !string.Equals(candidate.Name, set, StringComparison.Ordinal)
                : !runtime.IsSetEnabled(candidate.Name))
            {
                continue;
            }

            if ((found != null) && (candidate.Priority <= priority))
            {
                continue;
            }

            foreach (InputAction a in candidate.Actions)
            {
                if (string.Equals(a.Name, action, StringComparison.Ordinal))
                {
                    found = a;
                    priority = candidate.Priority;
                    break;
                }
            }
        }

        if ((found == null) || (found.Bindings.Count == 0))
        {
            return null;
        }

        InputKind wanted = (kind == InputKind.Pad) ? InputKind.Pad : InputKind.Keyboard;
        foreach (Binding binding in found.Bindings)
        {
            if (KindOf(binding) == wanted)
            {
                return binding;
            }
        }

        return found.Bindings[0];
    }
}

/// Follows the kind of input in use from deliberate input only, so a resting stick or a nudged
/// desk does not flip it: a key pressed, a mouse button pressed, the mouse moved past a few pixels
/// or its wheel turned, a finger put down, a pad button pressed, a stick or trigger pushed past the
/// press point from inside it (a fresh push: one held there does not count again).
///
/// When a frame has several, a press outranks motion, and a pad outranks the keyboard, the keyboard
/// the mouse.
public sealed class InputKindTracker
{
    /// A pad's analog inputs at the last frame, one bit each: the two sticks, then the two
    /// triggers.
    private const int AnalogCount = 4;

    /// Per pad: its analog inputs past the threshold at the last frame.
    private readonly List<uint> m_padAnalog = [];
    private readonly List<Entry> m_listeners = [];

    private InputKind m_kind = InputKind.Pointer;
    private float m_stickThreshold = ActionRuntime.PressPoint;
    private float m_pointerThreshold = 3.0f;
    private int m_fingers;
    private uint m_nextToken;
    private bool m_notifying;

    public InputKind Kind => m_kind;

    /// How far a stick or a trigger must be pushed to count (0.5, the actions' press point).
    public float StickThreshold
    {
        get => m_stickThreshold;
        set => m_stickThreshold = float.Clamp(value, 0.0f, 1.0f);
    }

    /// How far the mouse must move in a frame to count, in its pixels (3).
    public float PointerThreshold
    {
        get => m_pointerThreshold;
        set => m_pointerThreshold = float.Max(0.0f, value);
    }

    /// Reads this frame's input from devices (after the shell's pump, once a frame) and changes
    /// the kind when deliberate input of another kind came, telling the listeners.
    public void Update(IInputSourceProvider devices)
    {
        if (Observe(devices, out InputKind seen))
        {
            SetKind(seen);
        }
    }

    /// Sets the kind (a host starting on a pad, a test); listeners hear a change.
    public void SetKind(InputKind kind)
    {
        if (kind == m_kind)
        {
            return;
        }

        m_kind = kind;
        m_notifying = true;
        for (int i = 0; i < m_listeners.Count; i++)
        {
            if (!m_listeners[i].Removed)
            {
                m_listeners[i].Callback(kind);
            }
        }

        m_notifying = false;
        for (int i = 0; i < m_listeners.Count;)
        {
            if (m_listeners[i].Removed)
            {
                m_listeners.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
    }

    /// Told each change of kind. Returns a token for RemoveListener.
    public uint AddListener(Action<InputKind> listener)
    {
        m_listeners.Add(new Entry(listener, ++m_nextToken));
        return m_nextToken;
    }

    /// False when the token is none of its. One removed from inside a listener goes once they
    /// return.
    public bool RemoveListener(uint token)
    {
        for (int i = 0; i < m_listeners.Count; i++)
        {
            if ((m_listeners[i].Token != token) || m_listeners[i].Removed)
            {
                continue;
            }

            if (m_notifying)
            {
                m_listeners[i].Removed = true;
            }
            else
            {
                m_listeners.RemoveAt(i);
            }

            return true;
        }

        return false;
    }

    private static float Length(float x, float y) => float.Sqrt((x * x) + (y * y));

    private bool Observe(IInputSourceProvider devices, out InputKind kind)
    {
        ArgumentNullException.ThrowIfNull(devices);

        kind = InputKind.Pointer;

        // A finger put down (read every frame, so the count stays current whatever wins).
        bool fingerDown = false;
        ITouch? touch = devices.Touch;
        if (touch != null)
        {
            int fingers = touch.TouchCount;
            fingerDown = fingers > m_fingers;
            m_fingers = fingers;
        }

        bool pad = false;
        int pads = devices.GamepadCount;
        while (m_padAnalog.Count < pads)
        {
            m_padAnalog.Add(0);
        }

        for (int p = 0; p < pads; p++)
        {
            IGamepad? gamepad = devices.GetGamepad(p);
            if ((gamepad == null) || !gamepad.Connected)
            {
                m_padAnalog[p] = 0;
                continue;
            }

            for (uint code = 0; code < (uint)GamepadButton.Count; code++)
            {
                pad = pad || gamepad.IsButtonPressed((GamepadButton)code);
            }

            Span<float> magnitudes =
            [
                Length(gamepad.Axis(GamepadAxis.LeftX), gamepad.Axis(GamepadAxis.LeftY)),
                Length(gamepad.Axis(GamepadAxis.RightX), gamepad.Axis(GamepadAxis.RightY)),
                gamepad.Axis(GamepadAxis.LeftTrigger),
                gamepad.Axis(GamepadAxis.RightTrigger),
            ];

            uint now = 0;
            for (int i = 0; i < AnalogCount; i++)
            {
                if (magnitudes[i] > m_stickThreshold)
                {
                    now |= 1u << i;
                }
            }

            // Pushed past it this frame, not held there.
            pad = pad || ((now & ~m_padAnalog[p]) != 0);
            m_padAnalog[p] = now;
        }

        if (pad)
        {
            kind = InputKind.Pad;
            return true;
        }

        IKeyboard? keyboard = devices.Keyboard;
        if (keyboard != null)
        {
            for (uint code = 1; code < (uint)KeyCode.Count; code++)
            {
                if (keyboard.IsKeyPressed((KeyCode)code))
                {
                    kind = InputKind.Keyboard;
                    return true;
                }
            }
        }

        bool pointer = fingerDown;
        IMouse? mouse = devices.Mouse;
        if (mouse != null)
        {
            for (uint code = 0; code < (uint)MouseButton.Count; code++)
            {
                pointer = pointer || mouse.IsButtonPressed((MouseButton)code);
            }

            float dx = mouse.DeltaX;
            float dy = mouse.DeltaY;
            pointer = pointer
                || (((dx * dx) + (dy * dy)) > (m_pointerThreshold * m_pointerThreshold))
                || (mouse.ScrollX != 0.0f) || (mouse.ScrollY != 0.0f);
        }

        if (pointer)
        {
            kind = InputKind.Pointer;
            return true;
        }

        return false;
    }

    /// The Beef's Entry was a struct whose Removed flag was written through the list; a class keeps
    /// that, since a struct in a List is a copy and the flag would be lost.
    private sealed class Entry
    {
        public Entry(Action<InputKind> callback, uint token)
        {
            Callback = callback;
            Token = token;
        }

        public Action<InputKind> Callback { get; }

        public uint Token { get; }

        public bool Removed { get; set; }
    }
}
