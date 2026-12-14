using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Shell;

public enum MouseStepKind : byte
{
    Move,
    Down,
    Up,
}

/// One of the frame's mouse events as a mouse keeps it: a move, or a button going down or up,
/// where it happened (in the mouse's own coordinates, as X and Y), with the modifiers held and the
/// window it came from (0 when the source names none).
public struct MouseStep
{
    public MouseStepKind Kind = MouseStepKind.Move;

    /// Down and Up.
    public MouseButton Button = MouseButton.Left;

    public Float2 At = new Float2(0.0f, 0.0f);

    public KeyModifiers Modifiers = KeyModifiers.None;

    public uint Window = 0;

    public MouseStep()
    {
    }

    public MouseStep(MouseStepKind kind, MouseButton button, Float2 at,
        KeyModifiers modifiers = KeyModifiers.None, uint window = 0)
    {
        Kind = kind;
        Button = button;
        At = at;
        Modifiers = modifiers;
        Window = window;
    }
}

/// The frame's mouse steps in order, as a device records them. While no button is held, moves in
/// a row within one window are kept as the last, since hover needs only where the pointer came to
/// rest; while one is held every move is kept, so a drag or a stroke has all its points. Where
/// each press and release happened stays exact either way.
public sealed class MouseStepLog
{
    private readonly List<MouseStep> m_steps = new List<MouseStep>();

    /// The buttons down, by bit.
    private uint m_held;

    public void Move(Float2 at, uint window, KeyModifiers modifiers)
    {
        if ((m_held == 0) && (m_steps.Count > 0))
        {
            ref MouseStep back = ref CollectionsMarshal.AsSpan(m_steps)[m_steps.Count - 1];
            if ((back.Kind == MouseStepKind.Move) && (back.Window == window))
            {
                back.At = at;
                back.Modifiers = modifiers;
                return;
            }
        }

        m_steps.Add(new MouseStep(MouseStepKind.Move, MouseButton.Left, at, modifiers, window));
    }

    public void Button(MouseButton button, bool down, Float2 at, uint window,
        KeyModifiers modifiers)
    {
        uint bit = 1u << (int)button;
        m_held = down ? (m_held | bit) : (m_held & ~bit);
        m_steps.Add(new MouseStep(down ? MouseStepKind.Down : MouseStepKind.Up, button, at,
            modifiers, window));
    }

    /// Begins the next frame's steps; the buttons held stay held.
    public void Clear() => m_steps.Clear();

    public ReadOnlySpan<MouseStep> View => CollectionsMarshal.AsSpan(m_steps);
}
