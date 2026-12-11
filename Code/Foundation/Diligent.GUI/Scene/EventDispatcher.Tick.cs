using Diligent.Core;

namespace Diligent.GUI;

// The dispatcher's per-frame tick, where keys go, and the two things that repeat: a held direction
// and a drag resting near a scroller's edge.
//
// KEYS SEE THE LAYOUT AS IT IS NOW. RouteKey hit tests at the origin before it does anything, for
// the same reason the pointer does: a layout still waiting for the frame's pass has to run first,
// or a key would act on where things were.
//
// A HELD DIRECTION RAMPS. The first repeat waits RepeatDelay, then they come at RepeatSlowest and
// speed up to RepeatFastest over RepeatRampTime, which is what makes holding an arrow through a
// long list feel right. The loop is guarded at eight steps a frame so a dropped frame cannot
// fling the selection across the list.
//
// A STEP GOES TO THE FOCUSED WIDGET FIRST and only then to navigation: a slider steps its value, a
// list its selection, and if neither took the key, focus moves. That is why StepDirection routes a
// key event rather than calling MoveFocus straight away.
//
// THE PAD TAKING THE FOCUS CANCELS A HELD DIRECTION. A game in a panel reads the pad itself, so no
// further step is the GUI's to make.
//
// DRAG-EDGE SCROLLING ONLY SCROLLS WHAT THE DRAG COULD LAND IN: the scroller must hold the current
// drop target. Without that, dragging a panel across a list to dock beyond it would scroll the
// list it was only passing over.

public partial class EventDispatcher
{
    /// What the last arrow, d-pad or stick move weighed.
    public NavTrace LastNavigation => m_lastNavigation;

    public Float2 MousePosition => m_mousePos;

    /// Whether the focused node wants platform text input (the GUI.Shell bridge reconciles the
    /// window's IME state against this each frame).
    public bool WantsTextInput => (m_focusNode != null) && m_focusNode.WantsTextInput;

    /// Whether the focused node's text input is secret (a password).
    public bool IsTextInputSecret => (m_focusNode != null) && m_focusNode.IsTextInputSecret;

    /// Where the focused node has text typed, in input space (as positions are injected), and the
    /// caret's x there: where a host's IME shows its candidates. False when it types none.
    public bool GetTextInputArea(out Rect outArea, out float outCaretX)
    {
        outArea = default;
        outCaretX = 0.0f;
        if ((m_focusNode == null) || !m_focusNode.WantsTextInput)
        {
            return false;
        }

        if (!m_focusNode.GetTextInputArea(out Rect local, out float localCaret))
        {
            return false;
        }

        Float2 a = m_focusNode.ConvertToWorldSpace(new Float2(local.X, local.Y));
        Float2 b = m_focusNode.ConvertToWorldSpace(
            new Float2(local.X + local.Width, local.Y + local.Height));

        Float2 c = m_focusNode.ConvertToWorldSpace(new Float2(localCaret, local.Y));
        outArea = new Rect(
            Math.Min(a.X, b.X),
            Math.Min(a.Y, b.Y),
            Math.Abs(b.X - a.X),
            Math.Abs(b.Y - a.Y));

        outCaretX = c.X - outArea.X;
        return true;
    }

    public void Tick(float seconds)
    {
        // The clock click counting, tooltips and long presses read.
        m_time += seconds;

        SettleLeavingPopups();
        DropHiddenFocus();
        if (m_dragActive)
        {
            TickDrag(seconds);
        }

        UpdateTooltip(seconds);
        ScrollByStick(seconds);

        if (m_longPressArmed && m_touchActive)
        {
            m_pressHeld += seconds;
            if (m_pressHeld >= LongPressTime)
            {
                LongPress();
            }
        }

        if (m_holding && PadCaptured)
        {
            // Held as the game took the focus: no further step is the GUI's.
            m_holding = false;
        }

        if (!m_holding)
        {
            return;
        }

        m_heldFor += seconds;
        for (int guard = 0; (guard < 8) && (m_heldFor >= m_nextRepeatAt); guard++)
        {
            StepDirection(m_heldDirection);

            // From the first interval down to the fastest, over the time held past the delay.
            float ramp = Math.Min(1.0f, (m_heldFor - RepeatDelay) / RepeatRampTime);
            m_nextRepeatAt += RepeatSlowest + ((RepeatFastest - RepeatSlowest) * ramp);
        }
    }

    /// One step of a held direction, as an arrow key takes it: the focused widget first, since a
    /// slider steps its value and a list its selection, then navigation with what it leaves.
    public void StepDirection(NavDirection direction)
    {
        UseKeyboard();
        KeyCode key = direction switch
        {
            NavDirection.Up => KeyCode.Up,
            NavDirection.Down => KeyCode.Down,
            NavDirection.Left => KeyCode.Left,
            _ => KeyCode.Right,
        };

        if (!RouteKey(EventType.KeyDown, (uint)key, 0))
        {
            MoveFocus(direction);
        }
    }

    /// Moves focus in `direction` by the geometric picker, within the focus scope.
    public bool MoveFocus(NavDirection direction)
    {
        UseKeyboard();
        Node root = FocusScopeRoot;

        // The layout as it is now: a pending pass runs first.
        HitTest(new Float2(0.0f, 0.0f));

        Node? target = Navigation.NavigateFrom(root, m_focusNode, direction, m_lastNavigation);
        if ((target == null) || (target == m_focusNode))
        {
            return false;
        }

        FocusNode = target;
        return true;
    }

    /// Asks for the focused node's context menu, at its bottom left: a context-menu event there.
    /// True when something opened one.
    public bool InjectContextMenu()
    {
        Node? target = KeyTarget();
        if (target == null)
        {
            return false;
        }

        UseKeyboard();
        MouseEvent e = new MouseEvent(EventType.ContextMenu, target,
            target.ConvertToWorldSpace(new Float2(0.0f, target.Size.Y)));
        return target.RouteEvent(e);
    }

    /// Where keys go: the focused widget, or the root with nothing focused, so its capture and
    /// bubble listeners still hear them. Below a modal, the modal's. A disabled one hears nothing.
    private Node? KeyTarget()
    {
        Node target = m_focusNode ?? m_root;
        if (!IsLive(target))
        {
            // Below a modal: the keys are the modal's.
            target = FocusScopeRoot;
        }

        return target.IsTreeEnabled ? target : null;
    }

    private bool RouteKey(EventType type, uint keyCode, uint modifiers)
    {
        // Keys see the layout as it is now, as the pointer does.
        HitTest(new Float2(0.0f, 0.0f));

        Node? target = KeyTarget();
        if (target == null)
        {
            return false;
        }

        KeyEvent e = new KeyEvent(type, target, keyCode, modifiers);
        return target.RouteEvent(e);
    }

    /// The nearest node holding both, each counting as holding itself; null in different trees.
    private static Node? CommonAncestor(Node? a, Node? b)
    {
        for (Node? n = a; n != null; n = n.Parent)
        {
            if (NavigationDetail.IsInside(b, n))
            {
                return n;
            }
        }

        return null;
    }

    /// A pad's right stick scrolls the nearest scroller around the focus, or under the pointer
    /// with no focus, faster the further it is pushed.
    private void ScrollByStick(float seconds)
    {
        Float2 push = new Float2(
            EventDispatcherDetail.StickShape(m_scrollStick.X, StickDeadZone),
            EventDispatcherDetail.StickShape(m_scrollStick.Y, StickDeadZone));
        if ((push.X == 0.0f) && (push.Y == 0.0f))
        {
            return;
        }

        Node? from = m_focusNode
            ?? ((m_hoverPath.Count == 0) ? null : m_hoverPath[^1]);

        for (uint axis = 0; axis < 2; axis++)
        {
            float p = (axis == 0) ? push.X : push.Y;
            if (p == 0.0f)
            {
                continue;
            }

            for (Node? n = from; n != null; n = n.Parent)
            {
                if (!n.IsScrollContainer
                    || (((axis == 0) ? n.ScrollRange.X : n.ScrollRange.Y) <= 0.0f))
                {
                    continue;
                }

                float by = p * StickSpeed * seconds;
                n.ScrollBy((axis == 0) ? new Float2(by, 0.0f) : new Float2(0.0f, by));
                break;
            }
        }
    }

    /// A drag's tick: the scroller under the pointer near its edge scrolls, and a drag resting on
    /// a node a moment opens it.
    private void TickDrag(float seconds)
    {
        if ((m_dragOver != this) || m_dragOutside)
        {
            // Over another root, whose own content it does not scroll, or over none.
            return;
        }

        Node? hit = HitTest(m_mousePos);
        bool moved = false;
        for (Node? n = hit; (n != null) && !moved; n = n.Parent)
        {
            // See the file comment: only a scroller the drag could land in.
            if (!n.IsScrollContainer || !NavigationDetail.IsInside(m_dropTarget, n))
            {
                continue;
            }

            Float2 p = n.ConvertToNodeSpace(m_mousePos);
            Float2 size = n.Size;
            Float2 range = n.ScrollRange;
            Float2 offset = n.ScrollOffset;
            Float2 low = n.ScrollMin;
            Float2 high = n.ScrollMax;
            Float2 v = new Float2(
                (range.X > 0.0f)
                    ? DragScrollSpeed(p.X, size.X, offset.X, low.X, high.X)
                    : 0.0f,
                (range.Y > 0.0f)
                    ? DragScrollSpeed(p.Y, size.Y, offset.Y, low.Y, high.Y)
                    : 0.0f);

            if ((v.X != 0.0f) || (v.Y != 0.0f))
            {
                n.ScrollBy(new Float2(v.X * seconds, v.Y * seconds));
                moved = true;
            }
        }

        // Resting: the same node under the pointer since it arrived there.
        NoteDragRest(hit);
        if (!moved && !m_dragRestOpened)
        {
            m_dragRest += seconds;
            if (m_dragRest >= m_dragHoverOpenDelay)
            {
                m_dragRestOpened = true;
                for (Node? n = hit; n != null; n = n.Parent)
                {
                    if (n.HandleDragHoverOpen(n.ConvertToNodeSpace(m_mousePos)))
                    {
                        moved = true;
                        break;
                    }
                }
            }
        }

        if (moved)
        {
            // The content moved under the pointer.
            QueryDrop(m_mousePos);
        }
    }

    /// How fast a drag near an edge scrolls: nothing outside the band, ramping to the full speed
    /// at the very edge, and nothing at all once that axis has reached its limit.
    private float DragScrollSpeed(float at, float length, float now, float min, float max)
    {
        if ((at < m_dragScrollBand) && (now > min))
        {
            return -m_dragScrollSpeed * (1.0f - (Math.Max(0.0f, at) / m_dragScrollBand));
        }

        if ((at > length - m_dragScrollBand) && (now < max))
        {
            return m_dragScrollSpeed
                * (1.0f - (Math.Max(0.0f, length - at) / m_dragScrollBand));
        }

        return 0.0f;
    }
}
