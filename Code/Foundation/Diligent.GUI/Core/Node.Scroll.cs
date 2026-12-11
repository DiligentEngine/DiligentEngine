using System;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// A node that scrolls its content, and the bars that show where it is.
//
// SCROLLING RIGHT TO LEFT IS THE AWKWARD PART, and the offsets are where it shows. A scroller
// whose content starts at its right runs its offsets from MINUS its range at the left edge to 0
// at the right, which is CSS's convention, while an ordinary scroller runs from 0 to its range.
// That is why ScrollMin exists at all, and why the thumb's position is measured from ScrollMin
// rather than from zero. The bar POSITIONS stay physical throughout: the vertical bar moves to the
// left edge in a right-to-left scroller, but axis 0 is still horizontal.
//
// MOST OF THIS FILE IS THE BEEF'S LAYOUTIMPL EXTENSION rather than Node.bf, since the geometry of
// a bar depends on the layout. The split survives the port, because Beef's `extension Node` and
// C#'s `partial class Node` are the same mechanism.

public partial class Node
{
    private float m_scrollStep = 40.0f;
    private bool m_scrollsByKeys = true;
    private Float2 m_scrollTarget = new Float2(0.0f, 0.0f);
    private bool m_smoothScrolling;
    private bool m_smoothTicking;

    /// The pointer over a bar: 0 none, 1 its track, 2 its thumb.
    private byte m_scrollHover;

    /// An overlay's bars: shown while scrolling or hovered, then fading.
    private float m_scrollbarAlpha;

    /// Seconds since an overlay's bars were last wanted.
    private float m_scrollbarIdle;

    private bool m_scrollbarFading;
    private bool m_stickToEnd;
    private bool m_latchedToEnd;
    private Float2 m_contentExtent = new Float2(0.0f, 0.0f);

    /// A bar being dragged, 0 or 1; 2 for none.
    private uint m_scrollDragAxis = 2;

    /// Whether this node scrolls its content on either axis.
    public bool IsScrollContainer =>
        NodeDetail.Scrolls(m_layoutStyle.OverflowX) || NodeDetail.Scrolls(m_layoutStyle.OverflowY);

    /// How far the content is scrolled; its children move by minus this. Set, it scrolls there at
    /// once, ending a smooth scroll or a fling, kept within the range on the axes that scroll.
    public Float2 ScrollOffset
    {
        get => m_scrollOffset;
        set
        {
            m_smoothScrolling = false;
            m_flinging = false;
            ApplyScrollOffset(value);
        }
    }

    /// The content's size as last laid out: what a scroll container scrolls over.
    public Float2 ContentExtent => m_contentExtent;

    /// How far the content can scroll on each axis that scrolls; 0 on one that does not.
    public Float2 ScrollRange
    {
        get
        {
            Rect contentBox = ContentBounds;
            return new Float2(
                NodeDetail.Scrolls(m_layoutStyle.OverflowX)
                    ? MathF.Max(0.0f, m_contentExtent.X - contentBox.Width)
                    : 0.0f,
                NodeDetail.Scrolls(m_layoutStyle.OverflowY)
                    ? MathF.Max(0.0f, m_contentExtent.Y - contentBox.Height)
                    : 0.0f);
        }
    }

    /// Where the offset may go on each axis, which are CSS's scroll positions: from 0 at the
    /// content's start to its range, except across a right-to-left scroller, whose start is its
    /// right, so it goes from minus its range at the left to 0 there.
    public Float2 ScrollMin =>
        new Float2(ScrollsFromRight ? -ScrollRange.X : 0.0f, 0.0f);

    public Float2 ScrollMax
    {
        get
        {
            Float2 range = ScrollRange;
            return new Float2(ScrollsFromRight ? 0.0f : range.X, range.Y);
        }
    }

    /// Its content starts at its right and overflows to the left: it scrolls across, its flow
    /// running right to left. A dock's sides stay where they say.
    public bool ScrollsFromRight
    {
        get
        {
            bool across = (m_layoutStyle.OverflowX == Overflow.Scroll)
                || (m_layoutStyle.OverflowX == Overflow.Auto);
            return across
                && (m_layoutStyle.Kind != Display.Dock)
                && (m_layoutStyle.Kind != Display.None)
                && IsRightToLeft;
        }
    }

    /// Where a smooth scroll is going; the offset itself when none runs.
    public Float2 ScrollTarget => m_smoothScrolling ? m_scrollTarget : m_scrollOffset;

    public bool IsSmoothScrolling => m_smoothScrolling;

    /// Keeps it at the end of its content as the content grows, as a log or a chat does, while it
    /// is at the end: scrolled away it lets go, and back at the end it holds again.
    [GuiProperty("stick-to-end")]
    public bool StickToEnd
    {
        get => m_stickToEnd;
        set
        {
            m_stickToEnd = value;
            m_latchedToEnd = value && IsAtScrollEnd;
        }
    }

    /// Held at the end now, meaning stick-to-end and at the end.
    public bool IsLatchedToEnd => m_stickToEnd && m_latchedToEnd;

    /// At the end of its content on the axis ScrollToEnd moves, within half a pixel.
    public bool IsAtScrollEnd
    {
        get
        {
            Float2 range = ScrollRange;
            if ((range.Y > 0.0f) || (range.X <= 0.0f))
            {
                return m_scrollOffset.Y >= range.Y - 0.5f;
            }

            return ScrollsFromRight
                ? (m_scrollOffset.X <= ScrollMin.X + 0.5f)
                : (m_scrollOffset.X >= range.X - 0.5f);
        }
    }

    /// How far the wheel scrolls per notch, and the arrow keys per press.
    public float ScrollStep
    {
        get => m_scrollStep;
        set => m_scrollStep = value;
    }

    /// Whether, focused, the arrows, Page Up and Down, Home and End scroll it. A scroller whose
    /// keys are its own, such as a code editor whose caret moves, says false and the keymap then
    /// hears them; the wheel and the bars scroll it still.
    public bool ScrollsByKeys
    {
        get => m_scrollsByKeys;
        set => m_scrollsByKeys = value;
    }

    /// How visible an overlay scroller's bars are now, 0 to 1; 1 for bars that stay.
    public float ScrollbarOpacity =>
        (m_layoutStyle.BarVisibility == ScrollbarVisibility.Overlay) ? m_scrollbarAlpha : 1.0f;

    /// Scrolls by `delta` from where it is going, at once or easing.
    public void ScrollBy(Float2 delta, ScrollBehavior behavior = ScrollBehavior.Instant)
    {
        Float2 from = ScrollTarget;
        ScrollTo(new Float2(from.X + delta.X, from.Y + delta.Y), behavior);
    }

    /// Scrolls to `offset`, at once or easing there; Auto reads the node's `scroll-behavior`.
    public void ScrollTo(Float2 offset, ScrollBehavior behavior = ScrollBehavior.Auto)
    {
        if (behavior == ScrollBehavior.Auto)
        {
            behavior = (m_layoutStyle.Scrolling == ScrollBehavior.Smooth)
                ? ScrollBehavior.Smooth
                : ScrollBehavior.Instant;
        }

        if (behavior != ScrollBehavior.Smooth)
        {
            ScrollOffset = offset;
            return;
        }

        // A smooth scroll eases toward its target; another scroll while it runs moves the target
        // on, so wheel notches accumulate rather than restart.
        m_scrollTarget = ClampScroll(offset);
        if (m_scrollTarget == m_scrollOffset)
        {
            m_smoothScrolling = false;
            return;
        }

        m_smoothScrolling = true;
        StartSmoothScroll();
    }

    /// Where a scroll container's track is on an axis, in local space; empty when it shows none.
    public Rect ScrollBarTrack(uint axis)
    {
        float barWidth = NodeDetail.BarThickness(m_layoutStyle.BarWidth);
        if (!IsScrollContainer || (barWidth <= 0.0f))
        {
            return default;
        }

        Float2 range = ScrollRange;
        bool showX = NodeDetail.ShowsBar(m_layoutStyle.OverflowX, range.X);
        bool showY = NodeDetail.ShowsBar(m_layoutStyle.OverflowY, range.Y);
        Thickness b = BorderThickness;
        float w = MathF.Max(0.0f, m_size.X - b.TotalHorizontal);
        float h = MathF.Max(0.0f, m_size.Y - b.TotalVertical);

        // The vertical bar on the inline end, which is the left in right to left; the offsets
        // stay physical.
        bool rtl = IsRightToLeft;
        if ((axis == 1) && showY)
        {
            return new Rect(
                rtl ? b.Left : m_size.X - b.Right - barWidth,
                b.Top,
                barWidth,
                showX ? MathF.Max(0.0f, h - barWidth) : h);
        }

        if ((axis == 0) && showX)
        {
            return new Rect(
                (rtl && showY) ? b.Left + barWidth : b.Left,
                m_size.Y - b.Bottom - barWidth,
                showY ? MathF.Max(0.0f, w - barWidth) : w,
                barWidth);
        }

        return default;
    }

    /// Where a scroll container's thumb is on an axis, in local space; empty when it shows none.
    public Rect ScrollBarThumb(uint axis)
    {
        Rect track = ScrollBarTrack(axis);
        if ((track.Width <= 0.0f) || (track.Height <= 0.0f))
        {
            return default;
        }

        Rect contentBox = ContentBounds;
        float view = (axis == 1) ? contentBox.Height : contentBox.Width;
        float extent = MathF.Max(view, (axis == 1) ? m_contentExtent.Y : m_contentExtent.X);
        float range = (axis == 1) ? ScrollRange.Y : ScrollRange.X;

        // Along the track from where the offset may start, which is the left, from the right too.
        float offset = (axis == 1) ? m_scrollOffset.Y : m_scrollOffset.X - ScrollMin.X;
        float length = (axis == 1) ? track.Height : track.Width;
        float thumb = MathF.Min(length,
            MathF.Max(NodeDetail.MinThumb, length * view / MathF.Max(1.0f, extent)));
        float at = (range > 0.0f) ? (length - thumb) * offset / range : 0.0f;

        return (axis == 1)
            ? new Rect(track.X, track.Y + at, track.Width, thumb)
            : new Rect(track.X + at, track.Y, thumb, track.Height);
    }

    public void DrawScrollBars(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        float alpha = ScrollbarOpacity;
        if (alpha <= 0.0f)
        {
            return;
        }

        // Each bar is two parts: ::scrollbar, the track, clear by default, and ::scrollbar-thumb,
        // each its own look with the sheet's over it, the thumb's lighter while hovered or held.
        PartStyle? trackStyle = FindPartStyle("scrollbar");
        PartStyle? thumbStyle = FindPartStyle("scrollbar-thumb");
        PartStyle none = new PartStyle();
        NodeBox empty = new NodeBox();
        NodeBox own = new NodeBox();

        if (alpha < 1.0f)
        {
            ctx.PushOpacity(alpha);
        }

        for (uint axis = 0; axis < 2; axis++)
        {
            Rect track = ScrollBarTrack(axis);
            if ((track.Width <= 0.0f) || (track.Height <= 0.0f))
            {
                continue;
            }

            trackStyle?.Draw(ctx, track, empty);

            Rect thumb = ScrollBarThumb(axis);
            bool held = m_scrollDragAxis == axis;
            float a = held ? 0.85f : ((m_scrollHover == 2) ? 0.72f : 0.55f);
            Rect inset = new Rect(
                thumb.X + 1.5f,
                thumb.Y + 1.5f,
                MathF.Max(0.0f, thumb.Width - 3.0f),
                MathF.Max(0.0f, thumb.Height - 3.0f));
            NodeBox.FilledBox(
                new Color(0.62f, 0.66f, 0.72f, a),
                new CornerRadii(MathF.Min(inset.Width, inset.Height) * 0.5f),
                own);
            (thumbStyle ?? none).Draw(ctx, inset, own);
        }

        if (alpha < 1.0f)
        {
            ctx.PopOpacity();
        }
    }

    public void StopFling() => m_flinging = false;

    /// Where the end of its content is, which is ScrollToEnd's offset, from `from` on the other
    /// axis.
    ///
    /// THE END IS THE BOTTOM unless the scroller only scrolls across, in which case it is the
    /// INLINE end, so a right-to-left scroller's end is its left. That is why this takes the
    /// offset it starts from rather than returning a whole offset: the axis it does not move
    /// keeps what it had.
    public Float2 ScrollEnd(Float2 from)
    {
        Float2 range = ScrollRange;
        if ((range.Y > 0.0f) || (range.X <= 0.0f))
        {
            return new Float2(from.X, range.Y);
        }

        return new Float2(ScrollsFromRight ? ScrollMin.X : range.X, from.Y);
    }

    /// Scrolls to the end of its content.
    public void ScrollToEnd(ScrollBehavior behavior = ScrollBehavior.Auto) =>
        ScrollTo(ScrollEnd(ScrollTarget), behavior);

    /// Scrolls to show `area` of `descendant`, given in that descendant's own space: a text
    /// field's caret.
    ///
    /// NEAREST NEVER SCROLLS PAST THE AREA'S START, which is the one subtle line. Bringing
    /// something taller than the box into view by its end would otherwise push its beginning out
    /// of sight, so the shift is capped at what it takes to put the start at the box's edge.
    public void ScrollIntoView(Node descendant, Rect area,
        ScrollAlign align = ScrollAlign.Nearest, ScrollBehavior behavior = ScrollBehavior.Auto)
    {
        ArgumentNullException.ThrowIfNull(descendant);

        if (!IsScrollContainer || (descendant == this))
        {
            return;
        }

        Rect world = descendant.WorldTransform.TransformRect(area);
        Float2 lo = ConvertToNodeSpace(new Float2(world.X, world.Y));
        Float2 hi = ConvertToNodeSpace(
            new Float2(world.X + world.Width, world.Y + world.Height));
        Rect contentBox = ContentBounds;

        // Positions here are as scrolled now; a smooth scroll in progress starts from its target.
        Float2 from = ScrollTarget;
        Float2 shift = new Float2(from.X - m_scrollOffset.X, from.Y - m_scrollOffset.Y);

        Float2 offset = new Float2(
            AxisInto(align, from.X, lo.X - shift.X, hi.X - shift.X,
                contentBox.X, contentBox.Width),
            AxisInto(align, from.Y, lo.Y - shift.Y, hi.Y - shift.Y,
                contentBox.Y, contentBox.Height));
        ScrollTo(offset, behavior);
    }

    /// One axis of ScrollIntoView.
    ///
    /// A STATIC METHOD WHERE THE BEEF HAD A LOCAL FUNCTION, which closed over `align` alone. It
    /// takes align as a parameter instead, so nothing is captured and the method can be static.
    private static float AxisInto(ScrollAlign align, float offset, float start, float end,
        float boxStart, float boxLength)
    {
        switch (align)
        {
            case ScrollAlign.Start:
                return offset + (start - boxStart);
            case ScrollAlign.End:
                return offset + (end - (boxStart + boxLength));
            case ScrollAlign.Center:
                return offset + (((start + end) * 0.5f) - (boxStart + (boxLength * 0.5f)));
            default:
                // Nearest.
                if (start < boxStart)
                {
                    return offset - (boxStart - start);
                }

                if (end > boxStart + boxLength)
                {
                    // Never past its start.
                    return offset
                        + MathF.Min(end - (boxStart + boxLength), start - boxStart);
                }

                return offset;
        }
    }

    public bool IsFlinging => m_flinging;

    /// A part's own states, which `::scrollbar-thumb:hover` matches through: a scroller's bar
    /// hovered, its thumb hovered or dragged. A widget with parts of its own adds theirs.
    public virtual uint GetPartStates(ReadOnlySpan<char> part)
    {
        if (part.Equals("scrollbar-thumb", StringComparison.Ordinal))
        {
            return ((m_scrollHover == 2) ? StateHover : 0)
                | ((m_scrollDragAxis <= 1) ? StateActive : 0);
        }

        if (part.Equals("scrollbar", StringComparison.Ordinal))
        {
            return ((m_scrollHover != 0) || (m_scrollDragAxis <= 1)) ? StateHover : 0;
        }

        return 0;
    }

    /// A part's style as the sheet set it: a UINode's, and null for a bare node.
    public virtual PartStyle? FindPartStyle(ReadOnlySpan<char> part) => null;

    protected void ApplyScrollOffset(Float2 offset)
    {
        Float2 clamped = ClampScroll(offset);
        if (clamped == m_scrollOffset)
        {
            return;
        }

        m_scrollOffset = clamped;
        Invalidate();
        if (m_stickToEnd)
        {
            // Scrolled away it lets go; back at the end it holds.
            m_latchedToEnd = IsAtScrollEnd;
        }

        if (m_layoutStyle.BarVisibility == ScrollbarVisibility.Overlay)
        {
            ShowOverlayScrollbars();
        }

        OnScrollChange();
        SendEvent(new Event(EventType.Scroll, this));
    }

    /// `offset` within where it may go. With a layout pending it is kept as asked, since the
    /// layout is what knows the content's extent and clamps it.
    protected Float2 ClampScroll(Float2 offset)
    {
        if (m_layoutDirty || m_childLayoutDirty)
        {
            return offset;
        }

        Float2 low = ScrollMin;
        Float2 high = ScrollMax;
        return new Float2(
            Diligent.Core.Math.Clamp(offset.X, low.X, high.X),
            Diligent.Core.Math.Clamp(offset.Y, low.Y, high.Y));
    }

    protected void ShowOverlayScrollbars()
    {
        m_scrollbarAlpha = 1.0f;
        m_scrollbarIdle = 0.0f;
        Invalidate();
        if (m_scrollbarFading || (ActionManager == null))
        {
            return;
        }

        m_scrollbarFading = true;
        RunAction(new TickAction(elapsed =>
        {
            float dt = (float)elapsed.TotalSeconds;

            // Held by the pointer over it or a drag; once let be, it lingers, then fades.
            if (Hovered || (m_scrollDragAxis <= 1))
            {
                m_scrollbarIdle = 0.0f;
            }
            else
            {
                m_scrollbarIdle += dt;
            }

            if (m_scrollbarIdle <= NodeDetail.OverlayLinger)
            {
                return true;
            }

            m_scrollbarAlpha = MathF.Max(0.0f, m_scrollbarAlpha - (dt / NodeDetail.OverlayFade));
            Invalidate();
            if (m_scrollbarAlpha > 0.0f)
            {
                return true;
            }

            m_scrollbarFading = false;
            return false;
        }));
    }

    protected void StartSmoothScroll()
    {
        if (m_smoothTicking)
        {
            return;
        }

        if (ActionManager == null)
        {
            // No clock to ease on: there at once.
            ScrollOffset = m_scrollTarget;
            return;
        }

        m_smoothTicking = true;
        RunAction(new TickAction(elapsed =>
        {
            if (!m_smoothScrolling)
            {
                m_smoothTicking = false;
                return false;
            }

            // The rest of the way shrinks by e to the minus t over tau whatever the frame rate;
            // within half a pixel it arrives.
            float keep = MathF.Exp(-(float)elapsed.TotalSeconds / NodeDetail.SmoothTau);
            Float2 at = m_scrollOffset;
            Float2 to = m_scrollTarget;
            Float2 next = new Float2(
                to.X - ((to.X - at.X) * keep),
                to.Y - ((to.Y - at.Y) * keep));
            if ((MathF.Abs(to.X - next.X) < 0.5f) && (MathF.Abs(to.Y - next.Y) < 0.5f))
            {
                next = to;
            }

            ApplyScrollOffset(next);

            // Arrived, or held at the range's end.
            if ((m_scrollOffset == to) || (m_scrollOffset == at))
            {
                m_smoothScrolling = false;
                m_smoothTicking = false;
                return false;
            }

            return true;
        }));
    }
}
