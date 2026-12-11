using Diligent.Core;

namespace Diligent.GUI;

// Tooltips, and the long press that shows one on a touch screen.
//
// A TOOLTIP IS A POPUP, of the Hint kind, which is what gives it its behaviour for free: it is
// drawn over everything, takes no focus, closes the other hints when it opens, and any press or
// key hides it. An INTERACTIVE one is an Auto popup instead, so the pointer may enter it and
// press in it, and only a press outside or Escape closes it.
//
// THE GRACE PERIOD EXISTS FOR ONE GESTURE: moving the pointer from a control into its own
// interactive tooltip, across the gap between them. Without it, leaving the control would hide
// the tooltip before the pointer arrived, so a tooltip with a link in it could never be clicked.
// The pointer inside the shown tooltip resets the clock entirely.
//
// A WARM TOOLTIP SHOWS AT ONCE. Just after one hid, the next skips the delay, so moving along a
// toolbar reads as one continuous thing rather than making the reader wait at every button.
//
// THE SAME PROVIDER WITH NEW TEXT IS HIDDEN FIRST, so the new text shows at once and beside the
// pointer where it is now. A code editor's word under the pointer is the case that needs it.
//
// A PRESS OR A KEY SUPPRESSES IT until the pointer moves to another provider, which is what the
// close callback records. Closing from code does not suppress, since that is the dispatcher
// tidying up rather than the reader dismissing anything.

public partial class EventDispatcher
{
    public float TooltipDelay
    {
        get => m_tipDelay;
        set => m_tipDelay = Math.Max(0.0f, value);
    }

    /// While the keys move the focus, the focused control's tooltip shows after the delay, below
    /// it; on by default. The pointer's tooltip goes first.
    public bool KeyboardTooltips
    {
        get => m_keyboardTooltips;
        set => m_keyboardTooltips = value;
    }

    /// The tooltip shown now, or null.
    public Node? ShownTooltip => ((m_tip != null) && IsPopupOpen(m_tip)) ? m_tip : null;

    /// The nearest node up the parent chain from `node` with tooltip text, or null.
    private static Node? TooltipProvider(Node? node)
    {
        for (Node? n = node; n != null; n = n.Parent)
        {
            if (n.TooltipText.Length != 0)
            {
                return n;
            }
        }

        return null;
    }

    private void UpdateTooltip(float seconds)
    {
        if (m_dragActive)
        {
            // No tooltips while dragging: the hint says what a drop would do.
            return;
        }

        Node? provider = m_touchActive ? m_tipProvider : TooltipProvider(m_overNode);

        // While the keys move the focus, the focused control's; the pointer's first.
        bool fromFocus = false;
        if ((provider == null) && !m_touchActive && m_keyboardTooltips
            && (m_inputKind != InputKind.Pointer) && m_keysMovedFocus && (m_focusNode != null))
        {
            provider = TooltipProvider(m_focusNode);
            fromFocus = provider != null;
        }

        // See the file comment on the grace period.
        Node? shown = ShownTooltip;
        if ((shown != null) && m_tipInteractive && (provider != m_tipProvider))
        {
            if ((m_overNode != null) && NavigationDetail.IsInside(m_overNode, shown))
            {
                m_tipGrace = 0.0f;
                return;
            }

            m_tipGrace += seconds;
            if (m_tipGrace < TooltipGrace)
            {
                return;
            }
        }

        m_tipGrace = 0.0f;
        if (provider != m_tipProvider)
        {
            HideTooltip();
            m_tipProvider = provider;
            m_tipTimer = 0.0f;
            m_tipSuppressed = false;
        }

        // The same provider with other text: hidden, so the new text shows at once, warm, by the
        // pointer where it is now.
        if ((provider != null) && !m_tipInteractive && (ShownTooltip != null)
            && (provider.TooltipText != m_tipText))
        {
            HideTooltip();
        }

        if ((provider == null) || m_tipSuppressed || m_touchActive || (ShownTooltip != null))
        {
            return;
        }

        m_tipTimer += seconds;

        // One just hid: the next at once.
        bool warm = (m_time - m_tipHiddenAt) <= TooltipWarm;
        if (m_tipTimer >= (warm ? 0.0f : m_tipDelay))
        {
            ShowTooltip(provider, m_mousePos, fromFocus);
        }
    }

    private void ShowTooltip(Node provider, Float2 at, bool belowProvider = false)
    {
        Node? content = provider.CreateTooltipContent(provider.TooltipText);
        if (content == null)
        {
            return;
        }

        m_tipText = provider.TooltipText;

        // The root holds it, but it reads and opens as its provider runs.
        bool rightToLeft = provider.IsRightToLeft;
        content.SetLayoutDirection(rightToLeft
            ? Node.LayoutDirection.RightToLeft
            : Node.LayoutDirection.LeftToRight);

        PopupOptions options = new PopupOptions();

        // Interactive: a popup the pointer may enter and press in, which a press outside or
        // Escape closes, rather than a hint any press or key hides.
        m_tipInteractive = provider.IsTooltipInteractive;
        options.Kind = m_tipInteractive ? PopupKind.Auto : PopupKind.Hint;
        if (m_tipInteractive)
        {
            content.HitTestVisible = true;
        }

        options.HasAnchorRect = true;
        if (belowProvider)
        {
            // The focused control's: below it, where the pointer is not.
            Float2 p0 = provider.ConvertToRootSpace(new Float2(0.0f, 0.0f));
            Float2 p1 = provider.ConvertToRootSpace(provider.Size);
            options.AnchorRect = new Rect(Math.Min(p0.X, p1.X), Math.Min(p0.Y, p1.Y),
                Math.Abs(p1.X - p0.X), Math.Abs(p1.Y - p0.Y));
            options.Placement = EventDispatcherDetail.Placement(PopupSide.Below,
                PopupAlign.Start, 4.0f, false);
        }
        else
        {
            Float2 p = m_root.ConvertToNodeSpace(at);

            // Clear of the pointer toward the inline end.
            options.AnchorRect = new Rect(rightToLeft ? p.X - 12.0f : p.X + 12.0f, p.Y,
                0.0f, 0.0f);
            options.Placement = EventDispatcherDetail.Placement(PopupSide.Below,
                PopupAlign.Start, 18.0f, false);
        }

        // As its text measures, once its sheet styles it.
        options.FitContent = true;
        options.OnClosed = reason =>
        {
            m_tipHiddenAt = m_time;
            if (reason != PopupCloseReason.Code)
            {
                // A press or a key: not again until the pointer moves on.
                m_tipSuppressed = true;
            }
        };

        HideTooltip();
        m_tip = content;
        m_tipProvider = provider;
        OpenPopup(m_root, m_tip, options);
    }

    private void HideTooltip()
    {
        if ((m_tip != null) && IsPopupOpen(m_tip))
        {
            ClosePopup(m_tip, PopupCloseReason.Code);
        }
    }

    /// A finger held still: a context menu at the pressed node; none taken, its tooltip.
    private void LongPress()
    {
        m_longPressArmed = false;
        Node? target = m_downNode;
        if ((target == null) || !target.IsTreeEnabled)
        {
            return;
        }

        // Over a drag source, a finger held still ARMS its drag, since a finger's move pans a
        // scroller first: the next move past the threshold drags, and no context menu opens.
        if (HasDragSource(target))
        {
            m_touchDragArmed = true;
            return;
        }

        MouseEvent e = new MouseEvent(EventType.ContextMenu, target, m_pressAt)
        {
            Pointer = PointerType.Touch,
            PointerId = m_touchFinger,
        };
        bool taken = target.RouteEvent(e);

        // No release or click follows the long press.
        CancelPointer();

        if (!taken)
        {
            Node? provider = TooltipProvider(target);
            if (provider != null)
            {
                ShowTooltip(provider, m_pressAt);
            }
        }
    }
}

internal static partial class EventDispatcherDetail
{
    /// A placement from its four parts, which the Beef wrote as a helper because its struct has
    /// no such constructor.
    public static PopupPlacement Placement(PopupSide side, PopupAlign align, float gap,
        bool shrink) =>
        new PopupPlacement
        {
            Side = side,
            Align = align,
            Gap = gap,
            Shrink = shrink,
        };

    /// A stick's axis past its dead zone, rescaled from there and squared.
    ///
    /// THE SQUARING IS THE POINT, not a stray multiply: it gives a fine response near the centre
    /// and a fast one at the edge, which is what makes a stick feel controllable.
    public static float StickShape(float v, float deadZone)
    {
        float a = Math.Abs(v);
        if (a <= deadZone)
        {
            return 0.0f;
        }

        float t = Math.Min(1.0f, (a - deadZone) / (1.0f - deadZone));
        return ((v < 0.0f) ? -t : t) * t;
    }
}
