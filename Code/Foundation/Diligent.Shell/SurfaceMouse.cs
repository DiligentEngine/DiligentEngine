using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Shell;

/// The surface's mouse: the raw one transformed into content space and gated by whether the
/// surface is hovered or captured.
///
/// It implements IMouse, so code written against the shell's mouse works unchanged when handed
/// this instead. That substitutability is the whole point of the surface layer.
internal sealed class SurfaceMouse : IMouse
{
    private readonly InputSurface m_surface;

    /// The last Steps.
    private readonly List<MouseStep> m_steps = new List<MouseStep>();

    public SurfaceMouse(InputSurface surface) => m_surface = surface;

    /// Content space, already transformed by the surface's fit.
    public float X => m_surface.ContentMouse.X;

    public float Y => m_surface.ContentMouse.Y;

    /// Desktop space, so surface independent: it passes through untransformed.
    public float GlobalX => m_surface.Raw.Mouse.GlobalX;

    public float GlobalY => m_surface.Raw.Mouse.GlobalY;

    public float DeltaX => m_surface.ContentDelta.X;

    public float DeltaY => m_surface.ContentDelta.Y;

    // Gated on MouseActive rather than Hovered: a drag that leaves the rect keeps reporting,
    // because the press captured the pointer.
    public float ScrollX => m_surface.MouseActive ? m_surface.Raw.Mouse.ScrollX : 0.0f;

    public float ScrollY => m_surface.MouseActive ? m_surface.Raw.Mouse.ScrollY : 0.0f;

    public bool IsButtonDown(MouseButton button) =>
        m_surface.MouseActive && m_surface.Raw.Mouse.IsButtonDown(button);

    public bool IsButtonPressed(MouseButton button) =>
        m_surface.MouseActive && m_surface.Raw.Mouse.IsButtonPressed(button);

    public bool IsButtonReleased(MouseButton button) =>
        m_surface.MouseActive && m_surface.Raw.Mouse.IsButtonReleased(button);

    /// The raw mouse's steps in content space, while the surface has the mouse. A move or a press
    /// outside the surface (or in another window) is not its own and is left out; a release is
    /// kept wherever it happens, at the last place inside, since the press it ends was the
    /// surface's.
    public ReadOnlySpan<MouseStep> Steps
    {
        get
        {
            m_steps.Clear();
            if (!m_surface.MouseActive)
            {
                return ReadOnlySpan<MouseStep>.Empty;
            }

            Float2 last = m_surface.ContentMouse;
            ContentFit fit = m_surface.Fit;
            foreach (MouseStep step in m_surface.Raw.Mouse.Steps)
            {
                Float2 at = new Float2(0.0f, 0.0f);
                if ((step.Window != m_surface.Window) || !fit.ToContent(step.At, out at))
                {
                    if (step.Kind != MouseStepKind.Up)
                    {
                        continue;
                    }

                    at = last;
                }

                last = at;
                MouseStep mapped = step;
                mapped.At = at;
                m_steps.Add(mapped);
            }

            return CollectionsMarshal.AsSpan(m_steps);
        }
    }

    // Cursor and capture control are NOT gated: they act on the real device, and a surface asking
    // for a resize cursor means it.
    public bool RelativeMode => m_surface.Raw.Mouse.RelativeMode;

    public void SetRelativeMode(bool enabled)
    {
        m_surface.SetHoldsRelativeMode(enabled);
        m_surface.Raw.Mouse.SetRelativeMode(enabled);
    }

    public bool CursorVisible => m_surface.Raw.Mouse.CursorVisible;

    public void SetCursorVisible(bool visible) => m_surface.Raw.Mouse.SetCursorVisible(visible);

    public void SetCursor(CursorType cursor) => m_surface.Raw.Mouse.SetCursor(cursor);

    public void SetGlobalCapture(bool enabled) => m_surface.Raw.Mouse.SetGlobalCapture(enabled);
}
