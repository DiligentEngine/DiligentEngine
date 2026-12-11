using Diligent.Core;

namespace Diligent.GUI;

// One node's step of an input route, the focus bookkeeping, and what a scroll container does with
// an event no widget took.
//
// EVERYTHING AT A NODE RUNS, and only then does Handled end the route, which is the DOM's
// stopPropagation rather than its preventDefault. So a node's capture listeners, its own handler
// and its bubble listeners all get the event even if the first of them marks it handled; what
// Handled stops is the route reaching the NEXT node.
//
// A SCROLL CONTAINER'S BARS COME BEFORE ITS WIDGET and its wheel comes after. The Beef recorded
// why, and it is two bugs: a code editor placing its caret took every press, so its bars could not
// be dragged, which is why a bar event short-circuits the widget; and the widget must get first
// refusal on the wheel and the keys, which is why the default action runs last unless the event
// was the bars' own.
//
// HOVER IS THE EXCEPTION TO THAT ORDER: which bar part the pointer is over is tracked on every
// move whatever the widget does with it, because the bars' look and the cursor depend on it even
// when the widget handles the move.

public partial class Node
{
    /// Where on the thumb it was taken.
    private float m_scrollDragGrab;

    public bool IsFocused => m_focused;

    /// Focused, or holding the focused node, which is CSS's :focus-within.
    public bool IsFocusWithin => m_focused || (m_focusWithin > 0);

    /// Focused, and by the keyboard or a gamepad, which is CSS's :focus-visible: the focus ring
    /// shows in that use only, not after a click. Set, it is how focus came.
    public bool FocusVisible
    {
        get => m_focused && m_focusVisible;
        set
        {
            if (value == m_focusVisible)
            {
                return;
            }

            m_focusVisible = value;
            if (m_focused)
            {
                MarkStyleStateDirty(StateFocusVisible);
            }
        }
    }

    /// Whether this node brings a focused descendant into view, so a widget its clip hides is
    /// still one navigation reaches.
    public virtual bool ScrollsDescendantsIntoView => IsScrollContainer;

    /// One step of a route, at this node, in the event's phase: the capture listeners in the
    /// capture and target phases; this node's handler and its bubble listeners in the target and
    /// bubble phases. A node given an event outside a route, such as an enter or a leave, is given
    /// it at the target.
    ///
    /// `ownHandler` false means its listeners hear it and its own handler does not, which is how
    /// an event from a popup it holds arrives: a click in a menu is not a click on the button that
    /// opened it.
    public void DeliverRouted(Event e, bool ownHandler = true)
    {
        System.ArgumentNullException.ThrowIfNull(e);

        e.CurrentTarget = this;
        if (e.Phase != EventPhase.Bubble)
        {
            RunListeners(e, true);
        }

        if (e.Phase != EventPhase.Capture)
        {
            if (ownHandler)
            {
                InvokeInputHandler(e);
            }

            RunListeners(e, false);
        }
    }

    public bool HandleActivate() => OnActivate();

    public void HandleFocusGained()
    {
        m_focused = true;
        MarkStyleStateDirty(StateFocus | StateFocusVisible | StateFocusWithin);
        for (Node? p = Parent; p != null; p = p.Parent)
        {
            p.m_focusWithin++;
            p.MarkStyleStateDirty(StateFocusWithin);
        }

        OnFocusGained();
        SendEvent(new Event(EventType.FocusGained, this));
    }

    public void HandleFocusLost()
    {
        m_focused = false;
        MarkStyleStateDirty(StateFocus | StateFocusVisible | StateFocusWithin);
        for (Node? p = Parent; p != null; p = p.Parent)
        {
            if (p.m_focusWithin > 0)
            {
                p.m_focusWithin--;
            }

            p.MarkStyleStateDirty(StateFocusWithin);
        }

        OnFocusLost();
        SendEvent(new Event(EventType.FocusLost, this));
    }

    /// A widget under this node took focus: a scroller brings it into view, by the least that
    /// shows it.
    public virtual void OnDescendantFocused(Node focused) => ScrollIntoView(focused);

    /// Scrolls to show `descendant` in the content box: by the least that shows it, or with its
    /// start, centre or end at the box's.
    public void ScrollIntoView(Node descendant, ScrollAlign align = ScrollAlign.Nearest,
        ScrollBehavior behavior = ScrollBehavior.Auto)
    {
        System.ArgumentNullException.ThrowIfNull(descendant);

        ScrollIntoView(descendant, descendant.LocalBounds, align, behavior);
    }

    /// The part of it the scrollers round it keep in view while it has focus, such as a text
    /// field's caret, in its own space, as it moves and as their content grows. False means none.
    public virtual bool GetFocusArea(out Rect outArea)
    {
        outArea = default;
        return false;
    }

    /// The widget's own handler for an input event.
    protected void InvokeInputHandler(Event e)
    {
        System.ArgumentNullException.ThrowIfNull(e);

        bool container = IsScrollContainer;
        if (container && IsBarPointerEvent(e))
        {
            ScrollDefaultAction(e);
            return;
        }

        bool hover = container && IsHoverEvent(e);
        if (hover)
        {
            ScrollDefaultAction(e);
        }

        switch (e.Type)
        {
            case EventType.MouseDown: OnMouseDown((MouseEvent)e); break;
            case EventType.MouseUp: OnMouseUp((MouseEvent)e); break;
            case EventType.MouseMove: OnMouseMove((MouseEvent)e); break;
            case EventType.MouseClick: OnMouseClick((MouseEvent)e); break;
            case EventType.MouseEnter: OnMouseEnter((MouseEvent)e); break;
            case EventType.MouseLeave: OnMouseLeave((MouseEvent)e); break;
            case EventType.MouseWheel: OnMouseWheel((WheelEvent)e); break;
            case EventType.KeyDown: OnKeyDown((KeyEvent)e); break;
            case EventType.KeyUp: OnKeyUp((KeyEvent)e); break;
            case EventType.TextInput: OnTextInput((TextInputEvent)e); break;
            case EventType.Composition: OnComposition((CompositionEvent)e); break;
            case EventType.ContextMenu: OnContextMenu((MouseEvent)e); break;
            case EventType.PointerCaptureLost: OnPointerCaptureLost(); break;
            case EventType.PointerCancel: OnPointerCancel((MouseEvent)e); break;
            default: break;
        }

        if (!e.Handled && container && !hover)
        {
            ScrollDefaultAction(e);
        }
    }

    private static bool IsHoverEvent(Event e) =>
        (e.Type == EventType.MouseMove)
        || (e.Type == EventType.MouseEnter)
        || (e.Type == EventType.MouseLeave);

    /// An event that is the bars' own: a left press on a bar, a move while a thumb is dragged or
    /// over a bar, and the release or loss that ends a thumb's drag.
    private bool IsBarPointerEvent(Event e)
    {
        switch (e.Type)
        {
            case EventType.MouseDown:
            {
                MouseEvent mouse = (MouseEvent)e;
                if (mouse.Button != MouseButton.Left)
                {
                    return false;
                }

                Float2 p = ConvertToNodeSpace(mouse.Position);
                return ScrollBarTrack(0).Contains(p) || ScrollBarTrack(1).Contains(p);
            }

            case EventType.MouseMove:
            {
                if (m_scrollDragAxis <= 1)
                {
                    return true;
                }

                Float2 p = ConvertToNodeSpace(((MouseEvent)e).Position);
                return ScrollBarTrack(0).Contains(p) || ScrollBarTrack(1).Contains(p);
            }

            case EventType.MouseUp:
            case EventType.PointerCancel:
            case EventType.PointerCaptureLost:
                return m_scrollDragAxis <= 1;

            default:
                return false;
        }
    }

    protected void SetScrollHover(byte part)
    {
        if (part == m_scrollHover)
        {
            return;
        }

        m_scrollHover = part;
        MarkStyleStateDirty(StateHover);
        Invalidate();
    }

    /// What a scroll container does with an event its widget did not take: the wheel, the scroll
    /// keys, and dragging or paging its bars.
    protected void ScrollDefaultAction(Event e)
    {
        System.ArgumentNullException.ThrowIfNull(e);

        switch (e.Type)
        {
            case EventType.MouseWheel:
            {
                // Wheel up, meaning positive y, shows what is above. Shift turns it to the other
                // axis, and a scroller that only scrolls across takes a vertical wheel across. A
                // scroller at its end leaves the wheel to the one around it, unless it contains
                // its overscroll.
                WheelEvent wheel = (WheelEvent)e;
                Float2 delta = wheel.Delta;
                if (((wheel.Modifiers & Events.KeyModShift) != 0) && (delta.X == 0.0f))
                {
                    delta = new Float2(delta.Y, 0.0f);
                }

                Float2 range = ScrollRange;
                if ((delta.X == 0.0f) && (range.Y <= 0.0f) && (range.X > 0.0f))
                {
                    // Down goes toward the inline end.
                    delta = new Float2(ScrollsFromRight ? -delta.Y : delta.Y, 0.0f);
                }

                Float2 target = ScrollTarget;
                ScrollBy(
                    new Float2(-delta.X * m_scrollStep, -delta.Y * m_scrollStep),
                    ScrollBehavior.Auto);
                e.Handled = (ScrollTarget != target)
                    || (m_layoutStyle.Overscroll == OverscrollBehavior.Contain);
                return;
            }

            case EventType.KeyDown:
            {
                // Keys a focused widget inside left go on to navigation, not to scrolling.
                if ((e.Target != this) || !m_scrollsByKeys)
                {
                    return;
                }

                Rect contentBox = ContentBounds;
                KeyEvent key = (KeyEvent)e;
                Float2 target = ScrollTarget;

                // Smooth where the node asks.
                ScrollBehavior own = ScrollBehavior.Auto;
                bool arrow = false;
                switch ((KeyCode)key.KeyCode)
                {
                    case KeyCode.Down:
                        ScrollBy(new Float2(0.0f, m_scrollStep), own);
                        arrow = true;
                        break;
                    case KeyCode.Up:
                        ScrollBy(new Float2(0.0f, -m_scrollStep), own);
                        arrow = true;
                        break;
                    case KeyCode.Right:
                        ScrollBy(new Float2(m_scrollStep, 0.0f), own);
                        arrow = true;
                        break;
                    case KeyCode.Left:
                        ScrollBy(new Float2(-m_scrollStep, 0.0f), own);
                        arrow = true;
                        break;
                    case KeyCode.PageDown:
                        ScrollBy(new Float2(0.0f, contentBox.Height), own);
                        break;
                    case KeyCode.PageUp:
                        ScrollBy(new Float2(0.0f, -contentBox.Height), own);
                        break;
                    case KeyCode.Home:
                        ScrollTo(new Float2(target.X, 0.0f), own);
                        break;
                    case KeyCode.End:
                        ScrollTo(new Float2(target.X, ScrollRange.Y), own);
                        break;
                    default:
                        return;
                }

                // An arrow that could not scroll further is given back, so focus moves on.
                e.Handled = !arrow || (ScrollTarget != target);
                return;
            }

            case EventType.MouseDown:
            {
                MouseEvent mouse = (MouseEvent)e;
                if (mouse.Button != MouseButton.Left)
                {
                    return;
                }

                Float2 p = ConvertToNodeSpace(mouse.Position);
                for (uint axis = 0; axis < 2; axis++)
                {
                    Rect track = ScrollBarTrack(axis);
                    if (!track.Contains(p))
                    {
                        continue;
                    }

                    Rect thumb = ScrollBarThumb(axis);
                    if (thumb.Contains(p))
                    {
                        // Grab the thumb where it was taken.
                        m_scrollDragAxis = axis;
                        MarkStyleStateDirty(StateHover | StateActive);
                        m_scrollDragGrab = (axis == 1) ? p.Y - thumb.Y : p.X - thumb.X;
                        EventDispatcher?.CapturePointer(this);
                    }
                    else
                    {
                        // A press on the track pages toward it.
                        Rect contentBox = ContentBounds;
                        bool back = (axis == 1) ? (p.Y < thumb.Y) : (p.X < thumb.X);
                        float page = (axis == 1) ? contentBox.Height : contentBox.Width;
                        ScrollBy((axis == 1)
                            ? new Float2(0.0f, back ? -page : page)
                            : new Float2(back ? -page : page, 0.0f));
                    }

                    e.Handled = true;
                    Invalidate();
                    return;
                }

                return;
            }

            case EventType.MouseEnter:
            case EventType.MouseLeave:
            case EventType.MouseMove:
            {
                MouseEvent mouse = (MouseEvent)e;
                Float2 p = ConvertToNodeSpace(mouse.Position);
                if ((m_layoutStyle.BarVisibility == ScrollbarVisibility.Overlay)
                    && (e.Type != EventType.MouseLeave))
                {
                    // The pointer over it shows its bars.
                    ShowOverlayScrollbars();
                }

                if (m_scrollDragAxis > 1)
                {
                    // Which bar part the pointer is over, for `::scrollbar-thumb:hover`.
                    byte part = 0;
                    if (e.Type != EventType.MouseLeave)
                    {
                        for (uint a = 0; (a < 2) && (part == 0); a++)
                        {
                            if (ScrollBarTrack(a).Contains(p))
                            {
                                part = ScrollBarThumb(a).Contains(p) ? (byte)2 : (byte)1;
                            }
                        }
                    }

                    SetScrollHover(part);
                    return;
                }

                if (e.Type != EventType.MouseMove)
                {
                    return;
                }

                uint axis = m_scrollDragAxis;
                Rect track = ScrollBarTrack(axis);
                Rect thumb = ScrollBarThumb(axis);
                float travel = (axis == 1)
                    ? track.Height - thumb.Height
                    : track.Width - thumb.Width;
                float at = ((axis == 1) ? p.Y - track.Y : p.X - track.X) - m_scrollDragGrab;
                float range = (axis == 1) ? ScrollRange.Y : ScrollRange.X;
                float low = (axis == 1) ? 0.0f : ScrollMin.X;
                float offset = low
                    + ((travel > 0.0f) ? Diligent.Core.Math.Clamp(at / travel, 0.0f, 1.0f) * range : 0.0f);
                ScrollOffset = (axis == 1)
                    ? new Float2(m_scrollOffset.X, offset)
                    : new Float2(offset, m_scrollOffset.Y);
                e.Handled = true;
                return;
            }

            case EventType.MouseUp:
            case EventType.PointerCancel:
            case EventType.PointerCaptureLost:
                if (m_scrollDragAxis <= 1)
                {
                    m_scrollDragAxis = 2;
                    MarkStyleStateDirty(StateHover | StateActive);
                    Invalidate();
                }

                return;

            default:
                return;
        }
    }
}
