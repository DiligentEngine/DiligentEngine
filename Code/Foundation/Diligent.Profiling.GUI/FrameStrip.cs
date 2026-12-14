using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.GUI;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI;

// The frames, side by side: the frame strip and the counters' plots under it, on one FrameAxis so
// they show the same frames at the same places. The strip's bars are each frame's CPU time against
// a budget (within it, over it, over twice it), on a scale with its values printed (twice the
// budget; the frames shown's longest without one), a bar past the scale clipped and marked; the
// frames chosen in the accent, boxed; the name chosen (a scope or a pass) drawn inside each bar as
// its share of the frame. A counter's plot is its value each frame between the least and the most
// shown, which it prints. More frames than pixels share a column, which shows the longest of them
// (a hitch never hidden by its neighbours).
//
// Mouse first, on any of them: a click chooses a frame, a drag a range; the wheel zooms about the
// pointer and a middle drag pans; a double click shows every frame again. While the axis fits
// (until a zoom or a pan) it follows the source's frames as they grow.
//
// WHERE THE BEEF COUNTED REFERENCES: FrameAxis was RefCounted and each view took a reference of
// its own. Here it is an ordinary object the views join and leave, as ProfileFocus is.

/// What a frame axis tells the views on it.
public interface IFrameAxisClient
{
    void OnFrameAxisChanged();
}

/// What the strip and the plots draw of each frame, worked out once from its records and kept: its
/// CPU time, its GPU time, the chosen name's time in it and each counter's value. A draw then reads
/// a few numbers per frame instead of every scope of every frame shown, so it costs no more as a
/// capture grows long. An entry is checked against the frame's ticks, so a cleared or reloaded
/// capture is read afresh; a frame's GPU times, which may arrive frames after it ended, are taken
/// again until they have; the chosen name's time is taken again when another name is chosen; and
/// entries for frames the source no longer holds go as it moves on.
public sealed class FrameTotals
{
    private readonly Dictionary<ulong, Entry> m_entries = [];
    private IProfileSource? m_source;

    /// How many frames have totals kept (the tests read it).
    public int KeptCount => m_entries.Count;

    /// Frame `n`'s totals, `name`'s time among them; false when the source has no record of it.
    public bool Of(IProfileSource source, ulong n, ChosenName name, out Totals totals)
    {
        ArgumentNullException.ThrowIfNull(source);
        totals = default;
        Entry? entry = Find(source, n);
        if (entry == null)
        {
            return false;
        }

        FrameRecord frame = entry.Frame;
        ulong frequency = source.TickFrequency;
        if (!entry.GpuTaken)
        {
            entry.GpuTaken = frame.GpuValid;
            entry.Totals.Gpu = frame.GpuValid && (frame.Gpu.Count != 0);
            if (entry.Totals.Gpu)
            {
                long begin = frame.Gpu[0].BeginTick;
                long end = frame.Gpu[0].EndTick;
                foreach (GpuPassEvent pass in frame.Gpu)
                {
                    begin = System.Math.Min(begin, pass.BeginTick);
                    end = System.Math.Max(end, pass.EndTick);
                }

                entry.Totals.GpuMs = ProfileWindow.TicksToMs(end - begin, frequency);
            }
        }

        // A GPU pass's time is taken again until the frame's GPU times have arrived.
        if (!(entry.ChosenTaken && (entry.ChosenFor == name)) || (name.Gpu && !frame.GpuValid))
        {
            entry.ChosenFor = name;
            entry.ChosenTaken = true;
            entry.Totals.ChosenMs = ProfileWindow.TicksToMs(
                ProfileFrames.NameTicksInFrame(frame, name), frequency);
        }

        totals = entry.Totals;
        return true;
    }

    /// The value `counter` had in frame `n`; false when the frame set none.
    public bool CounterOf(IProfileSource source, ulong n, uint counter, out double value)
    {
        ArgumentNullException.ThrowIfNull(source);
        value = 0.0;
        Entry? entry = Find(source, n);
        if ((entry == null) || (counter >= (uint)entry.CounterSet.Count)
            || !entry.CounterSet[(int)counter])
        {
            return false;
        }

        value = entry.Counters[(int)counter];
        return true;
    }

    /// Frame `n`'s entry, made from its record when it has none or the record is another frame's.
    private Entry? Find(IProfileSource source, ulong n)
    {
        if (!ReferenceEquals(source, m_source))
        {
            m_entries.Clear();
            m_source = source;
        }

        FrameRecord? frame = source.Frame(n);
        if (frame == null)
        {
            return null;
        }

        if (m_entries.TryGetValue(n, out Entry? entry) && (entry.BeginTick == frame.BeginTick)
            && (entry.EndTick == frame.EndTick))
        {
            entry.Frame = frame;
            return entry;
        }

        Prune(source);
        Entry fresh = new Entry(frame)
        {
            BeginTick = frame.BeginTick,
            EndTick = frame.EndTick,
        };
        fresh.Totals.CpuMs = ProfileWindow.TicksToMs(
            frame.EndTick - frame.BeginTick, source.TickFrequency);
        foreach (CounterValue v in frame.Counters)
        {
            while (fresh.CounterSet.Count <= (int)v.Counter)
            {
                fresh.Counters.Add(0.0);
                fresh.CounterSet.Add(false);
            }

            fresh.Counters[(int)v.Counter] = v.Value;
            fresh.CounterSet[(int)v.Counter] = true;
        }

        m_entries[n] = fresh;
        return fresh;
    }

    /// Drops the entries of frames older than the source holds, once they are as many again as the
    /// frames it holds.
    private void Prune(IProfileSource source)
    {
        if (!source.HasFrames)
        {
            return;
        }

        ulong oldest = source.OldestFrame;
        ulong held = source.NewestFrame - oldest + 1;
        if ((ulong)m_entries.Count < (held * 2) + 64)
        {
            return;
        }

        List<ulong> gone = [];
        foreach (ulong n in m_entries.Keys)
        {
            if (n < oldest)
            {
                gone.Add(n);
            }
        }

        foreach (ulong n in gone)
        {
            _ = m_entries.Remove(n);
        }
    }

    public struct Totals
    {
        public float CpuMs;
        public float GpuMs;

        /// The frame has its GPU times.
        public bool Gpu;
        public float ChosenMs;
    }

    private sealed class Entry
    {
        public Entry(FrameRecord frame) => Frame = frame;

        /// The source's record, valid while the ticks match.
        public FrameRecord Frame;
        public long BeginTick;
        public long EndTick;
        public Totals Totals;
        public bool GpuTaken;
        public bool ChosenTaken;
        public ChosenName ChosenFor;

        /// By counter id, where CounterSet says the frame set it.
        public List<double> Counters { get; } = [];
        public List<bool> CounterSet { get; } = [];
    }
}

/// The frames a strip and its plots show: the frame at their start and how many across.
public sealed class FrameAxis
{
    /// Never fewer frames across than this (a zoom stops there).
    public const double MinFrames = 8.0;

    private double m_first;
    private double m_count = 1.0;
    private double m_oldest;
    private double m_newest;
    private bool m_any;
    private bool m_fits = true;

    // Not owned: each view leaves as it goes.
    private readonly List<IFrameAxisClient> m_clients = [];

    /// What the views on this axis draw of each frame, kept between draws.
    public FrameTotals Totals { get; } = new FrameTotals();

    /// The frame number at the views' start (fractional: a pan moves by less than a frame).
    public double First => m_first;

    /// How many frames lie across the views.
    public double Count => m_count;

    /// Whether it shows every frame of the source, following them as they grow.
    public bool Fits => m_fits;

    /// The whole frame number at or below `frame` (frame numbers are far past float's whole
    /// range).
    public static double Whole(double frame)
    {
        double truncated = (long)frame;
        return (truncated > frame) ? (truncated - 1.0) : truncated;
    }

    /// Shows [oldest, newest], and keeps doing so as Track is told of more.
    public void Fit(ulong oldest, ulong newest)
    {
        m_fits = true;
        Show(oldest, (double)(System.Math.Max(newest, oldest) - oldest + 1));
    }

    /// The source's frames now: while it fits, it shows them all.
    public void Track(IProfileSource? source)
    {
        m_any = (source != null) && source.HasFrames;
        m_oldest = m_any ? source!.OldestFrame : 0.0;
        m_newest = m_any ? source!.NewestFrame : 0.0;
        if (m_fits)
        {
            Show(m_oldest, m_any ? (m_newest - m_oldest + 1.0) : 1.0);
        }
    }

    /// Zooms by `factor` (above 1 in) about `frame`, which stays where it is: no closer than
    /// MinFrames across, no further than every frame.
    public void ZoomAbout(double frame, double factor)
    {
        if (factor <= 0.0)
        {
            return;
        }

        double along = (frame - m_first) / m_count;
        double most = m_any
            ? System.Math.Max(m_newest - m_oldest + 1.0, MinFrames)
            : m_count;
        double count = System.Math.Clamp(m_count / factor, MinFrames, most);
        m_fits = false;
        Show(frame - (along * count), count);
    }

    /// Moves by `frames` (positive shows later ones), kept over the source's frames.
    public void PanBy(double frames)
    {
        m_fits = false;
        Show(m_first + frames, m_count);
    }

    /// The frame at `offset` pixels into a view `width` wide.
    public double FrameAt(float offset, float width) =>
        m_first + (offset / CoreMath.Max(width, 1.0f) * m_count);

    /// Where a frame's start is in a view `width` wide.
    public float OffsetOf(double frame, float width) =>
        (float)((frame - m_first) / m_count * width);

    public void Join(IFrameAxisClient client) => m_clients.Add(client);

    public void Leave(IFrameAxisClient client)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (ReferenceEquals(m_clients[i], client))
            {
                m_clients.RemoveAt(i);
                return;
            }
        }
    }

    private void Show(double first, double count)
    {
        double shown = System.Math.Max(count, 1.0);
        double at = first;
        if (m_any)
        {
            double end = m_newest + 1.0;
            at = System.Math.Clamp(at, m_oldest, System.Math.Max(m_oldest, end - shown));
        }

        if ((at == m_first) && (shown == m_count))
        {
            return;
        }

        m_first = at;
        m_count = shown;
        foreach (IFrameAxisClient client in m_clients)
        {
            client.OnFrameAxisChanged();
        }
    }
}

/// A column of a strip or a plot: the frames it shows (one, or the several sharing a pixel) and
/// where it is drawn.
public struct FrameColumn
{
    public ulong First;
    public ulong Last;

    /// From the plot's start.
    public float X;
    public float Width;
}

/// What a strip and a plot share: the axis, the gutter at their start (the scale, a counter's
/// name) and the gestures.
[GuiReflect]
public abstract partial class FrameAxisView : ProfilerWidget, IFrameAxisClient
{
    /// The gutter at the start: the scale's values, a counter's name. The timeline's lane names
    /// are as wide, so the page's columns line up.
    public const float GutterWidth = 128.0f;
    public const float DragThreshold = 3.0f;

    private FrameAxis? m_axis;
    private System.Action? m_onFramesPicked;
    private bool m_choosing;
    private ulong m_pressFrame;
    private float m_pressX;
    private bool m_panning;
    private float m_panFrom;
    private double m_panFirst;
    private bool m_hovering;
    private float m_hoverX;
    private string m_hoverTip = string.Empty;

    protected FrameAxisView() => TabFocusable = false;

    /// The frames it shows (shared with the other views of the page).
    public FrameAxis? Axis
    {
        get => m_axis;
        set
        {
            m_axis?.Leave(this);
            m_axis = value;
            if (m_axis != null)
            {
                m_axis.Join(this);
                m_axis.Track(Source);
            }

            Invalidate();
        }
    }

    /// The plot's bounds (its own space): the content less the gutter.
    public Rect PlotBounds
    {
        get
        {
            Rect box = ContentBounds;
            float gutter = CoreMath.Min(GutterWidth, box.Width);
            return new Rect(
                box.X + gutter, box.Y, CoreMath.Max(box.Width - gutter, 0.0f), box.Height);
        }
    }

    /// The frame under the pointer described (its time, a counter's value), else its own tooltip.
    public override string TooltipText =>
        (m_hoverTip.Length != 0) ? m_hoverTip : base.TooltipText;

    public override Cursor CursorNow => m_panning ? Cursor.Grabbing : base.CursorNow;

    protected FrameAxis? AxisNow => m_axis;

    /// The parts it draws, which the sheet styles as `tag::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        outParts.Add("plot");
        outParts.Add("chosen-box");
        outParts.Add("chosen-fill");
    }

    /// Told when the user chooses frames here (a click, a drag): a page stops following then.
    public void SetOnFramesPicked(System.Action? callback) => m_onFramesPicked = callback;

    /// The frame at a point's x (its own space), clamped to the source's frames; false off them.
    public bool FrameAtX(float x, out ulong frame)
    {
        frame = 0;
        IProfileSource? source = Source;
        if ((m_axis == null) || (source == null) || !source.HasFrames)
        {
            return false;
        }

        Rect plot = PlotBounds;
        double at = m_axis.FrameAt(x - plot.X, plot.Width);
        double clamped = System.Math.Clamp(
            FrameAxis.Whole(at), source.OldestFrame, source.NewestFrame);
        frame = (ulong)clamped;
        return true;
    }

    /// The columns across the plot now (into `outColumns`, cleared first): a frame each, or the
    /// frames sharing a pixel.
    public void GetColumns(List<FrameColumn> outColumns)
    {
        ArgumentNullException.ThrowIfNull(outColumns);

        outColumns.Clear();
        IProfileSource? source = Source;
        if ((m_axis == null) || (source == null) || !source.HasFrames)
        {
            return;
        }

        Rect plot = PlotBounds;
        if (plot.Width <= 0.0f)
        {
            return;
        }

        ulong oldest = source.OldestFrame;
        ulong newest = source.NewestFrame;
        double perPixel = m_axis.Count / plot.Width;
        if (perPixel <= 1.0)
        {
            ulong first = (ulong)System.Math.Max(FrameAxis.Whole(m_axis.First), oldest);
            double end = System.Math.Min(m_axis.First + m_axis.Count, newest + 1.0);
            for (ulong n = first; n < end; n++)
            {
                FrameColumn column = new FrameColumn
                {
                    First = n,
                    Last = n,
                    X = m_axis.OffsetOf(n, plot.Width),
                };

                column.Width = m_axis.OffsetOf(n + 1, plot.Width) - column.X;
                outColumns.Add(column);
            }

            return;
        }

        int pixels = (int)CoreMath.Ceil(plot.Width);
        for (int x = 0; x < pixels; x++)
        {
            double from = System.Math.Max(
                FrameAxis.Whole(m_axis.FrameAt(x, plot.Width)), oldest);
            double to = System.Math.Min(
                FrameAxis.Whole(m_axis.FrameAt(x + 1, plot.Width) - 1e-9), newest);
            if (to < from)
            {
                continue;
            }

            outColumns.Add(new FrameColumn
            {
                First = (ulong)from,
                Last = (ulong)to,
                X = x,
                Width = 1.0f,
            });
        }
    }

    public void OnFrameAxisChanged() => Invalidate();

    public override void OnProfileSourceChanged()
    {
        m_axis?.Track(Source);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_axis == null)
        {
            return;
        }

        Float2 at = Local(e.Position);
        if (e.Button == MouseButton.Left)
        {
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                IProfileSource? source = Source;
                if ((source != null) && source.HasFrames)
                {
                    m_axis.Fit(source.OldestFrame, source.NewestFrame);
                }

                return;
            }

            if (!FrameAtX(at.X, out m_pressFrame))
            {
                return;
            }

            m_choosing = true;
            m_pressX = at.X;
            Pick(m_pressFrame, m_pressFrame);
        }
        else if (e.Button == MouseButton.Middle)
        {
            e.Handled = true;
            m_panning = true;
            m_panFrom = at.X;
            m_panFirst = m_axis.First;
        }
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Float2 at = Local(e.Position);
        m_hoverX = at.X;
        m_hovering = true;
        if (m_choosing && (CoreMath.Abs(at.X - m_pressX) >= DragThreshold))
        {
            if (FrameAtX(at.X, out ulong frame))
            {
                Pick(
                    System.Math.Min(frame, m_pressFrame),
                    System.Math.Max(frame, m_pressFrame));
            }
        }
        else if (m_panning && (m_axis != null))
        {
            Rect plot = PlotBounds;
            double perPixel = m_axis.Count / CoreMath.Max(plot.Width, 1.0f);
            m_axis.PanBy(m_panFirst - m_axis.First - ((at.X - m_panFrom) * perPixel));
        }

        UpdateHoverTip();
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button == MouseButton.Left)
        {
            m_choosing = false;
        }

        if (e.Button == MouseButton.Middle)
        {
            m_panning = false;
        }
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        m_choosing = false;
        m_panning = false;
    }

    protected override void OnMouseLeave(MouseEvent e)
    {
        base.OnMouseLeave(e);
        m_hovering = false;
        m_hoverTip = string.Empty;
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_axis == null) || (e.Delta.Y == 0.0f))
        {
            return;
        }

        e.Handled = true;
        Rect plot = PlotBounds;
        Float2 at = Local(e.Position);
        m_axis.ZoomAbout(
            m_axis.FrameAt(at.X - plot.X, plot.Width), CoreMath.Pow(1.25f, e.Delta.Y));
    }

    /// What the tooltip says over `frame` (the frame under the pointer).
    ///
    /// The Beef appended to a String the caller owned; here it hands the text back, as the rest of
    /// the port does.
    protected abstract string DescribeFrame(ulong frame);

    /// The frames chosen, drawn: their columns filled in the accent are the view's own; the box
    /// around them is common.
    protected void DrawChosenBox(DrawContext ctx, ReadOnlySpan<FrameColumn> columns, Rect plot)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        FrameRange chosen = (Focus != null) ? Focus.Frames : new FrameRange();
        if (chosen.Empty || columns.IsEmpty)
        {
            return;
        }

        float from = -1.0f;
        float to = -1.0f;
        foreach (FrameColumn column in columns)
        {
            if ((column.Last >= chosen.First) && (column.First <= chosen.Last))
            {
                if (from < 0.0f)
                {
                    from = column.X;
                }

                to = column.X + column.Width;
            }
        }

        if (from < 0.0f)
        {
            return;
        }

        Color edge = PartColor("chosen-box", new Color(0.36f, 0.55f, 0.95f, 1.0f));
        Color fill = PartColor("chosen-fill", new Color(0.18f, 0.43f, 0.87f, 0.14f));
        Rect box = new Rect(
            plot.X + from, plot.Y, CoreMath.Max(to - from, 2.0f), plot.Height);
        ctx.VG.FillRect(box.ToRectangle(), fill);
        ctx.VG.StrokeRect(box.ToRectangle(), edge, 1.0f);
    }

    private void Pick(ulong first, ulong last)
    {
        if (Focus == null)
        {
            return;
        }

        FrameRange range = new FrameRange
        {
            First = first,
            Last = last,
            Empty = false,
        };

        Focus.SetFrames(range);
        m_onFramesPicked?.Invoke();
    }

    private void UpdateHoverTip()
    {
        m_hoverTip = string.Empty;
        if (m_hovering && (m_hoverX >= PlotBounds.X) && FrameAtX(m_hoverX, out ulong frame))
        {
            m_hoverTip = DescribeFrame(frame);
        }
    }
}

/// A column's frames: the longest one's CPU and GPU times, and the chosen name's longest share in
/// them.
public struct FrameColumnTimes
{
    public float CpuMs;
    public float GpuMs;
    public float ChosenMs;
    public bool Any;

    /// A frame of it is among those chosen.
    public bool Chosen;
}

/// The frames' CPU times against a budget; the frames chosen; the name chosen inside them.
[GuiReflect(true)]
public partial class FrameStrip : FrameAxisView
{
    public const float DefaultHeight = 64.0f;

    private float m_budgetMs;

    public FrameStrip()
    {
        Tag = "framestrip";
        EditLayoutStyle(s => s.Height = LayoutLength.Px(DefaultHeight));
    }

    /// The frame's budget in ms (a frame within it is on time); 0: none.
    public float BudgetMs
    {
        get => m_budgetMs;
        set
        {
            m_budgetMs = CoreMath.Max(value, 0.0f);
            Invalidate();
        }
    }

    /// The parts it draws, which the sheet styles as `tag::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        outParts.Add("scale");
        outParts.Add("on-time");
        outParts.Add("over");
        outParts.Add("far-over");
        outParts.Add("clipped");
        outParts.Add("chosen");
        outParts.Add("share");
        outParts.Add("budget");
    }

    /// The bars' scale (ms at the plot's top) over these columns: twice the budget, or without one
    /// the longest frame shown rounded up to 1, 2 or 5 times a power of ten.
    public float ScaleMs(ReadOnlySpan<FrameColumnTimes> times)
    {
        if (m_budgetMs > 0.0f)
        {
            return m_budgetMs * 2.0f;
        }

        float most = 0.0f;
        foreach (FrameColumnTimes t in times)
        {
            most = CoreMath.Max(most, t.CpuMs);
        }

        return NiceCeiling(CoreMath.Max(most, 1.0f));
    }

    /// Each column's times (the longest of its frames), in the columns' order, into `outTimes`
    /// (cleared first).
    public void GetColumnTimes(ReadOnlySpan<FrameColumn> columns, List<FrameColumnTimes> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        IProfileSource? source = Source;
        if (source == null)
        {
            return;
        }

        FrameAxis? axis = AxisNow;
        if (axis == null)
        {
            return;
        }

        FrameTotals totals = axis.Totals;
        FrameRange chosen = (Focus != null) ? Focus.Frames : new FrameRange();
        ChosenName name = (Focus != null) ? Focus.Name : default;
        foreach (FrameColumn column in columns)
        {
            FrameColumnTimes times = default;
            for (ulong n = column.First; n <= column.Last; n++)
            {
                if (!totals.Of(source, n, name, out FrameTotals.Totals frame))
                {
                    continue;
                }

                times.Any = true;
                times.CpuMs = CoreMath.Max(times.CpuMs, frame.CpuMs);
                if (name.Any)
                {
                    times.ChosenMs = CoreMath.Max(times.ChosenMs, frame.ChosenMs);
                }

                if (frame.Gpu)
                {
                    times.GpuMs = CoreMath.Max(times.GpuMs, frame.GpuMs);
                }

                if (!chosen.Empty && (n >= chosen.First) && (n <= chosen.Last))
                {
                    times.Chosen = true;
                }
            }

            outTimes.Add(times);
        }
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect plot = PlotBounds;
        List<FrameColumn> columns = [];
        GetColumns(columns);
        List<FrameColumnTimes> times = [];
        GetColumnTimes(CollectionsMarshal.AsSpan(columns), times);
        float scale = ScaleMs(CollectionsMarshal.AsSpan(times));
        ctx.VG.FillRect(plot.ToRectangle(), PartColor("plot", new Color(0.0f, 0.0f, 0.0f, 0.18f)));

        // The scale: its top, the budget's line where there is one, its foot.
        Color dim = PartTextColor("scale");
        Rect gutter = new Rect(plot.X - GutterWidth, plot.Y, GutterWidth - 6.0f, plot.Height);
        DrawLabel(
            ctx,
            scale.ToString("F1", CultureInfo.InvariantCulture),
            new Rect(gutter.X, plot.Y, gutter.Width, 12.0f),
            dim,
            TextHAlign.End);
        DrawLabel(
            ctx,
            "0 ms",
            new Rect(gutter.X, plot.Bottom - 12.0f, gutter.Width, 12.0f),
            dim,
            TextHAlign.End);

        Color onTime = PartColor("on-time", new Color(0.25f, 0.61f, 0.42f, 1.0f));
        Color over = PartColor("over", new Color(0.79f, 0.60f, 0.18f, 1.0f));
        Color far = PartColor("far-over", new Color(0.78f, 0.31f, 0.25f, 1.0f));
        Color chosenColor = PartColor("chosen", new Color(0.18f, 0.43f, 0.87f, 1.0f));
        Color share = PartColor("share", new Color(0.0f, 0.0f, 0.0f, 0.40f));
        Color clip = PartColor("clipped", far);
        ctx.PushClip(plot);
        for (int i = 0; i < columns.Count; i++)
        {
            FrameColumnTimes t = times[i];
            if (!t.Any)
            {
                continue;
            }

            FrameColumn column = columns[i];
            float inset = (column.Width >= 3.0f) ? (column.Width * 0.12f) : 0.0f;
            float x = plot.X + column.X + inset;
            float w = CoreMath.Max(column.Width - (inset * 2.0f), 1.0f);
            float h = CoreMath.Min(t.CpuMs / scale, 1.0f) * plot.Height;
            Color color = onTime;
            if ((m_budgetMs > 0.0f) && (t.CpuMs > (m_budgetMs * 2.0f)))
            {
                color = far;
            }
            else if ((m_budgetMs > 0.0f) && (t.CpuMs > m_budgetMs))
            {
                color = over;
            }

            if (t.Chosen)
            {
                color = chosenColor;
            }

            ctx.VG.FillRect(new Rectangle(x, plot.Bottom - h, w, h), color);
            if (t.ChosenMs > 0.0f)
            {
                float sh = CoreMath.Min(t.ChosenMs / scale, 1.0f) * plot.Height;
                ctx.VG.FillRect(new Rectangle(x, plot.Bottom - sh, w, sh), share);
            }

            if (t.CpuMs > scale)
            {
                ctx.VG.FillRect(new Rectangle(x, plot.Y, w, 3.0f), clip);
            }
        }

        if (m_budgetMs > 0.0f)
        {
            Color line = PartColor("budget", new Color(0.6f, 0.6f, 0.6f, 0.9f));
            float y = CoreMath.Floor(plot.Bottom - (m_budgetMs / scale * plot.Height));
            ctx.VG.FillRect(new Rectangle(plot.X, y, plot.Width, 1.0f), line);
            ctx.PopClip();
            DrawLabel(
                ctx,
                m_budgetMs.ToString("F1", CultureInfo.InvariantCulture),
                new Rect(gutter.X, y - 6.0f, gutter.Width, 12.0f),
                dim,
                TextHAlign.End);
            ctx.PushClip(plot);
        }

        DrawChosenBox(ctx, CollectionsMarshal.AsSpan(columns), plot);
        ctx.PopClip();
    }

    protected override string DescribeFrame(ulong frame)
    {
        IProfileSource? source = Source;
        FrameRecord? record = source?.Frame(frame);
        if ((source == null) || (record == null))
        {
            return string.Create(CultureInfo.InvariantCulture, $"Frame {frame}: not recorded");
        }

        ulong frequency = source.TickFrequency;
        float ms = ProfileWindow.TicksToMs(record.EndTick - record.BeginTick, frequency);
        string text = string.Create(
            CultureInfo.InvariantCulture, $"Frame {frame}: {ms:F2} ms");
        if ((Focus != null) && Focus.Name.Any)
        {
            float nameMs = ProfileWindow.TicksToMs(
                ProfileFrames.NameTicksInFrame(record, Focus.Name), frequency);
            text += string.Create(
                CultureInfo.InvariantCulture,
                $", {source.NameOf(Focus.Name.Name)} {nameMs:F2} ms");
        }

        return text;
    }

    // The least of 1, 2 or 5 times a power of ten at least `value`.
    private static float NiceCeiling(float value)
    {
        float magnitude = CoreMath.Pow(
            10.0f, CoreMath.Floor(CoreMath.Log(value) / CoreMath.Log(10.0f)));
        float[] steps = [1.0f, 2.0f, 5.0f, 10.0f];
        foreach (float m in steps)
        {
            if ((m * magnitude) >= (value * 0.9999f))
            {
                return m * magnitude;
            }
        }

        return 10.0f * magnitude;
    }
}

/// A counter's value each frame, on the strip's axis: its name in the gutter, the least and the
/// most shown printed over the plot, and its mean over the frames chosen.
[GuiReflect(true)]
public partial class CounterPlot : FrameAxisView
{
    public const float DefaultHeight = 26.0f;

    private uint m_counter;

    public CounterPlot()
    {
        Tag = "counterplot";
        EditLayoutStyle(s => s.Height = LayoutLength.Px(DefaultHeight));
    }

    /// The counter it plots, by its index in the source's counters.
    public uint Counter
    {
        get => m_counter;
        set
        {
            m_counter = value;
            Invalidate();
        }
    }

    /// The parts it draws, which the sheet styles as `tag::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        outParts.Add("name");
        outParts.Add("bar");
        outParts.Add("chosen");
        outParts.Add("range");
        outParts.Add("range-backing");
    }

    /// Its mean over the frames chosen that set it (false: none chosen, or none of them did).
    public bool ChosenMean(out double mean)
    {
        mean = 0.0;
        IProfileSource? source = Source;
        FrameRange chosen = (Focus != null) ? Focus.Frames : new FrameRange();
        if ((source == null) || chosen.Empty)
        {
            return false;
        }

        double sum = 0.0;
        uint count = 0;
        for (ulong n = chosen.First; n <= chosen.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            foreach (CounterValue v in frame.Counters)
            {
                if (v.Counter == m_counter)
                {
                    sum += v.Value;
                    count++;
                }
            }
        }

        if (count == 0)
        {
            return false;
        }

        mean = sum / count;
        return true;
    }

    /// What it prints over its plot: the least and the most shown, the chosen frames' mean.
    public string RangeText(double least, double most)
    {
        IProfileSource? source = Source;
        if ((source == null) || (m_counter >= (uint)source.Counters.Length))
        {
            return string.Empty;
        }

        CounterUnit unit = source.Counters[(int)m_counter].Unit;
        string text = ProfileWindow.FormatCounter(least, unit) + " to "
            + ProfileWindow.FormatCounter(most, unit);
        if (ChosenMean(out double mean))
        {
            text += ", mean " + ProfileWindow.FormatCounter(mean, unit);
        }

        return text;
    }

    /// A column's value: the most of its frames' (false when none of them set it).
    public bool ColumnValue(FrameColumn column, out double value)
    {
        value = 0.0;
        IProfileSource? source = Source;
        FrameAxis? axis = AxisNow;
        bool any = false;
        for (ulong n = column.First; (source != null) && (axis != null) && (n <= column.Last); n++)
        {
            if (axis.Totals.CounterOf(source, n, m_counter, out double v))
            {
                value = any ? System.Math.Max(value, v) : v;
                any = true;
            }
        }

        return any;
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect plot = PlotBounds;
        ctx.VG.FillRect(plot.ToRectangle(), PartColor("plot", new Color(0.0f, 0.0f, 0.0f, 0.18f)));
        IProfileSource? source = Source;
        if ((source == null) || (m_counter >= (uint)source.Counters.Length))
        {
            return;
        }

        CounterInfo info = source.Counters[(int)m_counter];
        DrawLabel(
            ctx,
            info.Name,
            new Rect(plot.X - GutterWidth, plot.Y, GutterWidth - 6.0f, plot.Height),
            PartTextColor("name"),
            TextHAlign.End);

        List<FrameColumn> columns = [];
        GetColumns(columns);
        List<double> values = [];
        List<bool> set = [];
        double least = 0.0;
        double most = 0.0;
        bool any = false;
        foreach (FrameColumn column in columns)
        {
            bool has = ColumnValue(column, out double value);
            values.Add(value);
            set.Add(has);
            if (has)
            {
                least = any ? System.Math.Min(least, value) : value;
                most = any ? System.Math.Max(most, value) : value;
                any = true;
            }
        }

        if (!any)
        {
            return;
        }

        Color bar = PartColor("bar", new Color(0.44f, 0.53f, 0.72f, 1.0f));
        Color chosenColor = PartColor("chosen", new Color(0.18f, 0.43f, 0.87f, 1.0f));
        FrameRange chosen = (Focus != null) ? Focus.Frames : new FrameRange();
        double span = System.Math.Max(most - least, 1e-9);
        ctx.PushClip(plot);
        for (int i = 0; i < columns.Count; i++)
        {
            if (!set[i])
            {
                continue;
            }

            FrameColumn column = columns[i];

            // The least shown stands 2 pixels high, so a flat counter still shows.
            float h = 2.0f + ((float)((values[i] - least) / span) * (plot.Height - 4.0f));
            bool isChosen = !chosen.Empty && (column.Last >= chosen.First)
                && (column.First <= chosen.Last);
            ctx.VG.FillRect(
                new Rectangle(
                    plot.X + column.X, plot.Bottom - h, CoreMath.Max(column.Width, 1.0f), h),
                isChosen ? chosenColor : bar);
        }

        ctx.PopClip();
        string range = RangeText(least, most);

        // On a backing of the plot's colour at its end, so the bars under it never hide it.
        float width = CoreMath.Min(LabelWidth(range) + 8.0f, plot.Width);
        Rect backing = new Rect(
            plot.Right - width, plot.Y + 2.0f, width, plot.Height - 4.0f);
        ctx.VG.FillRoundedRect(
            backing.ToRectangle(),
            3.0f,
            PartColor("range-backing", new Color(0.1f, 0.1f, 0.12f, 0.85f)));
        DrawLabel(
            ctx,
            range,
            new Rect(backing.X + 4.0f, plot.Y, width - 8.0f, plot.Height),
            PartTextColor("range"),
            TextHAlign.End);
    }

    protected override string DescribeFrame(ulong frame)
    {
        IProfileSource? source = Source;
        if ((source == null) || (m_counter >= (uint)source.Counters.Length))
        {
            return string.Empty;
        }

        CounterInfo info = source.Counters[(int)m_counter];
        FrameColumn column = new FrameColumn
        {
            First = frame,
            Last = frame,
        };

        if (!ColumnValue(column, out double value))
        {
            return string.Create(
                CultureInfo.InvariantCulture, $"{info.Name} at frame {frame}: not set");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{info.Name} at frame {frame}: ")
            + ProfileWindow.FormatCounter(value, info.Unit);
    }
}
