using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;

namespace Diligent.Shell;

/// The single owner of hover, focus and capture across a set of surfaces.
///
/// One owner rather than each surface deciding for itself, because the answers are EXCLUSIVE:
/// exactly one surface is hovered, one focused, one holds the pointer while a button is down.
/// Surfaces deciding independently is how two viewports both conclude they are hovered and both
/// react to the same click.
///
/// Run once a frame, after the shell has pumped OS events.
///
/// IDisposable where the Beef had a destructor, and for the one thing that destructor did: a
/// pointer lock is state on the REAL mouse, so a router that goes away while holding one has to
/// give it back. Nothing else here needs releasing.
public sealed class InputRouter : IDisposable
{
    /// Frames capture may persist with no button down before the leak is reported. Roughly half a
    /// second at sixty frames a second: long enough not to fire on a frame where the release is
    /// still in flight, short enough to catch a stuck drag.
    private const uint CaptureLeakFrames = 30;

    private readonly IInputManager m_raw;
    private readonly List<InputSurface> m_surfaces = [];

    private InputSurface? m_hovered;
    private InputSurface? m_focused;
    private InputSurface? m_captured;

    /// The surface this router locked the pointer for.
    private InputSurface? m_lockedBy;

    private bool m_focusFollowsHover;
    private bool m_externalMouseCapture;
    private bool m_externalKeyboardCapture;

    private uint m_captureNoButtonFrames;
    private bool m_captureLeakLogged;

    public InputRouter(IInputManager raw) => m_raw = raw;

    public void Dispose() => Unlock();

    public void AddSurface(InputSurface? surface)
    {
        if (surface is not null)
        {
            m_surfaces.Add(surface);
        }
    }

    public void RemoveSurface(InputSurface surface)
    {
        _ = m_surfaces.Remove(surface);

        // A removed surface must not stay focused or capturing: the router would keep routing to
        // an object the caller is about to drop.
        if (m_focused == surface)
        {
            m_focused = null;
        }

        if (m_captured == surface)
        {
            m_captured = null;
        }

        if (m_hovered == surface)
        {
            m_hovered = null;
        }

        if (m_lockedBy == surface)
        {
            Unlock(); // a lock never outlives its surface
        }
    }

    /// The surface the pointer is locked for, or null.
    public InputSurface? PointerLockedBy => m_lockedBy;

    /// When on, hovering a surface also focuses it, so the keyboard follows the pointer. Off by
    /// default, where focus changes on a click.
    public void SetFocusFollowsHover(bool on) => m_focusFollowsHover = on;

    /// Lets an external overlay swallow input for a frame.
    ///
    /// While set, NO surface is hovered or focused, so a viewport camera ignores the wheel and
    /// the keys the overlay is using. Set each frame before Update.
    public void SetExternalCapture(bool mouse, bool keyboard)
    {
        m_externalMouseCapture = mouse;
        m_externalKeyboardCapture = keyboard;
    }

    public InputSurface? Hovered => m_hovered;

    public InputSurface? Focused => m_focused;

    public InputSurface? Captured => m_captured;

    /// Resolves the gate for every surface and pushes it.
    public void Update()
    {
        IMouse rawMouse = m_raw.Mouse;
        Float2 position = new Float2(rawMouse.X, rawMouse.Y);
        Float2 delta = new Float2(rawMouse.DeltaX, rawMouse.DeltaY);
        uint hoverWindow = m_raw.HoverWindow;

        ResolveHover(position, hoverWindow);
        HoldForRelativeMode(rawMouse);

        bool anyDown = rawMouse.IsButtonDown(MouseButton.Left)
            || rawMouse.IsButtonDown(MouseButton.Right)
            || rawMouse.IsButtonDown(MouseButton.Middle);
        bool anyPressed = rawMouse.IsButtonPressed(MouseButton.Left)
            || rawMouse.IsButtonPressed(MouseButton.Right)
            || rawMouse.IsButtonPressed(MouseButton.Middle);

        InputSurface? releasing = ResolveCapture(anyDown, anyPressed);
        ResolveFocus(anyPressed);

        InputSurface? target = m_captured ?? releasing ?? m_hovered;
        PushGates(position, delta, hoverWindow, target, releasing);
        ResolvePointerLock(rawMouse);
    }

    /// Only for the surface the pointer is pinned to, while it asks. This router changes the
    /// mouse's relative mode only when it locked it itself, so another router's surfaces (another
    /// page's viewport) and whatever else locks the window's mouse (a game's mouselook) are never
    /// undone from here.
    private void ResolvePointerLock(IMouse rawMouse)
    {
        InputSurface? locker = m_captured is not null && m_captured.WantsPointerLock
            ? m_captured
            : null;

        if (locker == m_lockedBy)
        {
            return;
        }

        if (locker is null)
        {
            Unlock();
            return;
        }

        if (m_lockedBy is null)
        {
            rawMouse.SetRelativeMode(true);
            rawMouse.SetCursorVisible(false);
        }

        m_lockedBy = locker;
    }

    private void Unlock()
    {
        if (m_lockedBy is null)
        {
            return;
        }

        m_lockedBy = null;

        IMouse? mouse = m_raw?.Mouse;
        if (mouse is not null)
        {
            mouse.SetRelativeMode(false);
            mouse.SetCursorVisible(true);
        }
    }

    /// The surface under the pointer. Last match wins, so the most recently added is treated as
    /// topmost.
    private void ResolveHover(Float2 position, uint hoverWindow)
    {
        m_hovered = null;
        if (m_externalMouseCapture)
        {
            return;
        }

        foreach (InputSurface surface in m_surfaces)
        {
            // Window first: a surface in another window cannot be under this pointer, however
            // well its rectangle happens to line up.
            if (surface.Window != hoverWindow)
            {
                continue;
            }

            if (surface.Fit.DstRect().Contains(position))
            {
                m_hovered = surface;
            }
        }
    }

    /// A surface whose own mouse holds relative mode (a game's mouse look) keeps the mouse: the
    /// hidden pointer still drifts in the window, and past the surface's edge its movement would
    /// stop reaching the game.
    private void HoldForRelativeMode(IMouse rawMouse)
    {
        if (!rawMouse.RelativeMode)
        {
            return;
        }

        foreach (InputSurface surface in m_surfaces)
        {
            if (surface.HoldsRelativeMode)
            {
                m_hovered = surface;
            }
        }
    }

    /// A held button pins the pointer to the surface the press STARTED on, so a drag that leaves
    /// the rectangle keeps reporting to it.
    ///
    /// Returns the surface whose capture the buttons' release ends this frame: it still takes this
    /// frame's input, so it reads the release wherever the pointer is (outside every surface, over
    /// another window). Dropped first, it would never see the release, and a reader of button
    /// edges (a GUI's press and release) would stay pressed.
    private InputSurface? ResolveCapture(bool anyDown, bool anyPressed)
    {
        InputSurface? before = m_captured;
        InputSurface? releasing = null;

        if (m_captured is not null && (!anyDown || m_externalMouseCapture))
        {
            if (!m_externalMouseCapture)
            {
                releasing = m_captured;
            }

            m_captured = null;
        }

        if (!m_externalMouseCapture && m_captured is null && m_hovered is not null && anyPressed)
        {
            m_captured = m_hovered;
        }

        // A drag that began elsewhere (another router's surface, as two pages' viewports side by
        // side, or the UI around them) only passes over this router's surfaces: none is hovered
        // until its buttons are let go, so none reads the held buttons as its own.
        if (anyDown && m_captured is null)
        {
            m_hovered = null;
        }

        if (m_captured != before)
        {
            m_captureNoButtonFrames = 0;
            m_captureLeakLogged = false;
        }

        // A watchdog, because a capture that never releases is a real and miserable bug: the
        // viewport keeps eating the mouse and nothing says why. Capture should have been released
        // above, so reaching here with no button down means something else is pinning it.
        if (m_captured is not null && !anyDown)
        {
            m_captureNoButtonFrames++;
            if (m_captureNoButtonFrames >= CaptureLeakFrames && !m_captureLeakLogged)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Input: viewport capture STUCK, held {m_captureNoButtonFrames} frames with "
                    + $"no mouse button down, so a button up was probably missed");
                m_captureLeakLogged = true;
            }
        }
        else
        {
            m_captureNoButtonFrames = 0;
        }

        return releasing;
    }

    private void ResolveFocus(bool anyPressed)
    {
        if (m_externalKeyboardCapture)
        {
            // An overlay text field has the keyboard, so typing must not also drive a viewport.
            m_focused = null;
        }
        else if (m_focusFollowsHover)
        {
            // Only on a hover: keeping the last focus means the keyboard survives the pointer
            // briefly leaving every surface.
            if (m_hovered is not null)
            {
                m_focused = m_hovered;
            }
        }
        else if (anyPressed && m_hovered is not null)
        {
            m_focused = m_hovered;
        }
    }

    private void PushGates(Float2 position, Float2 delta, uint hoverWindow, InputSurface? target,
        InputSurface? releasing)
    {
        foreach (InputSurface surface in m_surfaces)
        {
            // The last content position is KEPT when the pointer is not over this surface, so a
            // camera reading it mid drag does not see the value jump to the origin.
            Float2 content = surface.ContentMouse;
            if (surface.Window == hoverWindow && surface.Fit.ToContent(position,
                out Float2 mapped))
            {
                content = mapped;
            }

            // Only the target gets a delta. Every other surface reads zero, so a drag moves one
            // viewport rather than all of them.
            Float2 contentDelta = Float2.Zero;
            if (surface == target)
            {
                // Turned with a turned fit, then scaled.
                contentDelta = surface.Fit.ToContentDelta(delta);
            }

            surface.ApplyGate(surface == m_hovered, surface == m_focused,
                surface == m_captured || surface == releasing, content, contentDelta);
        }
    }
}
