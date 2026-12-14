using System;
using Diligent.Core;

namespace Diligent.Shell.Web;

/// The mouse, as a fold over the frame's DOM pointer events.
///
/// Positions are in the CANVAS's pixels, not the browser's CSS pixels: the shell scales them by
/// the device pixel ratio so a caller reading X and Y gets coordinates in the same space the
/// canvas renders in. Without that, everything a retina display draws is picked at half the
/// position it appears.
internal sealed unsafe class WebMouse : IMouse
{
    private const int Count = (int)MouseButton.Count;

    /// Each button's state and the frame's edges: a click whose press and release share a frame
    /// reads as both.
    private readonly ButtonLatch[] m_buttons = new ButtonLatch[Count];

    /// This frame's.
    private readonly MouseStepLog m_steps = new MouseStepLog();

    private float m_x;
    private float m_y;
    private float m_deltaX;
    private float m_deltaY;
    private float m_scrollX;
    private float m_scrollY;

    /// BORROWED: the manager's canvas selector, which a lock is asked for. It stays valid because
    /// the manager pins the selector bytes for as long as the shell lives.
    private byte* m_canvas;

    /// SetRelativeMode.
    private bool m_lockAsked;

    /// The browser holds the lock for the canvas.
    private bool m_locked;

    private bool m_cursorVisible = true;

    public float X => m_x;

    public float Y => m_y;

    /// A browser never reports a desktop position, so global is the canvas position.
    public float GlobalX => m_x;

    public float GlobalY => m_y;

    public float DeltaX => m_deltaX;

    public float DeltaY => m_deltaY;

    public float ScrollX => m_scrollX;

    public float ScrollY => m_scrollY;

    /// Relative mode is the browser's pointer lock. A page may lock the pointer only from a user
    /// action, so a lock asked outside one waits: the next press on the canvas asks the browser
    /// (RequestLockOnPress). RelativeMode reads the lock the browser holds, which its Escape ends;
    /// the ask stays, so a press locks it again until the game frees it.
    public bool RelativeMode => m_locked;

    public bool CursorVisible => m_cursorVisible;

    public bool IsButtonDown(MouseButton button) => m_buttons[Index(button)].Down;

    public bool IsButtonPressed(MouseButton button) => m_buttons[Index(button)].Pressed;

    public bool IsButtonReleased(MouseButton button) => m_buttons[Index(button)].Released;

    public ReadOnlySpan<MouseStep> Steps => m_steps.View;

    public void SetRelativeMode(bool enabled)
    {
        m_lockAsked = enabled;
        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        if (enabled && !m_locked && (m_canvas != null))
        {
            // Granted only in a user action.
            _ = EmscriptenHtml5.RequestPointerLock(m_canvas, 0);
        }
        else if (!enabled && m_locked)
        {
            _ = EmscriptenHtml5.ExitPointerLock();
        }
    }

    public void SetCursorVisible(bool visible) => m_cursorVisible = visible;

    /// A cursor shape is a CSS property of the canvas, which needs a DOM write this shell does
    /// not have a channel for yet.
    public void SetCursor(CursorType cursor)
    {
    }

    /// There is nothing outside the page to capture.
    public void SetGlobalCapture(bool enabled)
    {
    }

    /// Each event goes to the frame's steps too; a button's at the pointer's place.
    public void OnMotion(float x, float y, float deltaX, float deltaY, uint window,
        KeyModifiers modifiers)
    {
        m_x = x;
        m_y = y;
        m_deltaX += deltaX;
        m_deltaY += deltaY;
        m_steps.Move(new Float2(x, y), window, modifiers);
    }

    public void OnButton(MouseButton button, bool down, uint window, KeyModifiers modifiers)
    {
        m_buttons[Index(button)].Set(down);
        m_steps.Button(button, down, new Float2(m_x, m_y), window, modifiers);
    }

    /// The canvas a lock is asked for (its selector, pinned by the manager).
    public void SetCanvas(byte* selector) => m_canvas = selector;

    /// From a press on the canvas, a user action: a lock still asked is asked of the browser now.
    public void RequestLockOnPress()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        if (m_lockAsked && !m_locked && (m_canvas != null))
        {
            _ = EmscriptenHtml5.RequestPointerLock(m_canvas, 0);
        }
    }

    /// The browser's pointerlockchange: whether the canvas holds the lock now.
    public void OnLockChanged(bool locked) => m_locked = locked;

    public void OnWheel(float scrollX, float scrollY)
    {
        m_scrollX += scrollX;
        m_scrollY += scrollY;
    }

    public void BeginFrame()
    {
        Span<ButtonLatch> buttons = m_buttons;
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].BeginFrame();
        }

        m_steps.Clear();
        m_deltaX = 0.0f;
        m_deltaY = 0.0f;
        m_scrollX = 0.0f;
        m_scrollY = 0.0f;
    }

    /// Every button released, for a focus loss: a button held while the page loses focus never
    /// gets its mouseup.
    public void ReleaseAll()
    {
        Span<ButtonLatch> buttons = m_buttons;
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].Set(false);
        }
    }

    private static int Index(MouseButton button)
    {
        int raw = (int)button;
        return ((raw >= 0) && (raw < Count)) ? raw : 0;
    }
}
