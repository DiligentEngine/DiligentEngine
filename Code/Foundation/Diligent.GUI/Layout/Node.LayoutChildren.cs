using Diligent.Core;

namespace Diligent.GUI;

// Laying out a container's children: the flow for the in-flow ones, the insets for the
// out-of-flow ones, and the content extent a scroll container scrolls over.
//
// THE MIRROR FOR RIGHT TO LEFT HAPPENS AFTER THE FLOW, not inside it. Every kind lays out as
// though the text ran left to right, with each child's left and right margins swapped on the way
// in, and then this method reflects the children within the content box. Doing it this way means
// no algorithm has to know about direction, and it is why content wider than its box overflows
// toward the inline end, as CSS's does, so a scroller's offsets go negative.
//
// A SHEET'S INSETS COME FROM THE PADDING BOX AND CODE'S DO NOT. An absolutely placed child whose
// position a sheet set is measured from inside the border, as CSS measures it; one placed from
// code is where it was put, in the box itself. That is the whole of what IsPlacedByCode decides
// here.
//
// THE EXTENT FROM THE RIGHT IS NOT THE EXTENT FROM THE LEFT. In a right-to-left scroller the
// content reaches from the leftmost child's edge, which is past the box's own left, to the box's
// right, so the extent is the box's width less the leftmost reach rather than the rightmost edge.

public partial class Node
{
    /// Lays out the children by this node's display kind, the out-of-flow ones by their insets,
    /// and records the content's extent.
    public void LayoutChildren()
    {
        Rect contentBox = ContentBounds;

        // A scroll container's content is laid out with no limit on the axes it scrolls.
        LayoutImplDetail.Flow flow = new LayoutImplDetail.Flow(
            this,
            m_layoutStyle,
            NodeDetail.Scrolls(m_layoutStyle.OverflowX)
                ? LayoutConstraints.Unbounded
                : contentBox.Width,
            NodeDetail.Scrolls(m_layoutStyle.OverflowY)
                ? LayoutConstraints.Unbounded
                : contentBox.Height,
            new Float2(contentBox.X, contentBox.Y),
            true);

        // Right to left: rows, grid columns and a stack's start run from the right. Dock stays
        // physical, since its sides say where they go, and start and end are its logical sides.
        flow.Rtl = (m_layoutStyle.Kind != Display.Dock)
            && (m_layoutStyle.Kind != Display.None)
            && IsRightToLeft;

        LayoutImplDetail.RunFlow(flow);

        if (flow.Rtl)
        {
            // Mirrored within the box. See the file comment.
            for (int i = 0; i < m_children.Count; i++)
            {
                Node child = m_children[i];
                if (LayoutImplDetail.InFlow(child))
                {
                    child.Position = new Float2(
                        contentBox.X + contentBox.Width - (child.Position.X - contentBox.X)
                            - child.m_size.X,
                        child.Position.Y);
                }
            }
        }

        PlaceOutOfFlow(contentBox);
        SetScrollExtent(MeasureExtent(contentBox));
    }

    /// Sets what a scroll container scrolls over, as laying out its children does, keeping the
    /// offset within it and held at the end while latched: a container that places its children
    /// itself, such as an item view that realises only some of them, says how far its content
    /// reaches.
    public void SetScrollExtent(Float2 extent)
    {
        // As it was before the content changed.
        bool latched = IsLatchedToEnd;
        Float2 before = m_contentExtent;
        m_contentExtent = extent;

        // Kept within the new range, with a smooth scroll going on.
        ApplyScrollOffset(m_scrollOffset);
        if (latched && !m_smoothScrolling && !m_flinging)
        {
            // Held at the end: it follows the content's new end.
            ApplyScrollOffset(ScrollEnd(m_scrollOffset));
            m_latchedToEnd = true;
        }

        if (m_smoothScrolling)
        {
            m_scrollTarget = ClampScroll(m_scrollTarget);
        }

        // The focused widget inside keeps its focus area in view: a caret on a line just typed,
        // which the old range could not reach.
        if (extent == before)
        {
            return;
        }

        EventDispatcher? dispatcher = EventDispatcher;
        Node? focused = dispatcher?.FocusNode;
        if ((focused == null) || (focused == this) || !focused.GetFocusArea(out Rect area))
        {
            return;
        }

        for (Node? up = focused.Parent; up != null; up = up.Parent)
        {
            if (up == this)
            {
                ScrollIntoView(focused, area, ScrollAlign.Nearest, ScrollBehavior.Instant);
                return;
            }
        }
    }

    /// The out-of-flow children: placed by the insets against this node's box, sized by their
    /// style, by both insets of an axis, or by their content.
    private void PlaceOutOfFlow(Rect contentBox)
    {
        for (int i = 0; i < m_children.Count; i++)
        {
            Node child = m_children[i];
            LayoutStyle cs = child.m_layoutStyle;
            if (child.Displayed && child.m_topLayer)
            {
                // An open popup: the top layer places it. Laid out where it is, so what it holds
                // is laid out too.
                child.Arrange(new Rect(child.Position.X, child.Position.Y,
                    child.m_size.X, child.m_size.Y));
                continue;
            }

            if (!child.Displayed || (cs.Placement != Diligent.GUI.Position.Absolute))
            {
                continue;
            }

            Thickness border = BorderThickness;
            bool code = child.IsPlacedByCode;
            float x0 = code ? 0.0f : border.Left;
            float x1 = code ? 0.0f : border.Right;
            float y0 = code ? 0.0f : border.Top;
            float y1 = code ? 0.0f : border.Bottom;
            float spanX = Math.Max(0.0f, m_size.X - x0 - x1);
            float spanY = Math.Max(0.0f, m_size.Y - y0 - y1);
            Thickness m = child.GetMarginWithin(spanX);
            float? left = cs.Left.Resolve(spanX);
            float? right = cs.Right.Resolve(spanX);
            float? top = cs.Top.Resolve(spanY);
            float? bottom = cs.Bottom.Resolve(spanY);

            float? w = null;
            float? h = null;
            if (cs.Width.IsAuto && left.HasValue && right.HasValue)
            {
                w = Math.Max(0.0f, spanX - left.Value - right.Value - m.TotalHorizontal);
            }

            if (cs.Height.IsAuto && top.HasValue && bottom.HasValue)
            {
                h = Math.Max(0.0f, spanY - top.Value - bottom.Value - m.TotalVertical);
            }

            Float2 b = LayoutImplDetail.MeasureBorder(child, w, h,
                LayoutConstraints.Unbounded, LayoutConstraints.Unbounded,
                new Float2(spanX, spanY));
            float x = left.HasValue
                ? x0 + left.Value + m.Left
                : (right.HasValue
                    ? m_size.X - x1 - right.Value - b.X - m.Right
                    : contentBox.X + m.Left);
            float y = top.HasValue
                ? y0 + top.Value + m.Top
                : (bottom.HasValue
                    ? m_size.Y - y1 - bottom.Value - b.Y - m.Bottom
                    : contentBox.Y + m.Top);
            child.Arrange(new Rect(x, y, b.X, b.Y));
        }
    }

    /// Moves the relatively placed children, which happens after the flow so their siblings stay
    /// where they were, and measures how far the content reaches.
    private Float2 MeasureExtent(Rect contentBox)
    {
        Float2 extent = new Float2(0.0f, 0.0f);
        bool fromRight = ScrollsFromRight;
        float leftmost = 0.0f;

        for (int i = 0; i < m_children.Count; i++)
        {
            Node child = m_children[i];
            if (!child.Displayed || child.m_topLayer)
            {
                continue;
            }

            LayoutStyle cs = child.m_layoutStyle;
            if (cs.Placement == Diligent.GUI.Position.Relative)
            {
                float dx = cs.Left.Resolve(contentBox.Width)
                    ?? -(cs.Right.Resolve(contentBox.Width) ?? 0.0f);
                float dy = cs.Top.Resolve(contentBox.Height)
                    ?? -(cs.Bottom.Resolve(contentBox.Height) ?? 0.0f);

                // Moved by whole device pixels, keeping it on the grid.
                float s = m_pixelScale;
                child.Position = new Float2(
                    child.Position.X + (Diligent.Core.Math.Round(dx * s) / s),
                    child.Position.Y + (Diligent.Core.Math.Round(dy * s) / s));
            }

            Thickness m = child.GetMarginWithin(contentBox.Width);
            extent.X = Math.Max(extent.X,
                child.Position.X + child.m_size.X + m.Right - contentBox.X);
            extent.Y = Math.Max(extent.Y,
                child.Position.Y + child.m_size.Y + m.Bottom - contentBox.Y);
            leftmost = Math.Min(leftmost, child.Position.X - m.Left - contentBox.X);
        }

        if (fromRight)
        {
            extent.X = Math.Max(extent.X, contentBox.Width) - leftmost;
        }

        return extent;
    }
}
