using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Input;
using Diligent.Shell;

namespace Diligent.Engine.Input;

/// The devices of another source with the MOUSE and the TOUCHES mapped into a fitted content
/// space: a game drawn at a fixed render resolution and fitted into its window reads its pointer in
/// render pixels, wherever the window puts the image, and a finger normalized over that image
/// (where its touch regions are). A turned present turns them back, so a game reads them in its own
/// frame. The keyboard, the pads and the event stream pass through.
///
/// Ungated, unlike an editor viewport's surface: it is the whole window's input, so a player who
/// never moves the mouse still has the keyboard. Over a letterbox bar the pointer maps outside the
/// render area rather than vanishing.
public sealed class FittedInputSource : IInputSourceProvider
{
    private readonly FittedMouse m_mouse;
    private readonly FittedTouch m_touch;

    /// The window region (the region) and the render resolution (the content) with the fit. The
    /// owner keeps the region current as the window resizes.
    public ContentFit Fit = new ContentFit();

    /// The window's pixels per window unit, across and down. The pointer arrives in window units
    /// and the fit's region is in pixels, so the pointer is scaled first: one except on a scaled
    /// display (a desktop at 150%, a Retina screen).
    public Float2 PixelsPerUnit = new Float2(1.0f, 1.0f);

    public FittedInputSource(IInputSourceProvider inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        Inner = inner;
        m_mouse = new FittedMouse(this);
        m_touch = new FittedTouch(this);
    }

    /// BORROWED: the source whose devices this presents.
    public IInputSourceProvider Inner { get; }

    public IKeyboard? Keyboard => Inner.Keyboard;

    public IMouse? Mouse => (Inner.Mouse != null) ? m_mouse : null;

    public int GamepadCount => Inner.GamepadCount;

    public IGamepad? GetGamepad(int index) => Inner.GetGamepad(index);

    /// The render resolution: the pointer reads in its pixels.
    public Float2 PointerArea => Fit.ContentSize;

    public ITouch? Touch => (Inner.Touch != null) ? m_touch : null;

    public ReadOnlySpan<InputEvent> Events => Inner.Events;

    /// A window point in render pixels, through the fit (its turn included) and without the bars'
    /// clamp.
    public Float2 ToContent(Float2 point) =>
        Fit.ToContentUnclamped(new Float2(point.X * PixelsPerUnit.X, point.Y * PixelsPerUnit.Y));

    /// A pointer movement in window units, in render pixels.
    public Float2 ToContentDelta(Float2 delta) =>
        Fit.ToContentDelta(new Float2(delta.X * PixelsPerUnit.X, delta.Y * PixelsPerUnit.Y));
}

/// The inner mouse, its position and motion in the fitted content space.
public sealed class FittedMouse : IMouse
{
    /// BORROWED: the source it belongs to.
    private readonly FittedInputSource m_source;

    /// The last Steps.
    private readonly List<MouseStep> m_steps = new List<MouseStep>();

    public FittedMouse(FittedInputSource source) => m_source = source;

    public float X => m_source.ToContent(new Float2(Raw.X, Raw.Y)).X;

    public float Y => m_source.ToContent(new Float2(Raw.X, Raw.Y)).Y;

    public float GlobalX => Raw.GlobalX;

    public float GlobalY => Raw.GlobalY;

    /// Motion in render pixels too, so a look speed does not change with the window's size. Turned
    /// with the content as well as scaled: on a turned present, moving the mouse up the window
    /// moves right across the game.
    public float DeltaX => m_source.ToContentDelta(new Float2(Raw.DeltaX, Raw.DeltaY)).X;

    public float DeltaY => m_source.ToContentDelta(new Float2(Raw.DeltaX, Raw.DeltaY)).Y;

    public float ScrollX => Raw.ScrollX;

    public float ScrollY => Raw.ScrollY;

    public bool RelativeMode => Raw.RelativeMode;

    public bool CursorVisible => Raw.CursorVisible;

    private IMouse Raw => m_source.Inner.Mouse!;

    public bool IsButtonDown(MouseButton button) => Raw.IsButtonDown(button);

    public bool IsButtonPressed(MouseButton button) => Raw.IsButtonPressed(button);

    public bool IsButtonReleased(MouseButton button) => Raw.IsButtonReleased(button);

    /// The inner mouse's steps, each in the fitted content space.
    public ReadOnlySpan<MouseStep> Steps
    {
        get
        {
            m_steps.Clear();
            foreach (MouseStep step in Raw.Steps)
            {
                MouseStep mapped = step;
                mapped.At = m_source.ToContent(step.At);
                m_steps.Add(mapped);
            }

            return CollectionsMarshal.AsSpan(m_steps);
        }
    }

    public void SetRelativeMode(bool enabled) => Raw.SetRelativeMode(enabled);

    public void SetCursorVisible(bool visible) => Raw.SetCursorVisible(visible);

    public void SetCursor(CursorType cursor) => Raw.SetCursor(cursor);

    public void SetGlobalCapture(bool enabled) => Raw.SetGlobalCapture(enabled);
}

/// The inner touches through the fit: PointerX and PointerY in render pixels, X and Y normalized
/// over them.
public sealed class FittedTouch : ITouch
{
    /// BORROWED: the source it belongs to.
    private readonly FittedInputSource m_source;

    public FittedTouch(FittedInputSource source) => m_source = source;

    public int TouchCount => m_source.Inner.Touch?.TouchCount ?? 0;

    public bool HasTouch => TouchCount > 0;

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        point = default;
        ITouch? raw = m_source.Inner.Touch;
        if (raw == null)
        {
            return false;
        }

        if (!raw.GetTouchPoint(index, out TouchPoint inner))
        {
            return false;
        }

        // Over a letterbox bar a finger maps outside the image (normalized below 0 or above 1)
        // rather than vanishing, as the mouse does.
        Float2 content = m_source.ToContent(new Float2(inner.PointerX, inner.PointerY));
        Rectangle src = m_source.Fit.SrcRect();
        point = inner;
        point.PointerX = content.X;
        point.PointerY = content.Y;
        point.X = (src.Width > 0.0f) ? (content.X - src.X) / src.Width : inner.X;
        point.Y = (src.Height > 0.0f) ? (content.Y - src.Y) / src.Height : inner.Y;
        return true;
    }
}
