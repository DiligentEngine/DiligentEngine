namespace Diligent.Shell.SDL3;

using System;
using Diligent.Core;
using global::SDL3;

/// Pointer state, its buttons latched like the keyboard's keys.
///
/// Deltas and scroll are per FRAME and reset by BeginFrame: they are "how much since last
/// time", so a frame with no motion has to read zero rather than the last motion again.
public sealed unsafe class SDL3Mouse : IMouse
{
    private SDL_Window m_window;
    private float m_x;
    private float m_y;
    private float m_deltaX;
    private float m_deltaY;
    private float m_scrollX;
    private float m_scrollY;
    private readonly ButtonLatch[] m_buttons = new ButtonLatch[(int)MouseButton.Count];

    /// This frame's.
    private readonly MouseStepLog m_steps = new MouseStepLog();
    private bool m_relative;

    /// Where relative mode began (the window the pointer was in, by id since the window may
    /// close while locked, and its place there), to put the cursor back when it ends: SDL
    /// leaves it wherever the hidden movement carried it.
    private uint m_relativeWindow;
    private float m_relativeX;
    private float m_relativeY;

    private bool m_cursorVisible = true;
    private bool m_globalCapture;
    private CursorType m_cursor = CursorType.Default;

    /// Created on first use and kept: making one per frame is a syscall per frame.
    private readonly SDL_Cursor[] m_cursors = new SDL_Cursor[(int)CursorType.Count];

    public float X => m_x;

    public float Y => m_y;

    /// Desktop space, asked of SDL each time rather than tracked: nothing feeds it through
    /// the event stream, and it is read rarely.
    public float GlobalX
    {
        get
        {
            float x = 0;
            float y = 0;
            // The return is the button mask, which this reads nothing from: the
            // position is what it came for. Discarded by name rather than ignored (CA1806).
            _ = SDL.SDL_GetGlobalMouseState(&x, &y);
            return x;
        }
    }

    public float GlobalY
    {
        get
        {
            float x = 0;
            float y = 0;
            _ = SDL.SDL_GetGlobalMouseState(&x, &y);
            return y;
        }
    }

    public float DeltaX => m_deltaX;

    public float DeltaY => m_deltaY;

    public float ScrollX => m_scrollX;

    public float ScrollY => m_scrollY;

    public bool IsButtonDown(MouseButton button) => m_buttons[Index(button)].Down;

    public bool IsButtonPressed(MouseButton button) => m_buttons[Index(button)].Pressed;

    public bool IsButtonReleased(MouseButton button) => m_buttons[Index(button)].Released;

    public ReadOnlySpan<MouseStep> Steps => m_steps.View;

    public bool RelativeMode => m_relative;

    /// What a first person camera uses: the pointer stops moving and only deltas arrive.
    ///
    /// SDL is told only of a change. It locks the window the pointer is in (a float's, not
    /// only the main one), and unlocking puts the cursor back where the lock began.
    public void SetRelativeMode(bool enabled)
    {
        if (enabled == m_relative)
        {
            return;
        }

        if (enabled)
        {
            SDL_Window window = SDL.SDL_GetMouseFocus();
            if (window.IsNull)
            {
                window = m_window;
            }

            float x = 0;
            float y = 0;
            _ = SDL.SDL_GetMouseState(&x, &y);
            m_relativeX = x;
            m_relativeY = y;
            m_relativeWindow = window.IsNull ? 0 : (uint)SDL.SDL_GetWindowID(window);
            if (!window.IsNull)
            {
                SDL.SDL_SetWindowRelativeMouseMode(window, true);
            }
        }
        else
        {
            SDL_Window window = (m_relativeWindow != 0)
                ? SDL.SDL_GetWindowFromID(m_relativeWindow)
                : default;
            if (!window.IsNull)
            {
                SDL.SDL_SetWindowRelativeMouseMode(window, false);

                // Back where the lock began, as the hand left it, not where the hidden
                // motion went.
                SDL.SDL_WarpMouseInWindow(window, m_relativeX, m_relativeY);
            }

            m_relativeWindow = 0;
        }

        m_relative = enabled;
    }

    public bool CursorVisible => m_cursorVisible;

    public void SetCursorVisible(bool visible)
    {
        m_cursorVisible = visible;
        if (visible)
        {
            SDL.SDL_ShowCursor();
        }
        else
        {
            SDL.SDL_HideCursor();
        }
    }

    /// Cached per type. A cursor SDL cannot make leaves the current one alone, which is
    /// better than the pointer disappearing.
    public void SetCursor(CursorType cursor)
    {
        m_cursor = cursor;
        int index = (int)cursor;
        if ((index < 0) || (index >= (int)CursorType.Count))
        {
            return;
        }

        if (m_cursors[index].IsNull)
        {
            m_cursors[index] = SDL.SDL_CreateSystemCursor(SystemCursor(cursor));
        }

        if (!m_cursors[index].IsNull)
        {
            SDL.SDL_SetCursor(m_cursors[index]);
        }
    }

    /// Keeps events coming while a button is held outside the window, which is what makes a
    /// drag that leaves the window still work.
    public void SetGlobalCapture(bool enabled)
    {
        m_globalCapture = enabled;
        SDL.SDL_CaptureMouse(enabled);
    }

    public void SetWindow(SDL_Window window) => m_window = window;

    /// Frees the cached cursors. Called BEFORE SDL_Quit, because freeing one afterwards
    /// calls into a torn down video subsystem.
    public void ReleaseCursors()
    {
        for (int i = 0; i < (int)CursorType.Count; i++)
        {
            if (!m_cursors[i].IsNull)
            {
                SDL.SDL_DestroyCursor(m_cursors[i]);
                m_cursors[i] = default;
            }
        }
    }

    /// Deltas ACCUMULATE within a frame: several motion events can arrive between pumps and
    /// the frame wants their sum, not the last one. Each event's place and window, and the
    /// modifiers held, go to the frame's steps too.
    public void OnMotion(float x, float y, float relativeX, float relativeY, uint window,
        KeyModifiers modifiers)
    {
        m_x = x;
        m_y = y;
        m_deltaX += relativeX;
        m_deltaY += relativeY;
        m_steps.Move(new Float2(x, y), window, modifiers);
    }

    public void OnButton(uint sdlButton, bool down, float x, float y, uint window,
        KeyModifiers modifiers)
    {
        MouseButton button = SDL3KeyMap.Mouse(sdlButton);
        if (button != MouseButton.Count)
        {
            m_buttons[Index(button)].Set(down);
            m_steps.Button(button, down, new Float2(x, y), window, modifiers);
        }
    }

    public void OnWheel(float x, float y)
    {
        m_scrollX += x;
        m_scrollY += y;
    }

    public void BeginFrame()
    {
        for (int i = 0; i < m_buttons.Length; i++)
        {
            m_buttons[i].BeginFrame();
        }

        m_steps.Clear();
        m_deltaX = 0;
        m_deltaY = 0;
        m_scrollX = 0;
        m_scrollY = 0;
    }

    private static int Index(MouseButton button)
    {
        int index = (int)button;
        return ((index >= 0) && (index < (int)MouseButton.Count)) ? index : 0;
    }

    private static SDL_SystemCursor SystemCursor(CursorType cursor) => cursor switch
    {
        CursorType.Pointer => SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER,
        CursorType.Text => SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT,
        CursorType.Wait => SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT,
        CursorType.Crosshair => SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR,
        CursorType.ResizeNWSE => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE,
        CursorType.ResizeNESW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE,
        CursorType.ResizeEW => SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE,
        CursorType.ResizeNS => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE,
        CursorType.Move => SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE,
        CursorType.NotAllowed => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED,
        _ => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
    };
}
