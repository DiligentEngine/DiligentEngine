using System;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// The layout overlay: a node's margin, padding, bounds and baseline drawn over it, and the same
// down its displayed subtree.
//
// A HAIRLINE IS ONE DEVICE PIXEL, not one layout unit, so the overlay stays a hair wide on a
// scaled display instead of growing with the scale. That is what the reciprocal of the device
// scale is for.
//
// A BAND IS DRAWN AS FOUR STRIPS rather than as a stroked box, because a margin or padding band
// can be a different width on each side. The top and bottom strips run the full width and the
// sides fill only the middle, so the corners are not drawn twice: an overlay drawn with
// transparency would show its corners darker if they were.
//
// ONLY A BASELINE OF ITS OWN IS DRAWN. Every node that is not text reports its content's bottom as
// its baseline, so the overlay compares against that and draws nothing where they agree. Without
// that test every panel in the tree would get a baseline line through it.
//
// THE SUBTREE IS WALKED WITH THE SAME TRANSFORMS THE DRAW USES, scroll shift included, so the
// overlay lands exactly on what it describes rather than on where the node would be unscrolled.

public partial class Node
{
    /// Draws `what` of the layout overlay for this node and its displayed subtree, in this
    /// node's space, clipped where its children are.
    public void DrawLayoutOverlay(DrawContext ctx, DebugOverlay what)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!m_visible || !Displayed)
        {
            return;
        }

        VGContext vg = ctx.VG;

        // One device pixel. See the file comment.
        float hair = 1.0f / Diligent.Core.Math.Max(ctx.DeviceScale, 0.01f);

        Rect border = new Rect(0.0f, 0.0f, m_size.X, m_size.Y);

        if (what.Margin)
        {
            Thickness m = GetMarginWithin(m_percentWidth);
            Ring(
                new Rect(-m.Left, -m.Top, m_size.X + m.TotalHorizontal,
                    m_size.Y + m.TotalVertical),
                border, new Color(1.0f, 0.6f, 0.2f, 0.35f));
        }

        if (what.Padding)
        {
            Rect content = ContentBounds;
            Thickness p = Padding;
            Ring(
                new Rect(content.X - p.Left, content.Y - p.Top,
                    content.Width + p.TotalHorizontal, content.Height + p.TotalVertical),
                content, new Color(0.3f, 0.85f, 0.4f, 0.35f));
        }

        if (what.Bounds)
        {
            vg.StrokeRect(border.ToRectangle(), new Color(1.0f, 0.25f, 0.25f, 0.8f), hair);
        }

        if (what.Baselines)
        {
            // Only a baseline of its own. See the file comment.
            float baseline = Baseline;
            if (Diligent.Core.Math.Abs(baseline - (m_size.Y - Chrome.Bottom)) > 0.01f)
            {
                vg.DrawLine(new Float2(0.0f, baseline), new Float2(m_size.X, baseline),
                    new Color(1.0f, 0.2f, 0.9f, 0.9f), hair);
            }
        }

        if (m_children.Count == 0)
        {
            return;
        }

        bool clips = ClipsChildren;
        if (clips)
        {
            ctx.PushClip(border);
        }

        Float2 shift = ScrollShift;
        foreach (Node child in m_children)
        {
            ctx.Save();
            Transform2D t = new Transform2D();
            t.Translate(-shift.X, -shift.Y);
            ctx.ConcatTransform(t);
            ctx.ConcatTransform(child.Transform);
            child.DrawLayoutOverlay(ctx, what);
            ctx.Restore();
        }

        if (clips)
        {
            ctx.PopClip();
        }

        // The band between two boxes, as four strips. See the file comment.
        void Ring(Rect outer, Rect inner, Color color)
        {
            float top = inner.Y - outer.Y;
            float bottom = outer.Y + outer.Height - (inner.Y + inner.Height);
            float left = inner.X - outer.X;
            float right = outer.X + outer.Width - (inner.X + inner.Width);

            if (top > 0.0f)
            {
                vg.FillRect(new Rectangle(outer.X, outer.Y, outer.Width, top), color);
            }

            if (bottom > 0.0f)
            {
                vg.FillRect(
                    new Rectangle(outer.X, inner.Y + inner.Height, outer.Width, bottom), color);
            }

            if (left > 0.0f)
            {
                vg.FillRect(new Rectangle(outer.X, inner.Y, left, inner.Height), color);
            }

            if (right > 0.0f)
            {
                vg.FillRect(
                    new Rectangle(inner.X + inner.Width, inner.Y, right, inner.Height), color);
            }
        }
    }
}
