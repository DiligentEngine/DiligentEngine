using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI;

// The frames chosen on one time axis: a lane per thread with its scopes stacked by depth, the
// GPU's passes in a lane of their own drawn as the scopes are; the ruler (the time from the first
// frame's start) and the frames' row pinned on top; the lanes' names in a column at the start, as
// wide as the frame strip's gutter. A scope keeps its name's colour in every lane. Scopes too
// narrow to draw are kept, side by side as one hatched block with their count, never dropped.
//
// Mouse first: the wheel zooms about the pointer (Shift and the wheel scroll the lanes), a drag
// pans (a middle drag too), a double click zooms to what is under the pointer (a scope; nothing:
// the frames again; a lane's name: the lane's span), Fit in the corner fits the frames. A click on
// a scope chooses its name (on nothing, none): its every instance lit and the rest dimmed, the
// page's other views told. A drag on the ruler marks a span (its length read out), a click there
// lets it go. A click on a lane's arrow folds it to one row. The hover outlines the name's other
// instances and names the scope with its duration.

[GuiReflect(true)]
public partial class ProfileTimeline : ProfilerWidget
{
    /// The lanes' names; the frame strip's gutter.
    public const float HeaderWidth = 128.0f;

    /// The ruler's ticks and times.
    public const float TickHeight = 20.0f;

    /// The frames' row under it.
    public const float FramesHeight = 16.0f;
    public const float RulerHeight = TickHeight + FramesHeight;

    /// A depth of scopes.
    public const float RowHeight = 18.0f;
    public const float LaneGap = 6.0f;

    /// Narrower scopes join a hatched block.
    public const float MinBarWidth = 3.0f;

    /// A lane's arrow, at its name's start.
    public const float FoldWidth = 18.0f;
    public const float MinLabelSpacing = 72.0f;
    public const float DragThreshold = 3.0f;

    /// The GPU's lane, among the threads' indices.
    public const uint GpuLane = ~0U;

    private double m_viewBegin;
    private double m_viewEnd = 1.0;
    private float m_scrollY;
    private readonly List<uint> m_folded = [];
    private Drag m_drag = Drag.None;
    private Float2 m_pressAt;
    private Float2 m_lastAt;
    private Float2 m_pointer;
    private bool m_pointerIn;

    // What Compute made, and what it made it from.
    private readonly List<Lane> m_lanes = [];
    private readonly List<Bar> m_bars = [];
    private readonly List<FrameEdge> m_edges = [];
    private int m_hovered = -1;
    private bool m_dirty = true;
    private double m_computedBegin;
    private double m_computedEnd;
    private float m_computedScroll;
    private float m_computedWidth = -1.0f;
    private float m_computedHeight = -1.0f;

    public ProfileTimeline()
    {
        Tag = "profiletimeline";
        TabFocusable = false;
    }

    private enum Drag : byte
    {
        None,

        /// Pressed in the lanes, not yet past the threshold: a click.
        PendingPan,
        Pan,

        /// Pressed on the ruler: a click lets the span go.
        PendingSpan,
        Span,
    }

    // === The view ===

    /// The time shown at the plot's start, in the source's ticks.
    public double ViewBegin => m_viewBegin;

    /// The time shown at the plot's end, in the source's ticks.
    public double ViewEnd => m_viewEnd;

    public float LaneScroll => m_scrollY;

    /// The plot (its own space): the content less the names' column.
    public Rect PlotBounds
    {
        get
        {
            Rect box = ContentBounds;
            float header = CoreMath.Min(HeaderWidth, box.Width);
            return new Rect(
                box.X + header, box.Y, CoreMath.Max(box.Width - header, 0.0f), box.Height);
        }
    }

    /// The lanes the draw and the tests read.
    public IReadOnlyList<Lane> Lanes
    {
        get
        {
            Compute();
            return m_lanes;
        }
    }

    /// The scopes in view, each as a bar.
    public IReadOnlyList<Bar> Bars
    {
        get
        {
            Compute();
            return m_bars;
        }
    }

    /// The scope under the pointer (-1: none): its index in Bars.
    public int HoveredBar
    {
        get
        {
            Compute();
            return ((m_hovered >= 0) && (m_hovered < m_bars.Count)) ? m_hovered : -1;
        }
    }

    /// The scope under the pointer named with its duration, else its own tooltip.
    public override string TooltipText
    {
        get
        {
            IProfileSource? source = Source;
            int hovered = HoveredBar;
            if ((hovered >= 0) && (source != null))
            {
                Bar bar = m_bars[hovered];
                float ms = ProfileWindow.TicksToMs(
                    bar.EndTick - bar.BeginTick, source.TickFrequency);
                return (bar.Merged > 0)
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"{bar.Merged} scopes too short to draw, {ms:F3} ms in all: zoom in")
                    : string.Create(
                        CultureInfo.InvariantCulture,
                        $"{source.NameOf(bar.Name)}  {ms:F3} ms");
            }

            return base.TooltipText;
        }
    }

    public override Cursor CursorNow => (m_drag == Drag.Pan) ? Cursor.Grabbing : base.CursorNow;

    private double MinSpan
    {
        get
        {
            IProfileSource? source = Source;
            return System.Math.Max(
                (source != null) ? (source.TickFrequency / 1.0e6) : 1.0, 1.0e-9);
        }
    }

    private float LanesHeight
    {
        get
        {
            Compute();
            float height = LaneGap;
            foreach (Lane lane in m_lanes)
            {
                height += lane.Height + LaneGap;
            }

            return height;
        }
    }

    /// The parts it draws, which the sheet styles as `tag::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        outParts.Add("separator");
        outParts.Add("frame-edge");
        outParts.Add("ruler");
        outParts.Add("tick");
        outParts.Add("frame");
        outParts.Add("header");
        outParts.Add("fit");
        outParts.Add("fold");
        outParts.Add("lane-name");
        outParts.Add("gpu-name");
        outParts.Add("bar");
        outParts.Add("hover");
        outParts.Add("chosen");
        outParts.Add("hatch");
        outParts.Add("activity");
        outParts.Add("span");
        outParts.Add("span-edge");
        outParts.Add("span-head");
    }

    /// The view back to the frames chosen: the first's start to the last's end or its last GPU
    /// pass's, whichever is later.
    public void FitView()
    {
        m_scrollY = 0.0f;
        if (FramesSpan(out long begin, out long end))
        {
            ZoomTo(begin, end);
        }
        else
        {
            m_viewBegin = 0.0;
            m_viewEnd = 1.0;
            Invalidate();
        }
    }

    /// Shows [begin, end] (ticks), with a sliver of room either side.
    public void ZoomTo(double begin, double end)
    {
        double span = System.Math.Max(end - begin, MinSpan);
        double room = span * 0.01;
        m_viewBegin = begin - room;
        m_viewEnd = begin + span + room;
        Invalidate();
    }

    /// Zooms by `factor` (above 1 in) about `x` (its own space): the time under it stays. No
    /// closer than a microsecond across the plot.
    public void ZoomAt(float x, float factor)
    {
        if (factor <= 0.0f)
        {
            return;
        }

        double anchor = TickAt(x);
        double span = System.Math.Max((m_viewEnd - m_viewBegin) / factor, MinSpan);
        Rect plot = PlotBounds;
        double along = (x - plot.X) / CoreMath.Max(plot.Width, 1.0f);
        m_viewBegin = anchor - (along * span);
        m_viewEnd = m_viewBegin + span;
        Invalidate();
    }

    /// Moves the view by `dx` pixels (positive shows earlier time) and the lanes by `dy`.
    public void PanBy(float dx, float dy)
    {
        double shift = dx / CoreMath.Max(PlotBounds.Width, 1.0f) * (m_viewEnd - m_viewBegin);
        m_viewBegin -= shift;
        m_viewEnd -= shift;
        ScrollLanes(-dy);
        Invalidate();
    }

    /// Scrolls the lanes by `dy` pixels (positive shows later lanes), kept over them.
    public void ScrollLanes(float dy)
    {
        m_scrollY = CoreMath.Clamp(
            m_scrollY + dy,
            0.0f,
            CoreMath.Max(LanesHeight - (PlotBounds.Height - RulerHeight), 0.0f));
        Invalidate();
    }

    /// The time at `x` (its own space).
    public double TickAt(float x)
    {
        Rect plot = PlotBounds;
        return m_viewBegin
            + ((x - plot.X) / CoreMath.Max(plot.Width, 1.0f) * (m_viewEnd - m_viewBegin));
    }

    /// Where a time is drawn.
    public float XAt(double tick)
    {
        Rect plot = PlotBounds;
        return plot.X + ((float)((tick - m_viewBegin) / (m_viewEnd - m_viewBegin)) * plot.Width);
    }

    // === Lanes ===

    /// Folds a lane to one row (its top scopes as plain activity), or opens it.
    public void SetFolded(uint thread, bool folded)
    {
        for (int i = 0; i < m_folded.Count; i++)
        {
            if (m_folded[i] == thread)
            {
                if (!folded)
                {
                    m_folded.RemoveAt(i);
                }

                m_dirty = true;
                Invalidate();
                return;
            }
        }

        if (folded)
        {
            m_folded.Add(thread);
        }

        m_dirty = true;
        Invalidate();
    }

    public bool IsFolded(uint thread) => m_folded.Contains(thread);

    // === The model (the draw and the tests read it) ===

    /// The bar at a point (its own space), or -1: its index in Bars.
    public int BarAt(Float2 point)
    {
        Compute();
        if (point.Y < (PlotBounds.Y + RulerHeight))
        {
            return -1;
        }

        for (int i = m_bars.Count - 1; i >= 0; i--)
        {
            Rect r = m_bars[i].Box;
            if ((point.X >= (r.X - 1.0f))
                && (point.X <= (r.X + CoreMath.Max(r.Width, 1.0f) + 1.0f))
                && (point.Y >= r.Y) && (point.Y < (r.Y + r.Height)))
            {
                return i;
            }
        }

        return -1;
    }

    /// The lane whose name is at a point (its own space), or -1.
    public int LaneAt(Float2 point)
    {
        Compute();
        for (int i = 0; i < m_lanes.Count; i++)
        {
            if ((point.Y >= m_lanes[i].Y)
                && (point.Y < (m_lanes[i].Y + m_lanes[i].Height + LaneGap)))
            {
                return i;
            }
        }

        return -1;
    }

    /// Whether a bar is the name chosen's.
    public bool IsChosen(Bar bar) =>
        (bar.Merged == 0) && (Focus != null) && Focus.Name.Is(bar.Name, bar.Gpu);

    public override void OnProfileSourceChanged()
    {
        m_dirty = true;
        Invalidate();
    }

    public override void OnProfileFramesChanged()
    {
        m_dirty = true;
        FitView();
    }

    public override void OnProfileChoiceChanged() => Invalidate();

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Compute();
        Rect box = ContentBounds;
        Rect plot = PlotBounds;
        IProfileSource? source = Source;
        Color separator = PartColor("separator", new Color(0.5f, 0.5f, 0.5f, 0.25f));
        Color edgeColor = PartColor("frame-edge", new Color(0.6f, 0.6f, 0.6f, 0.8f));
        Color dimText = PartTextColor("ruler");
        Color barText = PartTextColor("bar");
        Color hoverEdge = PartColor("hover", new Color(1.0f, 1.0f, 1.0f, 0.7f));
        Color chosenEdge = PartColor("chosen", new Color(1.0f, 1.0f, 1.0f, 1.0f));
        Color hatch = PartColor("hatch", new Color(0.55f, 0.57f, 0.62f, 0.35f));
        Color activity = PartColor("activity", new Color(0.44f, 0.53f, 0.72f, 0.4f));
        bool choosing = (Focus != null) && Focus.Name.Any;
        int hoveredIndex = HoveredBar;

        // The lanes: their separators, then their scopes.
        ctx.PushClip(new Rect(
            plot.X,
            plot.Y + RulerHeight,
            plot.Width,
            CoreMath.Max(plot.Height - RulerHeight, 0.0f)));
        foreach (Lane lane in m_lanes)
        {
            ctx.VG.FillRect(
                new Rectangle(
                    plot.X, lane.Y + lane.Height + (LaneGap * 0.5f), plot.Width, 1.0f),
                separator);
        }

        foreach (Bar bar in m_bars)
        {
            Lane lane = m_lanes[(int)bar.LaneIndex];
            if (bar.Merged > 0)
            {
                DrawHatch(ctx, bar.Box, hatch);
                if (bar.Box.Width > 28.0f)
                {
                    DrawLabel(
                        ctx,
                        string.Create(CultureInfo.InvariantCulture, $"×{bar.Merged}"),
                        bar.Box,
                        barText,
                        TextHAlign.Center);
                }

                continue;
            }

            string name = (source != null) ? source.NameOf(bar.Name) : string.Empty;
            Color color = lane.Folded ? activity : NameColor(name);
            if (choosing && !IsChosen(bar))
            {
                color.A *= 0.45f;
            }

            ctx.VG.FillRect(bar.Box.ToRectangle(), color);
            if (IsChosen(bar))
            {
                ctx.VG.StrokeRect(bar.Box.ToRectangle(), chosenEdge, 1.0f);
            }
            else if ((hoveredIndex >= 0) && (m_bars[hoveredIndex].Merged == 0)
                && (m_bars[hoveredIndex].Name == bar.Name)
                && (m_bars[hoveredIndex].Gpu == bar.Gpu))
            {
                ctx.VG.StrokeRect(bar.Box.ToRectangle(), hoverEdge, 1.0f);
            }

            if (!lane.Folded && (bar.Box.Width > 24.0f) && (source != null))
            {
                float ms = ProfileWindow.TicksToMs(
                    bar.EndTick - bar.BeginTick, source.TickFrequency);
                string label = string.Create(
                    CultureInfo.InvariantCulture, $"{name}  {ms:F2} ms");
                bool roomy = (LabelWidth(label) + 8.0f) < bar.Box.Width;
                Color text = barText;
                if (choosing && !IsChosen(bar))
                {
                    text.A *= 0.6f;
                }

                DrawLabel(
                    ctx,
                    roomy ? label : name,
                    new Rect(
                        bar.Box.X + 4.0f, bar.Box.Y, bar.Box.Width - 8.0f, bar.Box.Height),
                    text,
                    TextHAlign.Center);
            }
        }

        ctx.PopClip();

        // The frames' edges, down the ruler's foot and the lanes; the span marked.
        ctx.PushClip(new Rect(
            plot.X,
            plot.Y + TickHeight,
            plot.Width,
            CoreMath.Max(plot.Height - TickHeight, 0.0f)));
        foreach (FrameEdge edge in m_edges)
        {
            ctx.VG.FillRect(
                new Rectangle(
                    CoreMath.Floor(edge.X),
                    plot.Y + TickHeight,
                    1.0f,
                    plot.Height - TickHeight),
                edgeColor);
        }

        ctx.PopClip();
        ctx.PushClip(plot);
        if ((Focus != null) && Focus.Span.Any)
        {
            MarkedSpan span = Focus.Span;
            float x0 = XAt(span.BeginTick);
            float x1 = XAt(span.EndTick);
            ctx.VG.FillRect(
                new Rectangle(x0, plot.Y, x1 - x0, plot.Height),
                PartColor("span", new Color(0.18f, 0.43f, 0.87f, 0.12f)));
            Color spanEdge = PartColor("span-edge", new Color(0.18f, 0.43f, 0.87f, 1.0f));
            ctx.VG.FillRect(
                new Rectangle(CoreMath.Floor(x0), plot.Y, 1.0f, plot.Height), spanEdge);
            ctx.VG.FillRect(
                new Rectangle(CoreMath.Floor(x1), plot.Y, 1.0f, plot.Height), spanEdge);
        }

        ctx.PopClip();

        // The ruler: its ticks and times, the span's length, the frames' numbers.
        ctx.VG.FillRect(
            new Rectangle(plot.X, plot.Y, plot.Width, RulerHeight),
            PartColor("ruler", new Color(0.0f, 0.0f, 0.0f, 0.15f)));
        ctx.PushClip(new Rect(plot.X, plot.Y, plot.Width, RulerHeight));
        DrawTicks(ctx, plot, dimText);
        if ((Focus != null) && Focus.Span.Any && (source != null))
        {
            MarkedSpan span = Focus.Span;
            float x0 = XAt(span.BeginTick);
            float x1 = XAt(span.EndTick);
            ctx.VG.FillRect(
                new Rectangle(x0, plot.Y, x1 - x0, TickHeight),
                PartColor("span-head", new Color(0.18f, 0.43f, 0.87f, 0.35f)));
            float spanMs = ProfileWindow.TicksToMs(
                span.EndTick - span.BeginTick, source.TickFrequency);
            string label = string.Create(CultureInfo.InvariantCulture, $"{spanMs:F2} ms");
            DrawLabel(
                ctx,
                label,
                new Rect(
                    x0,
                    plot.Y,
                    CoreMath.Max(x1 - x0, LabelWidth(label) + 8.0f),
                    TickHeight),
                PartTextColor("span-head"),
                TextHAlign.Center);
        }

        foreach (FrameEdge edge in m_edges)
        {
            float room = edge.Next - edge.X;
            if ((room < 30.0f) || (source == null))
            {
                continue;
            }

            string label = (room > 150.0f)
                ? string.Create(
                    CultureInfo.InvariantCulture, $"Frame {edge.Frame}  {edge.Ms:F2} ms")
                : edge.Frame.ToString(CultureInfo.InvariantCulture);
            float x = CoreMath.Max(edge.X, plot.X) + 3.0f;
            DrawLabel(
                ctx,
                label,
                new Rect(
                    x,
                    plot.Y + TickHeight,
                    CoreMath.Min(edge.Next, plot.Right) - x - 3.0f,
                    FramesHeight),
                PartTextColor("frame"));
        }

        ctx.PopClip();

        // The names' column over everything: the corner's Fit, then each lane's arrow and name.
        Rect header = new Rect(box.X, box.Y, plot.X - box.X, box.Height);
        ctx.VG.FillRect(
            header.ToRectangle(), PartColor("header", new Color(0.0f, 0.0f, 0.0f, 0.1f)));
        ctx.VG.FillRect(new Rectangle(plot.X - 1.0f, box.Y, 1.0f, box.Height), separator);
        DrawLabel(
            ctx,
            "Fit",
            new Rect(header.X, header.Y, header.Width, RulerHeight),
            PartTextColor("fit"),
            TextHAlign.Center);
        ctx.VG.FillRect(
            new Rectangle(header.X, plot.Y + RulerHeight - 1.0f, header.Width, 1.0f),
            separator);
        ctx.PushClip(new Rect(
            header.X,
            plot.Y + RulerHeight,
            header.Width,
            CoreMath.Max(header.Height - RulerHeight, 0.0f)));
        Color fold = PartColor("fold", dimText);
        foreach (Lane lane in m_lanes)
        {
            DrawArrow(
                ctx,
                new Float2(header.X + 9.0f, lane.Y + (RowHeight * 0.5f)),
                lane.Folded,
                fold);
            DrawLabel(
                ctx,
                lane.Name,
                new Rect(
                    header.X + FoldWidth,
                    lane.Y,
                    header.Width - FoldWidth - 4.0f,
                    RowHeight),
                PartTextColor(lane.Gpu ? "gpu-name" : "lane-name"));
        }

        ctx.PopClip();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Float2 at = Local(e.Position);
        Rect plot = PlotBounds;
        if (e.Button == MouseButton.Middle)
        {
            e.Handled = true;
            BeginDrag(Drag.Pan, at);
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        if (at.X < plot.X)
        {
            // The corner's Fit, a lane's arrow, a lane's name.
            if (at.Y < (plot.Y + RulerHeight))
            {
                FitView();
                return;
            }

            int lane = LaneAt(at);
            if (lane < 0)
            {
                return;
            }

            Lane shown = m_lanes[lane];
            if (e.ClickCount == 2)
            {
                ZoomToLane(shown);
            }
            else if (at.X < (plot.X - HeaderWidth + FoldWidth))
            {
                SetFolded(shown.Thread, !shown.Folded);
            }

            return;
        }

        if (at.Y < (plot.Y + RulerHeight))
        {
            BeginDrag(Drag.PendingSpan, at);
            return;
        }

        if (e.ClickCount == 2)
        {
            int bar = BarAt(at);
            if (bar >= 0)
            {
                ZoomTo(m_bars[bar].BeginTick, m_bars[bar].EndTick);
            }
            else
            {
                FitView();
            }

            return;
        }

        BeginDrag(Drag.PendingPan, at);
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Float2 at = Local(e.Position);
        m_pointer = at;
        m_pointerIn = true;
        bool past = (CoreMath.Abs(at.X - m_pressAt.X) >= DragThreshold)
            || (CoreMath.Abs(at.Y - m_pressAt.Y) >= DragThreshold);
        if ((m_drag == Drag.PendingPan) && past)
        {
            m_drag = Drag.Pan;
        }

        if ((m_drag == Drag.PendingSpan) && past)
        {
            m_drag = Drag.Span;
        }

        if (m_drag == Drag.Pan)
        {
            PanBy(at.X - m_lastAt.X, at.Y - m_lastAt.Y);
            m_lastAt = at;
        }
        else if ((m_drag == Drag.Span) && (Focus != null))
        {
            // To the nearest tick on either side.
            double from = System.Math.Max(TickAt(m_pressAt.X), 0.0) + 0.5;
            double to = System.Math.Max(TickAt(at.X), 0.0) + 0.5;
            Focus.SetSpan((long)from, (long)to);
        }

        Hover();
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button == MouseButton.Left)
        {
            if ((m_drag == Drag.PendingPan) && (Focus != null))
            {
                // A click: the name of the scope under it chosen, or none.
                int bar = BarAt(m_pressAt);
                if ((bar >= 0) && (m_bars[bar].Merged == 0))
                {
                    Focus.ChooseName(m_bars[bar].Name, m_bars[bar].Gpu);
                }
                else if (bar < 0)
                {
                    Focus.ClearName();
                }
            }
            else if ((m_drag == Drag.PendingSpan) && (Focus != null))
            {
                Focus.ClearSpan();
            }
        }

        if ((e.Button == MouseButton.Left)
            || ((e.Button == MouseButton.Middle) && (m_drag == Drag.Pan)))
        {
            m_drag = Drag.None;
        }
    }

    protected override void OnPointerCancel(MouseEvent e) => m_drag = Drag.None;

    protected override void OnMouseLeave(MouseEvent e)
    {
        base.OnMouseLeave(e);
        m_pointerIn = false;
        Hover();
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;
        if ((e.Modifiers & Events.KeyModShift) != 0)
        {
            ScrollLanes(
                -((e.Delta.Y != 0.0f) ? e.Delta.Y : e.Delta.X) * RowHeight * 3.0f);
            return;
        }

        if (e.Delta.Y != 0.0f)
        {
            ZoomAt(Local(e.Position).X, CoreMath.Pow(1.25f, e.Delta.Y));
        }
    }

    // `ms` to the decimals of `step`.
    private static string FormatStep(float ms, float step)
    {
        int decimals = 0;
        for (float s = step; (s < 0.999f) && (decimals < 6); s *= 10.0f)
        {
            decimals++;
        }

        return ms.ToString(
            string.Create(CultureInfo.InvariantCulture, $"F{decimals}"),
            CultureInfo.InvariantCulture);
    }

    private static float PickStep(float least)
    {
        if (least <= 0.0f)
        {
            return 1.0f;
        }

        float magnitude = CoreMath.Pow(
            10.0f, CoreMath.Floor(CoreMath.Log(least) / CoreMath.Log(10.0f)));
        float[] steps = [1.0f, 2.0f, 5.0f, 10.0f];
        foreach (float m in steps)
        {
            if ((m * magnitude) >= (least * 0.9999f))
            {
                return m * magnitude;
            }
        }

        return 10.0f * magnitude;
    }

    // A block of scopes too narrow to draw: diagonal strokes over a faint fill.
    private static void DrawHatch(DrawContext ctx, Rect r, Color color)
    {
        ctx.VG.FillRect(r.ToRectangle(), color);
        ctx.PushClip(r);
        Color stroke = color;
        stroke.A = CoreMath.Min(color.A * 2.0f, 1.0f);
        for (float x = r.X - r.Height; x < r.Right; x += 5.0f)
        {
            ctx.VG.DrawLine(
                new Float2(x, r.Bottom), new Float2(x + r.Height, r.Y), stroke, 1.0f);
        }

        ctx.PopClip();
    }

    // A lane's arrow: down when open, toward the name when folded.
    private static void DrawArrow(DrawContext ctx, Float2 at, bool folded, Color color)
    {
        PathBuilder arrow = new PathBuilder();
        if (folded)
        {
            arrow.MoveTo(at.X - 2.0f, at.Y - 4.0f);
            arrow.LineTo(at.X + 3.0f, at.Y);
            arrow.LineTo(at.X - 2.0f, at.Y + 4.0f);
        }
        else
        {
            arrow.MoveTo(at.X - 4.0f, at.Y - 2.0f);
            arrow.LineTo(at.X + 4.0f, at.Y - 2.0f);
            arrow.LineTo(at.X, at.Y + 3.0f);
        }

        arrow.Close();
        ctx.VG.FillPath(arrow.ToPath(), color);
    }

    // The frames chosen's span in ticks; false when none has a record.
    private bool FramesSpan(out long begin, out long end)
    {
        begin = 0;
        end = 0;
        IProfileSource? source = Source;
        FrameRange frames = (Focus != null) ? Focus.Frames : new FrameRange();
        bool any = false;
        for (ulong n = frames.First; (source != null) && !frames.Empty && (n <= frames.Last); n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            long last = frame.EndTick;
            foreach (GpuPassEvent pass in frame.Gpu)
            {
                last = System.Math.Max(last, pass.EndTick);
            }

            begin = any ? System.Math.Min(begin, frame.BeginTick) : frame.BeginTick;
            end = any ? System.Math.Max(end, last) : last;
            any = true;
        }

        return any;
    }

    private void ZoomToLane(Lane lane)
    {
        bool any = false;
        double begin = 0.0;
        double end = 0.0;
        List<Bar> bars = [];
        AllBarsOf(lane, bars);
        foreach (Bar bar in bars)
        {
            begin = any ? System.Math.Min(begin, bar.BeginTick) : bar.BeginTick;
            end = any ? System.Math.Max(end, bar.EndTick) : bar.EndTick;
            any = true;
        }

        if (any)
        {
            ZoomTo(begin, end);
        }
    }

    // Every scope of a lane in the frames chosen, in view or not.
    private void AllBarsOf(Lane lane, List<Bar> outBars)
    {
        IProfileSource? source = Source;
        FrameRange frames = (Focus != null) ? Focus.Frames : new FrameRange();
        for (ulong n = frames.First; (source != null) && !frames.Empty && (n <= frames.Last); n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            if (lane.Gpu)
            {
                foreach (GpuPassEvent pass in frame.Gpu)
                {
                    outBars.Add(new Bar(
                        0, pass.Depth, pass.Name, true, pass.BeginTick, pass.EndTick, 0,
                        default));
                }
            }
            else
            {
                foreach (ThreadFrame thread in frame.Threads)
                {
                    if (thread.Thread != lane.Thread)
                    {
                        continue;
                    }

                    foreach (ScopeEvent scopeEvent in thread.Scopes)
                    {
                        outBars.Add(new Bar(
                            0,
                            scopeEvent.Depth,
                            scopeEvent.Name,
                            false,
                            scopeEvent.BeginTick,
                            scopeEvent.EndTick,
                            0,
                            default));
                    }
                }
            }
        }
    }

    private void BeginDrag(Drag drag, Float2 at)
    {
        m_drag = drag;
        m_pressAt = at;
        m_lastAt = at;
    }

    private void Hover()
    {
        int hovered = m_pointerIn ? BarAt(m_pointer) : -1;
        if (hovered != m_hovered)
        {
            m_hovered = hovered;
            Invalidate();
        }
    }

    // The lanes, their scopes in view and the frames' edges, from the frames chosen.
    private void Compute()
    {
        Rect plot = PlotBounds;
        Rect bounds = ContentBounds;
        bool same = !m_dirty && (m_computedBegin == m_viewBegin) && (m_computedEnd == m_viewEnd)
            && (m_computedScroll == m_scrollY) && (m_computedWidth == bounds.Width)
            && (m_computedHeight == bounds.Height);
        if (same)
        {
            return;
        }

        m_dirty = false;
        m_computedBegin = m_viewBegin;
        m_computedEnd = m_viewEnd;
        m_computedScroll = m_scrollY;
        m_computedWidth = bounds.Width;
        m_computedHeight = bounds.Height;
        m_lanes.Clear();
        m_bars.Clear();
        m_edges.Clear();
        IProfileSource? source = Source;
        FrameRange frames = (Focus != null) ? Focus.Frames : new FrameRange();
        if ((source == null) || frames.Empty || (plot.Width <= 0.0f))
        {
            m_hovered = -1;
            return;
        }

        // The lanes: each thread with a scope in the frames, in the threads' order, then the GPU.
        uint gpuDepths = 0;
        bool anyGpu = false;
        for (ulong n = frames.First; n <= frames.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            foreach (ThreadFrame thread in frame.Threads)
            {
                if (thread.Scopes.Count == 0)
                {
                    continue;
                }

                Lane lane = LaneFor(thread.Thread, source);
                foreach (ScopeEvent scopeEvent in thread.Scopes)
                {
                    lane.Depths = System.Math.Max(lane.Depths, scopeEvent.Depth + 1);
                }
            }

            foreach (GpuPassEvent pass in frame.Gpu)
            {
                anyGpu = true;
                gpuDepths = System.Math.Max(gpuDepths, pass.Depth + 1);
            }
        }

        if (anyGpu)
        {
            m_lanes.Add(new Lane
            {
                Name = "GPU",
                Gpu = true,
                Thread = GpuLane,
                Depths = System.Math.Max(gpuDepths, 1u),
            });
        }

        float y = plot.Y + RulerHeight + LaneGap - m_scrollY;
        foreach (Lane lane in m_lanes)
        {
            lane.Folded = IsFolded(lane.Thread);
            lane.Y = y;
            lane.Height = (lane.Folded ? 1 : lane.Depths) * RowHeight;
            y += lane.Height + LaneGap;
        }

        // The scopes in view, a lane and a depth at a time so narrow ones join their neighbours.
        for (uint l = 0; l < (uint)m_lanes.Count; l++)
        {
            Lane lane = m_lanes[(int)l];
            for (uint depth = 0; depth < (lane.Folded ? 1 : lane.Depths); depth++)
            {
                Pending pending = default;
                for (ulong n = frames.First; n <= frames.Last; n++)
                {
                    FrameRecord? frame = source.Frame(n);
                    if (frame == null)
                    {
                        continue;
                    }

                    if (lane.Gpu)
                    {
                        foreach (GpuPassEvent pass in frame.Gpu)
                        {
                            if (pass.Depth == depth)
                            {
                                Place(
                                    ref pending, l, depth, pass.Name, true, pass.BeginTick,
                                    pass.EndTick);
                            }
                        }
                    }
                    else
                    {
                        foreach (ThreadFrame thread in frame.Threads)
                        {
                            if (thread.Thread != lane.Thread)
                            {
                                continue;
                            }

                            foreach (ScopeEvent scopeEvent in thread.Scopes)
                            {
                                if (scopeEvent.Depth == depth)
                                {
                                    Place(
                                        ref pending, l, depth, scopeEvent.Name, false,
                                        scopeEvent.BeginTick, scopeEvent.EndTick);
                                }
                            }
                        }
                    }
                }

                Flush(ref pending);
            }
        }

        for (ulong n = frames.First; n <= frames.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            FrameEdge edge = new FrameEdge
            {
                Frame = n,
                X = XAt(frame.BeginTick),
                Next = XAt(frame.EndTick),
                Ms = ProfileWindow.TicksToMs(
                    frame.EndTick - frame.BeginTick, source.TickFrequency),
            };

            if ((edge.Next >= plot.X) && (edge.X <= plot.Right))
            {
                m_edges.Add(edge);
            }
        }

        // The bars are new: the one under the pointer is found again.
        m_hovered = -1;
        if (m_pointerIn && (m_pointer.Y >= (plot.Y + RulerHeight)))
        {
            for (int i = m_bars.Count - 1; (i >= 0) && (m_hovered < 0); i--)
            {
                Rect r = m_bars[i].Box;
                if ((m_pointer.X >= (r.X - 1.0f))
                    && (m_pointer.X <= (r.X + CoreMath.Max(r.Width, 1.0f) + 1.0f))
                    && (m_pointer.Y >= r.Y) && (m_pointer.Y < (r.Y + r.Height)))
                {
                    m_hovered = i;
                }
            }
        }
    }

    private void Place(ref Pending pending, uint lane, uint depth, uint name, bool gpu, long begin,
        long end)
    {
        Rect plot = PlotBounds;
        float x0 = XAt(begin);
        float x1 = XAt(end);
        if ((x1 < plot.X) || (x0 > plot.Right))
        {
            return;
        }

        float top = m_lanes[(int)lane].Y + (depth * RowHeight) + 1.0f;
        if ((x1 - x0) >= MinBarWidth)
        {
            Flush(ref pending);
            float left = CoreMath.Max(x0, plot.X - 2.0f);
            m_bars.Add(new Bar(
                lane,
                depth,
                name,
                gpu,
                begin,
                end,
                0,
                new Rect(
                    left,
                    top,
                    CoreMath.Min(x1, plot.Right + 2.0f) - left,
                    RowHeight - 2.0f)));
            return;
        }

        if (pending.Open && ((x0 - pending.Block.Box.Right) <= 2.0f))
        {
            Bar block = pending.Block;
            block.EndTick = System.Math.Max(block.EndTick, end);
            Rect box = block.Box;
            box.Width = CoreMath.Max(box.Width, x1 - box.X);
            block.Box = box;
            block.Merged++;
            pending.Block = block;
            return;
        }

        Flush(ref pending);
        pending.Open = true;
        pending.Block = new Bar(
            lane, depth, name, gpu, begin, end, 1,
            new Rect(x0, top, x1 - x0, RowHeight - 2.0f));
    }

    private void Flush(ref Pending pending)
    {
        if (!pending.Open)
        {
            return;
        }

        pending.Open = false;
        Bar block = pending.Block;
        Rect box = block.Box;
        box.Width = CoreMath.Max(box.Width, 1.0f);
        block.Box = box;
        if (block.Merged == 1)
        {
            // One narrow scope alone: a thin bar of its own.
            block.Merged = 0;
        }

        m_bars.Add(block);
    }

    private Lane LaneFor(uint thread, IProfileSource source)
    {
        int at = 0;
        while ((at < m_lanes.Count) && (m_lanes[at].Thread < thread))
        {
            at++;
        }

        if ((at < m_lanes.Count) && (m_lanes[at].Thread == thread))
        {
            return m_lanes[at];
        }

        Lane lane = new Lane
        {
            Thread = thread,
        };

        foreach (ThreadInfo info in source.Threads)
        {
            if (info.Index == thread)
            {
                lane.Name = info.Name;
            }
        }

        if (lane.Name.Length == 0)
        {
            lane.Name = string.Create(CultureInfo.InvariantCulture, $"Thread {thread}");
        }

        m_lanes.Insert(at, lane);
        return lane;
    }

    // The ruler's ticks: a step of 1, 2 or 5 times a power of ten of ms, at least the label
    // spacing apart, labelled from the first frame's start.
    private void DrawTicks(DrawContext ctx, Rect plot, Color text)
    {
        IProfileSource? source = Source;
        if (source == null)
        {
            return;
        }

        if (!FramesSpan(out long origin, out _))
        {
            return;
        }

        double msPerPixel = (m_viewEnd - m_viewBegin) / source.TickFrequency * 1000.0
            / CoreMath.Max(plot.Width, 1.0f);
        float step = PickStep((float)(msPerPixel * MinLabelSpacing));
        double ticksPerMs = source.TickFrequency / 1000.0;
        double firstMs = (m_viewBegin - origin) / ticksPerMs;
        double lastMs = (m_viewEnd - origin) / ticksPerMs;
        Color tick = PartColor("tick", text);
        for (long i = (long)(firstMs / step) - 1; (i * (double)step) <= lastMs; i++)
        {
            double ms = i * (double)step;
            float x = XAt(origin + (ms * ticksPerMs));
            ctx.VG.FillRect(
                new Rectangle(
                    CoreMath.Floor(x),
                    plot.Y + (TickHeight * 0.5f),
                    1.0f,
                    TickHeight * 0.5f),
                tick);
            string label = FormatStep((float)ms, step) + " ms";
            DrawLabel(
                ctx,
                label,
                new Rect(x + 3.0f, plot.Y, MinLabelSpacing, TickHeight * 0.6f),
                text);
        }
    }

    /// A lane. A class: it owns its name.
    public sealed class Lane
    {
        public string Name { get; set; } = string.Empty;

        public bool Gpu { get; set; }

        /// The thread's index; GpuLane for the GPU's.
        public uint Thread { get; set; }

        public uint Depths { get; set; } = 1;

        public bool Folded { get; set; }

        /// Its top in the view, after the lanes' scroll.
        public float Y { get; set; }

        public float Height { get; set; }
    }

    public struct Bar
    {
        /// Its lane's index in Lanes.
        public uint LaneIndex;
        public uint Depth;
        public uint Name;
        public bool Gpu;
        public long BeginTick;
        public long EndTick;

        /// 0: one scope; else the scopes a hatched block holds.
        public uint Merged;
        public Rect Box;

        public Bar(uint lane, uint depth, uint name, bool gpu, long beginTick, long endTick,
            uint merged, Rect rect)
        {
            LaneIndex = lane;
            Depth = depth;
            Name = name;
            Gpu = gpu;
            BeginTick = beginTick;
            EndTick = endTick;
            Merged = merged;
            Box = rect;
        }
    }

    private struct FrameEdge
    {
        public ulong Frame;

        /// Its start.
        public float X;

        /// Its end.
        public float Next;
        public float Ms;
    }

    // Narrow scopes side by side, gathered into one block.
    private struct Pending
    {
        public Bar Block;
        public bool Open;
    }
}
