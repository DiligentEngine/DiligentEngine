using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The graph view's drawing: the grid, the frames' boxes, the links under the nodes, and over
// everything the link being dragged (with a refusal's reason) or the selection box.

public partial class GraphView
{
    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect box = ContentBounds;
        ctx.PushClip(box);

        // The grid: a line each cell while they stand apart, and a stronger one each eighth.
        Color minor = PartColor("grid", new Color(1.0f, 1.0f, 1.0f, 0.04f));
        Color major = PartColor("grid-major", new Color(1.0f, 1.0f, 1.0f, 0.09f));
        float cell = m_gridSize * m_zoom;
        bool fine = cell >= 6.0f;
        float step = fine ? m_gridSize : (m_gridSize * 8.0f);
        Float2 first = ViewToGraph(new Float2(box.X, box.Y));
        Float2 last = ViewToGraph(new Float2(box.Right, box.Bottom));
        for (long i = (long)CoreMath.Floor(first.X / step); ((float)i * step) <= last.X; i++)
        {
            bool strong = !fine || ((i % 8) == 0);
            float x = GraphToView(new Float2((float)i * step, 0.0f)).X;
            ctx.VG.FillRect(
                new Rectangle(CoreMath.Floor(x), box.Y, 1.0f, box.Height),
                strong ? major : minor);
        }

        for (long i = (long)CoreMath.Floor(first.Y / step); ((float)i * step) <= last.Y; i++)
        {
            bool strong = !fine || ((i % 8) == 0);
            float y = GraphToView(new Float2(0.0f, (float)i * step)).Y;
            ctx.VG.FillRect(
                new Rectangle(box.X, CoreMath.Floor(y), box.Width, 1.0f),
                strong ? major : minor);
        }

        // The frames' boxes, under the links: tinted, their title bands more so.
        if (m_source != null)
        {
            List<GraphFrameInfo> frames = [];
            m_source.GetFrames(frames);
            CornerRadii round = new CornerRadii(
                CoreMath.Clamp(4.0f * m_zoom, 1.0f, 6.0f));
            foreach (GraphFrameInfo frame in frames)
            {
                Rect r = FrameRect(frame.Id);
                if (!box.Intersects(r))
                {
                    continue;
                }

                ctx.VG.FillRoundedRect(r.ToRectangle(), round, frame.Tint);
                GraphFrameWidget? widget = GetFrameWidget(frame.Id);
                float band = CoreMath.Min(
                    r.Height,
                    ((widget != null) ? widget.HeaderHeight : GraphFrameWidget.HeaderMin)
                        * m_zoom);
                Color strong = frame.Tint;
                strong.A = CoreMath.Min(1.0f, strong.A * 1.8f);
                CornerRadii top = round;
                top.BottomLeft = 0.0f;
                top.BottomRight = 0.0f;
                ctx.VG.FillRoundedRect(
                    new Rectangle(r.X, r.Y, r.Width, band), top, strong);
            }
        }

        // The links, under the nodes, each culled to the view; one being rewired is drawn as the
        // drag.
        if (m_source != null)
        {
            Color nodeLink = PartColor("node-link", new Color(0.8f, 0.82f, 0.88f, 1.0f));
            Color selected = PartColor("link-selected", new Color(1.0f, 1.0f, 1.0f, 1.0f));
            Color highlight = PartColor("link-highlight", new Color(1.0f, 0.65f, 0.2f, 1.0f));
            float width = CoreMath.Clamp(2.0f * m_zoom, 1.0f, 3.0f);
            List<GraphLinkInfo> links = [];
            m_source.GetLinks(links);
            List<Float2> points = [];
            bool replacing = (m_drag == Drag.Link) && m_targetCheck.Allowed;
            foreach (GraphLinkInfo link in links)
            {
                if (((m_drag == Drag.Link) && m_linkMoved && (link.Id == m_relinking))
                    || !LinkPoints(link, points))
                {
                    continue;
                }

                float left = points[0].X;
                float right = left;
                float top = points[0].Y;
                float bottom = top;
                foreach (Float2 p in points)
                {
                    left = CoreMath.Min(left, p.X);
                    right = CoreMath.Max(right, p.X);
                    top = CoreMath.Min(top, p.Y);
                    bottom = CoreMath.Max(bottom, p.Y);
                }

                if (!box.Intersects(
                    new Rect(
                        left - 8.0f,
                        top - 8.0f,
                        right - left + 16.0f,
                        bottom - top + 16.0f)))
                {
                    continue;
                }

                Color color = nodeLink;
                if ((link.Kind == GraphLinkKind.Pins)
                    && m_pins.TryGetValue(link.FromPin, out PinPlace place))
                {
                    color = place.TypeColor;
                }

                float stroke = width;
                if (Holds(m_highlightedLinks, link.Id))
                {
                    color = highlight;
                    stroke = width + 1.5f;
                }

                if (Holds(m_selectedLinks, link.Id))
                {
                    color = selected;
                    stroke = width + 1.0f;
                }

                if (replacing && m_targetCheck.Replaces.Contains(link.Id))
                {
                    // About to be replaced.
                    color.A *= 0.3f;
                }

                StrokeLine(
                    ctx,
                    CollectionsMarshal.AsSpan(points),
                    color,
                    stroke,
                    link.Kind == GraphLinkKind.Nodes);
            }
        }

        ctx.PopClip();
    }

    public override void OnDrawAbove(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if ((m_drag == Drag.Link) && m_linkMoved && (m_source != null))
        {
            ctx.PushClip(ContentBounds);
            PartStyle part = GetPartStyle("link-drag");
            Color color = part.HasBackground
                ? part.Box.BackgroundColor
                : new Color(1.0f, 1.0f, 1.0f, 0.85f);
            color.A *= part.Opacity;
            float width = CoreMath.Clamp(2.0f * m_zoom, 1.0f, 3.0f);
            List<Float2> points = [];
            if (m_linkKind == GraphLinkKind.Nodes)
            {
                Rect from = NodeRect(m_anchorNode);
                Rect to = ((m_target != 0) && m_targetCheck.Allowed)
                    ? NodeRect(m_target)
                    : new Rect(m_linkTo.X, m_linkTo.Y, 0.0f, 0.0f);
                EdgePoints(from, to, 0.0f, points);
                StrokeLine(ctx, CollectionsMarshal.AsSpan(points), color, width, true);
            }
            else
            {
                Float2 carried = m_linkTo;
                if ((m_target != 0) && m_targetCheck.Allowed)
                {
                    // It snaps to the pin it would end at.
                    _ = PinPoint(m_target, out carried);
                }

                if (PinPoint(m_anchorPin, out Float2 anchor))
                {
                    if (m_anchorOutput)
                    {
                        CurvePoints(anchor, carried, points);
                    }
                    else
                    {
                        CurvePoints(carried, anchor, points);
                    }

                    if (m_pins.TryGetValue(m_anchorPin, out PinPlace place))
                    {
                        color = new Color(
                            place.TypeColor.R,
                            place.TypeColor.G,
                            place.TypeColor.B,
                            color.A);
                    }

                    StrokeLine(
                        ctx, CollectionsMarshal.AsSpan(points), color, width, false);
                }
            }

            // Why not, beside the pointer.
            if ((m_target != 0) && !m_targetCheck.Allowed
                && (m_targetCheck.Reason.Length != 0) && m_text.HasFont)
            {
                m_text.SetString(m_targetCheck.Reason);
                Float2 size = m_text.Measure();
                Rect note = new Rect(
                    m_linkTo.X + 14.0f,
                    m_linkTo.Y + 10.0f,
                    size.X + 12.0f,
                    size.Y + 6.0f);
                PartStyle tip = GetPartStyle("link-refused");
                Color back = tip.HasBackground
                    ? tip.Box.BackgroundColor
                    : new Color(0.45f, 0.12f, 0.12f, 0.95f);
                back.A *= tip.Opacity;
                ctx.VG.FillRoundedRect(note.ToRectangle(), 4.0f, back);
                m_text.Draw(ctx, new Float2(note.X + 6.0f, note.Y + 3.0f));
            }

            ctx.PopClip();
            return;
        }

        if (m_drag != Drag.Box)
        {
            return;
        }

        PartStyle boxPart = GetPartStyle("selection-box");
        Color fill = boxPart.HasBackground
            ? boxPart.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 0.2f);
        fill.A *= boxPart.Opacity;
        Rect area = new Rect(
            CoreMath.Min(m_pressAt.X, m_boxTo.X),
            CoreMath.Min(m_pressAt.Y, m_boxTo.Y),
            CoreMath.Abs(m_boxTo.X - m_pressAt.X),
            CoreMath.Abs(m_boxTo.Y - m_pressAt.Y));
        ctx.PushClip(ContentBounds);
        ctx.VG.FillRect(area.ToRectangle(), fill);
        ctx.PopClip();
    }

    private Color PartColor(string name, Color fallback)
    {
        PartStyle part = GetPartStyle(name);
        Color color = part.HasBackground ? part.Box.BackgroundColor : fallback;
        color.A *= part.Opacity;
        return color;
    }

    // A curve from an output's point to an input's, leaving and arriving along the reading
    // direction.
    private void CurvePoints(Float2 from, Float2 to, List<Float2> outPoints)
    {
        float reach = CoreMath.Max(30.0f * m_zoom, CoreMath.Abs(to.X - from.X) * 0.5f);

        // Out of an output's right, into an input's left.
        Float2 c0 = new Float2(from.X + reach, from.Y);
        Float2 c1 = new Float2(to.X - reach, to.Y);
        const int steps = 32;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            float u = 1.0f - t;
            float a = u * u * u;
            float b = 3.0f * u * u * t;
            float c = 3.0f * u * t * t;
            float d = t * t * t;
            outPoints.Add(
                new Float2(
                    (a * from.X) + (b * c0.X) + (c * c1.X) + (d * to.X),
                    (a * from.Y) + (b * c0.Y) + (c * c1.Y) + (d * to.Y)));
        }
    }

    // A straight edge between two nodes' borders (`gap` to its right), or a loop on one node.
    private void EdgePoints(Rect from, Rect to, float gap, List<Float2> outPoints)
    {
        Float2 a = new Float2(
            from.X + (from.Width * 0.5f), from.Y + (from.Height * 0.5f));
        Float2 b = new Float2(to.X + (to.Width * 0.5f), to.Y + (to.Height * 0.5f));
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float length = CoreMath.Sqrt((dx * dx) + (dy * dy));
        if (length < 1e-3f)
        {
            // A node to itself: a loop over its top right corner.
            float corner = from.Right - (24.0f * m_zoom);
            float lift = 36.0f * m_zoom;
            float spread = 14.0f * m_zoom;
            Float2 start = new Float2(corner - spread, from.Y);
            Float2 end = new Float2(corner + spread, from.Y);
            Float2 c0 = new Float2(start.X - spread, from.Y - lift);
            Float2 c1 = new Float2(end.X + spread, from.Y - lift);
            const int loopSteps = 24;
            for (int i = 0; i <= loopSteps; i++)
            {
                float t = (float)i / loopSteps;
                float u = 1.0f - t;
                float p = u * u * u;
                float q = 3.0f * u * u * t;
                float r = 3.0f * u * t * t;
                float w = t * t * t;
                outPoints.Add(
                    new Float2(
                        (p * start.X) + (q * c0.X) + (r * c1.X) + (w * end.X),
                        (p * start.Y) + (q * c0.Y) + (r * c1.Y) + (w * end.Y)));
            }

            return;
        }

        dx /= length;
        dy /= length;

        // To the edge's right, so its reverse lies apart.
        Float2 side = new Float2(-dy * gap, dx * gap);

        // Where the line from the middle leaves each box.
        static float ExitAt(Rect box, float x, float y)
        {
            float hx = box.Width * 0.5f;
            float hy = box.Height * 0.5f;
            float tx = (CoreMath.Abs(x) > 1e-6f) ? (hx / CoreMath.Abs(x)) : 1e30f;
            float ty = (CoreMath.Abs(y) > 1e-6f) ? (hy / CoreMath.Abs(y)) : 1e30f;
            return CoreMath.Min(tx, ty);
        }

        float leave = ExitAt(from, dx, dy);
        float arrive = ExitAt(to, dx, dy);
        outPoints.Add(
            new Float2(a.X + (dx * leave) + side.X, a.Y + (dy * leave) + side.Y));
        outPoints.Add(
            new Float2(b.X - (dx * arrive) + side.X, b.Y - (dy * arrive) + side.Y));
    }

    private void StrokeLine(DrawContext ctx, ReadOnlySpan<Float2> points, Color color,
        float width, bool arrow)
    {
        if (points.Length < 2)
        {
            return;
        }

        PathBuilder line = new PathBuilder();
        line.MoveTo(points[0].X, points[0].Y);
        for (int i = 1; i < points.Length; i++)
        {
            line.LineTo(points[i].X, points[i].Y);
        }

        ctx.VG.StrokePath(line.ToPath(), color, new StrokeStyle(width));
        if (!arrow)
        {
            return;
        }

        // Its head at the end, along the last stretch.
        Float2 tip = points[^1];
        Float2 back = points[^2];
        float dx = tip.X - back.X;
        float dy = tip.Y - back.Y;
        float length = CoreMath.Sqrt((dx * dx) + (dy * dy));
        if (length < 1e-4f)
        {
            return;
        }

        dx /= length;
        dy /= length;
        float size = CoreMath.Clamp(9.0f * m_zoom, 6.0f, 14.0f);
        PathBuilder head = new PathBuilder();
        head.MoveTo(tip.X, tip.Y);
        head.LineTo(
            tip.X - (dx * size) - (dy * size * 0.55f),
            tip.Y - (dy * size) + (dx * size * 0.55f));
        head.LineTo(
            tip.X - (dx * size) + (dy * size * 0.55f),
            tip.Y - (dy * size) - (dx * size * 0.55f));
        head.Close();
        ctx.VG.FillPath(head.ToPath(), color);
    }
}
