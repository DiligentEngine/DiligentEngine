using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.GUI;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI;

// The in-game overlay on the GUI: the frame time graph (the newest frames' CPU and GPU times
// against the 60 and 30 fps budgets), the frame statistics, the top CPU scopes by their own time
// and the top GPU passes, and the counters, stacked on one translucent panel in a corner of
// whatever it fills. It never takes the pointer, so the game under it plays on. It reads the
// focus's source (the live store, for a game); the host shows it, arms the profiler while it
// shows, and calls Refresh each frame.
//
// Its colours are its parts' (`profileroverlay::panel`, `::plot`, `::cpu`, `::gpu`, `::budget`,
// `::note`, `::text`), each with the old overlay's colour where no sheet gives one: a game's sheet
// knows nothing of it, and it reads the same over any game.

/// Which corner of what it fills the panel sits in.
public enum OverlayCorner : byte
{
    TopRight,
    TopLeft,
    BottomRight,
    BottomLeft,
}

[GuiReflect]
public partial class ProfilerOverlay : ProfilerWidget
{
    public const float PanelWidth = 360.0f;

    /// The Beef's cPadding and cMargin; `PanelPadding` and `PanelMargin` alone would hide Node's.
    public const float PanelPadding = 8.0f;
    public const float Gap = 6.0f;
    public const float PanelMargin = 8.0f;
    public const float LineHeight = 15.0f;
    public const float GraphHeight = 64.0f;

    /// The graph and the statistics: two seconds at 60 fps.
    public const uint GraphFrames = 120;

    /// The lists and counters: steady, yet recent.
    public const uint ListFrames = 30;
    public const uint ScopeRows = 6;
    public const uint PassRows = 5;
    public const uint CounterColumns = 2;

    private static readonly float[] BudgetsMs = [16.667f, 33.333f];

    private static readonly string[] Parts =
        ["panel", "plot", "cpu", "gpu", "budget", "note", "text"];

    private readonly List<FrameTime> m_times = [];
    private readonly List<Float2> m_cpuPoints = [];
    private readonly List<Float2> m_gpuPoints = [];
    private readonly List<string> m_statLines = [];
    private readonly List<TopRow> m_scopes = [];
    private readonly List<TopRow> m_passes = [];
    private readonly List<CounterRow> m_counters = [];

    // A list's, as collected.
    private readonly List<TopEntry> m_entries = [];

    // The counters', as collected.
    private readonly List<CounterReading> m_readings = [];
    private float m_scaleMs = 20.0f;
    private OverlayCorner m_corner = OverlayCorner.TopRight;

    public ProfilerOverlay()
    {
        Tag = "profileroverlay";
        TabFocusable = false;

        // It shows; the game keeps the pointer.
        HitTestVisible = false;
        SetInlineStyle("font-size", "11px");
    }

    /// The budgets its graph marks, in ms: 60 and 30 fps.
    public static ReadOnlySpan<float> Budgets => BudgetsMs;

    public OverlayCorner Corner
    {
        get => m_corner;
        set
        {
            m_corner = value;
            Invalidate();
        }
    }

    // === What it shows (the model its draw reads; tests read it too) ===

    /// The panel in its own space, for the size it was last laid out at.
    public Rect Panel => PanelIn(ContentBounds);

    public float PanelHeight
    {
        get
        {
            float counterLines = System.Math.Max(
                (m_counters.Count + (int)CounterColumns - 1) / (int)CounterColumns, 1);
            return (2 * PanelPadding) + GraphHeight + (3 * LineHeight)
                + ((ScopeRows + 1) * LineHeight) + ((PassRows + 1) * LineHeight)
                + (counterLines * LineHeight) + (4 * Gap);
        }
    }

    /// The graph's top in ms (20 doubled until it holds the highest time).
    public float ScaleMs => m_scaleMs;

    /// The CPU line's points, in the graph's own space (newest at its right edge, a step a frame
    /// back from there).
    public IReadOnlyList<Float2> CpuPoints => m_cpuPoints;

    /// The GPU line's points, in the graph's own space.
    public IReadOnlyList<Float2> GpuPoints => m_gpuPoints;

    /// The statistics' three lines: the CPU's, the GPU's, the frame rate's.
    public IReadOnlyList<string> StatLines => m_statLines;

    public IReadOnlyList<TopRow> Scopes => m_scopes;

    public IReadOnlyList<TopRow> Passes => m_passes;

    public IReadOnlyList<CounterRow> Counters => m_counters;

    public static float ScaleFor(float highestMs)
    {
        float scale = 20.0f;
        while ((scale < highestMs) && (scale < 10240.0f))
        {
            scale *= 2.0f;
        }

        return scale;
    }

    /// The parts it draws, which a sheet styles as `profileroverlay::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        foreach (string part in Parts)
        {
            outParts.Add(part);
        }
    }

    /// Reads the source again (a new frame): what it shows, then a draw.
    public void Refresh()
    {
        Compute();
        Invalidate();
    }

    public override void OnProfileSourceChanged() => Refresh();

    public override void OnProfileFramesChanged() => Refresh();

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Rect panel = PanelIn(ContentBounds);
        if (panel.Width <= (2 * PanelPadding))
        {
            return;
        }

        Color text = PartText("text", new Color(0.94f, 0.95f, 0.97f, 1.0f));
        Color note = PartText("note", new Color(0.66f, 0.69f, 0.74f, 1.0f));
        Color cpu = PartColor("cpu", new Color(0.36f, 0.70f, 1.0f, 1.0f));
        Color gpu = PartColor("gpu", new Color(1.0f, 0.64f, 0.26f, 1.0f));
        VGContext vg = ctx.VG;
        vg.FillRoundedRect(
            panel.ToRectangle(), 6.0f, PartColor("panel", new Color(0.05f, 0.06f, 0.08f, 0.82f)));
        float x = panel.X + PanelPadding;
        float width = panel.Width - (2 * PanelPadding);
        float y = panel.Y + PanelPadding;

        // The graph: the budgets, the area under the CPU line and the line, the GPU's line.
        Rect graph = new Rect(x, y, width, GraphHeight);

        // Laid out at another width since the last refresh.
        PlaceGraph(width);
        vg.FillRect(graph.ToRectangle(), PartColor("plot", new Color(1.0f, 1.0f, 1.0f, 0.05f)));
        foreach (float budget in BudgetsMs)
        {
            if (budget >= m_scaleMs)
            {
                continue;
            }

            float by = graph.Y + YOf(budget);
            vg.DrawLine(
                new Float2(graph.X, by),
                new Float2(graph.X + width, by),
                PartColor("budget", new Color(1.0f, 1.0f, 1.0f, 0.28f)),
                1.0f);
            DrawLabel(
                ctx,
                budget.ToString("F1", CultureInfo.InvariantCulture),
                new Rect(graph.X + 2, by - LineHeight, 60, LineHeight),
                note);
        }

        if (m_cpuPoints.Count >= 2)
        {
            vg.BeginPath();
            vg.MoveTo(new Float2(graph.X + m_cpuPoints[0].X, graph.Y + GraphHeight));
            foreach (Float2 p in m_cpuPoints)
            {
                vg.LineTo(new Float2(graph.X + p.X, graph.Y + p.Y));
            }

            vg.LineTo(new Float2(graph.X + m_cpuPoints[^1].X, graph.Y + GraphHeight));
            vg.ClosePath();
            vg.Fill(new Color(cpu.R, cpu.G, cpu.B, cpu.A * 0.22f));
            StrokeLine(vg, m_cpuPoints, new Float2(graph.X, graph.Y), cpu);
        }

        if (m_gpuPoints.Count >= 2)
        {
            StrokeLine(vg, m_gpuPoints, new Float2(graph.X, graph.Y), gpu);
        }

        DrawLabel(
            ctx,
            m_scaleMs.ToString("F0", CultureInfo.InvariantCulture),
            new Rect(graph.X + width - 62, graph.Y, 60, LineHeight),
            note,
            TextHAlign.Right);
        y += GraphHeight + Gap;

        // The statistics, each line marked in its lane's colour.
        Color[] marks = [cpu, gpu, text];
        for (int i = 0; i < m_statLines.Count; i++)
        {
            vg.FillRect(
                new Rectangle(x, y + 4, 3, LineHeight - 8), marks[System.Math.Min(i, 2)]);
            DrawLabel(
                ctx, m_statLines[i], new Rect(x + 8, y, width - 8, LineHeight), text);
            y += LineHeight;
        }

        y += Gap;

        y = DrawTop(
            ctx,
            "CPU scopes (self), ms a frame",
            m_scopes,
            ScopeRows,
            cpu,
            new Rect(x, y, width, 0),
            text,
            note);
        y = DrawTop(
            ctx,
            "GPU passes, ms a frame",
            m_passes,
            PassRows,
            gpu,
            new Rect(x, y, width, 0),
            text,
            note);

        // The counters, in two columns.
        float column = width / CounterColumns;
        for (int i = 0; i < m_counters.Count; i++)
        {
            float cx = x + ((i % (int)CounterColumns) * column);
            float cy = y + ((i / (int)CounterColumns) * LineHeight);
            DrawLabel(
                ctx, m_counters[i].Name, new Rect(cx, cy, column - 74, LineHeight), note);
            DrawLabel(
                ctx,
                m_counters[i].Value,
                new Rect(cx + column - 72, cy, 68, LineHeight),
                text,
                TextHAlign.Right);
        }
    }

    private static string StatLine(string lane, float newest, TimeStats stats) => string.Create(
        CultureInfo.InvariantCulture,
        $"{lane}  {newest:F2} ms   min {stats.Min:F1}  med {stats.Median:F1}  max {stats.Max:F1}");

    private static void StrokeLine(VGContext vg, List<Float2> points, Float2 origin, Color color)
    {
        vg.BeginPath();
        vg.MoveTo(new Float2(origin.X + points[0].X, origin.Y + points[0].Y));
        for (int i = 1; i < points.Count; i++)
        {
            vg.LineTo(new Float2(origin.X + points[i].X, origin.Y + points[i].Y));
        }

        vg.Stroke(color, 1.5f);
    }

    private Rect PanelIn(Rect box)
    {
        float width = CoreMath.Min(
            PanelWidth, CoreMath.Max(box.Width - (2 * PanelMargin), 0.0f));
        float height = PanelHeight;
        bool right = (m_corner == OverlayCorner.TopRight)
            || (m_corner == OverlayCorner.BottomRight);
        bool bottom = (m_corner == OverlayCorner.BottomRight)
            || (m_corner == OverlayCorner.BottomLeft);
        return new Rect(
            right
                ? box.X + CoreMath.Max(box.Width - PanelMargin - width, 0.0f)
                : box.X + PanelMargin,
            bottom
                ? box.Y + CoreMath.Max(box.Height - PanelMargin - height, 0.0f)
                : box.Y + PanelMargin,
            width,
            height);
    }

    // A part's text colour, or `fallback` where the sheet gives none (not the cascade's: a game's
    // text colour is the game's, not the overlay's).
    private Color PartText(string part, Color fallback)
    {
        PartStyle style = GetPartStyle(part);
        return style.HasColor ? style.TextColor : fallback;
    }

    // What it shows, from the source: the graph's frames and the statistics over the newest
    // GraphFrames, the lists and counters over the newest ListFrames.
    private void Compute()
    {
        IProfileSource? source = Source;
        m_times.Clear();
        m_statLines.Clear();
        m_scopes.Clear();
        m_passes.Clear();
        m_counters.Clear();
        if ((source != null) && source.HasFrames)
        {
            ProfileWindow.CollectFrameTimes(
                source, ProfileWindow.LastFrames(source, GraphFrames), m_times);
            FrameWindowStats stats = ProfileWindow.StatsOf(
                CollectionsMarshal.AsSpan(m_times));
            float newestCpu = 0.0f;
            float newestGpu = 0.0f;

            // Oldest first: the last ones seen are the newest.
            foreach (FrameTime t in m_times)
            {
                newestCpu = t.CpuMs;
                if (t.HasGpu)
                {
                    newestGpu = t.GpuMs;
                }
            }

            float fps = (stats.Cpu.Mean > 0.0f) ? (1000.0f / stats.Cpu.Mean) : 0.0f;
            m_statLines.Add(StatLine("CPU", newestCpu, stats.Cpu));
            m_statLines.Add((stats.Gpu.Count > 0)
                ? StatLine("GPU", newestGpu, stats.Gpu)
                : "GPU  no timings");
            m_statLines.Add(string.Create(
                CultureInfo.InvariantCulture, $"{fps:F0} fps over {stats.Cpu.Count} frames"));

            FrameRange recent = ProfileWindow.LastFrames(source, ListFrames);
            CollectTopRows(source, recent, TopLane.Scopes, ScopeRows, m_scopes);
            CollectTopRows(source, recent, TopLane.GpuPasses, PassRows, m_passes);
            ProfileWindow.CollectCounters(source, recent, m_readings);
            ReadOnlySpan<CounterInfo> infos = source.Counters;
            foreach (CounterReading reading in m_readings)
            {
                if (!reading.Present || (reading.Counter >= (uint)infos.Length))
                {
                    continue;
                }

                CounterInfo info = infos[(int)reading.Counter];

                // What the device did a frame, as its mean (the numbers hold still); what it
                // holds, as the newest.
                m_counters.Add(new CounterRow
                {
                    Name = info.Name,
                    Value = ProfileWindow.FormatCounter(
                        (info.Unit == CounterUnit.Bytes) ? reading.Latest : reading.Mean,
                        info.Unit),
                });
            }
        }

        float highest = 0.0f;
        foreach (FrameTime t in m_times)
        {
            highest = CoreMath.Max(
                highest, CoreMath.Max(t.CpuMs, t.HasGpu ? t.GpuMs : 0.0f));
        }

        m_scaleMs = ScaleFor(highest);
        PlaceGraph(Panel.Width - (2 * PanelPadding));
    }

    // The lines' points for a graph `width` wide: a slot for each of GraphFrames, the newest at
    // the right edge, so a short history grows in from the right rather than stretching.
    private void PlaceGraph(float width)
    {
        m_cpuPoints.Clear();
        m_gpuPoints.Clear();
        if ((m_times.Count == 0) || (width <= 0.0f))
        {
            return;
        }

        float step = width / (GraphFrames - 1);
        ulong newest = m_times[^1].Frame;
        foreach (FrameTime t in m_times)
        {
            float x = width - ((newest - t.Frame) * step);
            m_cpuPoints.Add(new Float2(x, YOf(t.CpuMs)));
            if (t.HasGpu)
            {
                m_gpuPoints.Add(new Float2(x, YOf(t.GpuMs)));
            }
        }
    }

    private float YOf(float ms) =>
        GraphHeight * (1.0f - CoreMath.Min(ms / m_scaleMs, 1.0f));

    private void CollectTopRows(IProfileSource source, FrameRange range, TopLane lane, uint count,
        List<TopRow> outRows)
    {
        ProfileWindow.CollectTop(source, range, lane, count, m_entries);
        float longest = (m_entries.Count == 0) ? 0.0f : m_entries[0].MsPerFrame;
        foreach (TopEntry entry in m_entries)
        {
            outRows.Add(new TopRow
            {
                Name = source.NameOf(entry.Name),
                MsPerFrame = entry.MsPerFrame,
                Bar = (longest > 0.0f) ? (entry.MsPerFrame / longest) : 0.0f,
            });
        }
    }

    // A list's heading and rows, each a bar against the longest; answers the y under it.
    private float DrawTop(DrawContext ctx, string heading, List<TopRow> rows, uint count,
        Color bar, Rect at, Color text, Color note)
    {
        DrawLabel(ctx, heading, new Rect(at.X, at.Y, at.Width, LineHeight), note);
        for (int i = 0; i < rows.Count; i++)
        {
            float y = at.Y + ((i + 1) * LineHeight);
            ctx.VG.FillRect(
                new Rectangle(at.X, y + 2, at.Width * rows[i].Bar, LineHeight - 4),
                new Color(bar.R, bar.G, bar.B, bar.A * 0.35f));
            DrawLabel(
                ctx, rows[i].Name, new Rect(at.X + 4, y, at.Width - 64, LineHeight), text);
            DrawLabel(
                ctx,
                rows[i].MsPerFrame.ToString("F2", CultureInfo.InvariantCulture),
                new Rect(at.X + at.Width - 58, y, 56, LineHeight),
                text,
                TextHAlign.Right);
        }

        return at.Y + ((count + 1) * LineHeight) + Gap;
    }

    /// A row of a top list: a name, its ms a frame, its bar against the longest (0 to 1).
    public sealed class TopRow
    {
        public string Name { get; set; } = string.Empty;

        public float MsPerFrame { get; set; }

        public float Bar { get; set; }
    }

    /// A counter shown: its name and its value, formatted.
    public sealed class CounterRow
    {
        public string Name { get; set; } = string.Empty;

        public string Value { get; set; } = string.Empty;
    }
}
