using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Engine.GUI;

/// The mouse as a world panel (or a fitted screen tier) sees it: at the point the pointer falls in
/// its pixels, with the frame's steps in its pixels too; its buttons, wheel and the rest the real
/// one's, which it BORROWS, as it borrows the steps.
public sealed class GuiPanelMouse : IMouse
{
    private readonly IMouse m_mouse;
    private readonly Float2 m_at;
    private readonly List<MouseStep> m_steps;

    public GuiPanelMouse(IMouse mouse, Float2 at, List<MouseStep> steps)
    {
        m_mouse = mouse;
        m_at = at;
        m_steps = steps;
    }

    public float X => m_at.X;

    public float Y => m_at.Y;

    public float GlobalX => m_mouse.GlobalX;

    public float GlobalY => m_mouse.GlobalY;

    public float DeltaX => m_mouse.DeltaX;

    public float DeltaY => m_mouse.DeltaY;

    public float ScrollX => m_mouse.ScrollX;

    public float ScrollY => m_mouse.ScrollY;

    public bool RelativeMode => m_mouse.RelativeMode;

    public bool CursorVisible => m_mouse.CursorVisible;

    public bool IsButtonDown(MouseButton button) => m_mouse.IsButtonDown(button);

    public bool IsButtonPressed(MouseButton button) => m_mouse.IsButtonPressed(button);

    public bool IsButtonReleased(MouseButton button) => m_mouse.IsButtonReleased(button);

    public ReadOnlySpan<MouseStep> Steps => CollectionsMarshal.AsSpan(m_steps);

    public void SetRelativeMode(bool enabled) => m_mouse.SetRelativeMode(enabled);

    public void SetCursorVisible(bool visible) => m_mouse.SetCursorVisible(visible);

    public void SetCursor(CursorType cursor) => m_mouse.SetCursor(cursor);

    public void SetGlobalCapture(bool enabled) => m_mouse.SetGlobalCapture(enabled);
}
