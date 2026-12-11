using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI;

// The name chosen, apart: its calls, total, mean and longest over the frames chosen (the span's,
// when one is marked) and the lanes it ran in; what it was called from; its children by name with
// their share of it, its own time last; and how long its calls take over every frame the source
// holds, as a histogram whose bars holding the frames chosen's calls are lit. Its longest call in
// the frames chosen is the one a page zooms the timeline to.

[GuiReflect(true)]
public partial class ScopeDetail : ProfilerWidget
{
    public const int Bins = 24;
    public const float LineHeight = 18.0f;
    public const float HistogramHeight = 56.0f;

    private readonly Summary m_summary = new Summary();
    private bool m_dirty = true;

    public ScopeDetail()
    {
        Tag = "scopedetail";
        TabFocusable = false;
    }

    public Summary Describe
    {
        get
        {
            Refresh();
            return m_summary;
        }
    }

    /// The parts it draws, which the sheet styles as `tag::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        outParts.Add("title");
        outParts.Add("heading");
        outParts.Add("note");
        outParts.Add("track");
        outParts.Add("self");
        outParts.Add("plot");
        outParts.Add("bar");
        outParts.Add("lit");
    }

    /// Its longest call in the frames chosen (false: none chosen, or it did not run there).
    public bool LongestCall(out long begin, out long end)
    {
        Summary summary = Describe;
        begin = summary.LongestBegin;
        end = summary.LongestEnd;
        return summary.Any && (summary.LongestEnd > summary.LongestBegin);
    }

    public override void OnProfileSourceChanged() => Dirty();

    public override void OnProfileFramesChanged() => Dirty();

    public override void OnProfileChoiceChanged() => Dirty();

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Summary summary = Describe;
        Rect box = ContentBounds;
        IProfileSource? source = Source;
        Color text = TextColor;
        Color dim = PartTextColor("note");
        Color heading = PartTextColor("heading");
        ctx.PushClip(box);
        float y = box.Y;
        if (!summary.Any || (source == null) || (Focus == null))
        {
            DrawLabel(
                ctx,
                "Choose a scope on the timeline or in the table",
                new Rect(box.X, y, box.Width, LineHeight),
                dim);
            ctx.PopClip();
            return;
        }

        ChosenName chosen = Focus.Name;
        string name = source.NameOf(chosen.Name);
        ulong frequency = source.TickFrequency;

        // The swatch centred on the title's own line, which is taller than the others.
        float titleHeight = LineHeight + 4.0f;
        ctx.VG.FillRoundedRect(
            new Rectangle(box.X, y + (titleHeight * 0.5f) - 5.0f, 10.0f, 10.0f),
            2.0f,
            NameColor(name));
        DrawLabel(
            ctx,
            name,
            new Rect(box.X + 16.0f, y, box.Width - 16.0f, titleHeight),
            PartTextColor("title"));
        y += LineHeight + 6.0f;
        float total = ProfileWindow.TicksToMs(summary.TotalTicks, frequency);
        float mean = (summary.Calls > 0) ? (total / summary.Calls) : 0.0f;
        float max = ProfileWindow.TicksToMs(summary.MaxTicks, frequency);
        string calls = (summary.Calls == 1) ? "call" : "calls";
        DrawLabel(
            ctx,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{summary.Calls} {calls} on {summary.Lanes}   total {total:F2}   mean {mean:F2}   max {max:F2} ms"),
            new Rect(box.X, y, box.Width, LineHeight),
            dim);
        y += LineHeight + 8.0f;

        DrawLabel(ctx, "Called from", new Rect(box.X, y, box.Width, LineHeight), heading);
        y += LineHeight;
        foreach (string caller in summary.Callers)
        {
            DrawLabel(ctx, caller, new Rect(box.X, y, box.Width, LineHeight), dim);
            y += LineHeight;
        }

        y += 8.0f;

        if (summary.Children.Count != 0)
        {
            DrawLabel(ctx, "Children", new Rect(box.X, y, box.Width, LineHeight), heading);
            y += LineHeight;
            Color track = PartColor("track", new Color(0.0f, 0.0f, 0.0f, 0.18f));
            foreach (Child child in summary.Children)
            {
                float share = (summary.TotalTicks > 0)
                    ? ((float)child.Ticks / summary.TotalTicks)
                    : 0.0f;
                Color swatch = child.IsSelf
                    ? PartColor("self", new Color(0.6f, 0.6f, 0.6f, 1.0f))
                    : NameColor(child.Name);
                ctx.VG.FillRoundedRect(
                    new Rectangle(box.X, y + (LineHeight * 0.5f) - 5.0f, 10.0f, 10.0f),
                    2.0f,
                    swatch);
                DrawLabel(
                    ctx,
                    child.Name,
                    new Rect(box.X + 16.0f, y, box.Width * 0.55f, LineHeight),
                    text);
                float childMs = ProfileWindow.TicksToMs(child.Ticks, frequency);
                float percent = share * 100.0f;
                DrawLabel(
                    ctx,
                    string.Create(
                        CultureInfo.InvariantCulture, $"{childMs:F2} ms  {percent:F0}%"),
                    new Rect(box.X, y, box.Width, LineHeight),
                    dim,
                    TextHAlign.End);
                y += LineHeight;
                ctx.VG.FillRoundedRect(
                    new Rectangle(box.X, y, box.Width, 5.0f), 2.5f, track);
                ctx.VG.FillRoundedRect(
                    new Rectangle(box.X, y, CoreMath.Max(box.Width * share, 2.0f), 5.0f),
                    2.5f,
                    swatch);
                y += 8.0f;
            }

            y += 6.0f;
        }

        DrawLabel(
            ctx,
            string.Create(
                CultureInfo.InvariantCulture,
                $"Durations over {summary.HeldFrames} frames ({summary.HeldCalls} calls)"),
            new Rect(box.X, y, box.Width, LineHeight),
            heading);
        y += LineHeight + 2.0f;
        Rect plot = new Rect(box.X, y, box.Width, HistogramHeight);
        ctx.VG.FillRect(plot.ToRectangle(), PartColor("plot", new Color(0.0f, 0.0f, 0.0f, 0.18f)));
        uint most = 1;
        foreach (uint count in summary.BinCounts)
        {
            most = System.Math.Max(most, count);
        }

        Color bar = PartColor("bar", new Color(0.44f, 0.53f, 0.72f, 1.0f));
        Color lit = PartColor("lit", new Color(0.18f, 0.43f, 0.87f, 1.0f));
        float binWidth = plot.Width / Bins;
        for (int b = 0; b < summary.BinCounts.Count; b++)
        {
            if (summary.BinCounts[b] == 0)
            {
                continue;
            }

            float h = 2.0f + ((float)summary.BinCounts[b] / most * (plot.Height - 4.0f));
            ctx.VG.FillRect(
                new Rectangle(
                    plot.X + (b * binWidth) + (binWidth * 0.1f),
                    plot.Bottom - h,
                    binWidth * 0.8f,
                    h),
                summary.Lit[b] ? lit : bar);
        }

        y += HistogramHeight + 2.0f;
        float least = ProfileWindow.TicksToMs(summary.BinLeast, frequency);
        DrawLabel(
            ctx,
            string.Create(CultureInfo.InvariantCulture, $"{least:F2} ms"),
            new Rect(box.X, y, box.Width, LineHeight),
            dim);
        float mostMs = ProfileWindow.TicksToMs(summary.BinMost, frequency);
        DrawLabel(
            ctx,
            string.Create(CultureInfo.InvariantCulture, $"{mostMs:F2} ms"),
            new Rect(box.X, y, box.Width, LineHeight),
            dim,
            TextHAlign.End);
        ctx.PopClip();
    }

    // The group (the lane) a node hangs from.
    private static uint Root(ScopeTree tree, ScopeNode node)
    {
        ScopeNode at = node;
        uint index = (uint)tree.Nodes.IndexOf(node);
        while (at.Parent >= 0)
        {
            index = (uint)at.Parent;
            at = tree.Nodes[(int)index];
        }

        return index;
    }

    private static void AddChildTime(Summary outSummary, string name, uint id, long ticks,
        bool self)
    {
        foreach (Child at in outSummary.Children)
        {
            if ((at.IsSelf == self) && (self || (at.Id == id)))
            {
                at.Ticks += ticks;
                return;
            }
        }

        outSummary.Children.Add(new Child
        {
            Name = name,
            Id = id,
            Ticks = ticks,
            IsSelf = self,
        });
    }

    private void Dirty()
    {
        m_dirty = true;
        Invalidate();
    }

    private void Refresh()
    {
        if (!m_dirty)
        {
            return;
        }

        m_dirty = false;
        Summary outSummary = m_summary;
        outSummary.Clear();
        IProfileSource? source = Source;
        if ((source == null) || (Focus == null) || !Focus.Name.Any)
        {
            return;
        }

        ChosenName chosen = Focus.Name;
        ScopeTree tree = new ScopeTree();
        tree.Build(source, Focus.Frames, Focus.Span);
        List<uint> lanes = [];
        foreach (ScopeNode node in tree.Nodes)
        {
            if (node.Group || (node.Name != chosen.Name) || (node.Gpu != chosen.Gpu)
                || (node.Calls == 0))
            {
                continue;
            }

            outSummary.Any = true;
            outSummary.Calls += node.Calls;
            outSummary.TotalTicks += node.TotalTicks;
            outSummary.MaxTicks = System.Math.Max(outSummary.MaxTicks, node.MaxTicks);

            // The lanes it ran in, each once.
            uint group = Root(tree, node);
            if (!lanes.Contains(group))
            {
                lanes.Add(group);
                if (outSummary.Lanes.Length != 0)
                {
                    outSummary.Lanes += ", ";
                }

                outSummary.Lanes += tree.Nodes[(int)group].GroupName;
            }

            // What called it, each once.
            ScopeNode parent = tree.Nodes[node.Parent];
            string caller = parent.Group
                ? string.Create(
                    CultureInfo.InvariantCulture, $"The top of {parent.GroupName}")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"{source.NameOf(parent.Name)} ({tree.Nodes[(int)group].GroupName})");
            bool known = false;
            foreach (string at in outSummary.Callers)
            {
                known = known || string.Equals(at, caller, StringComparison.Ordinal);
            }

            if (!known)
            {
                outSummary.Callers.Add(caller);
            }

            // Its children by name, and its own time.
            foreach (uint child in node.Children)
            {
                AddChildTime(
                    outSummary,
                    source.NameOf(tree.Nodes[(int)child].Name),
                    tree.Nodes[(int)child].Name,
                    tree.Nodes[(int)child].TotalTicks,
                    false);
            }

            AddChildTime(outSummary, "Self", 0, node.SelfTicks, true);
        }

        if (!outSummary.Any)
        {
            return;
        }

        outSummary.Children.Sort((a, b) => (a.IsSelf != b.IsSelf)
            ? (a.IsSelf ? 1 : -1)
            : b.Ticks.CompareTo(a.Ticks));
        Spread(source, chosen, outSummary);
    }

    // Its calls' durations over every frame held; the frames chosen's calls lit; its longest call
    // in the frames chosen.
    private void Spread(IProfileSource source, ChosenName chosen, Summary outSummary)
    {
        List<Call> calls = [];
        FrameRange frames = (Focus != null) ? Focus.Frames : new FrameRange();
        FrameRange all = ProfileFrames.AllFrames(source);
        long longest = 0;
        if (!all.Empty)
        {
            for (ulong n = all.First; n <= all.Last; n++)
            {
                FrameRecord? frame = source.Frame(n);
                if (frame == null)
                {
                    continue;
                }

                outSummary.HeldFrames++;
                bool inChosen = !frames.Empty && (n >= frames.First) && (n <= frames.Last);

                void Take(long begin, long end)
                {
                    calls.Add(new Call(end - begin, inChosen));
                    if (inChosen && ((end - begin) > longest))
                    {
                        longest = end - begin;
                        outSummary.LongestBegin = begin;
                        outSummary.LongestEnd = end;
                    }
                }

                if (chosen.Gpu)
                {
                    foreach (GpuPassEvent pass in frame.Gpu)
                    {
                        if (pass.Name == chosen.Name)
                        {
                            Take(pass.BeginTick, pass.EndTick);
                        }
                    }
                }
                else
                {
                    foreach (ThreadFrame thread in frame.Threads)
                    {
                        foreach (ScopeEvent scopeEvent in thread.Scopes)
                        {
                            if (scopeEvent.Name == chosen.Name)
                            {
                                Take(scopeEvent.BeginTick, scopeEvent.EndTick);
                            }
                        }
                    }
                }
            }
        }

        for (int b = 0; b < Bins; b++)
        {
            outSummary.BinCounts.Add(0);
            outSummary.Lit.Add(false);
        }

        outSummary.HeldCalls = (ulong)calls.Count;
        if (calls.Count == 0)
        {
            return;
        }

        outSummary.BinLeast = calls[0].Ticks;
        outSummary.BinMost = calls[0].Ticks;
        foreach (Call call in calls)
        {
            outSummary.BinLeast = System.Math.Min(outSummary.BinLeast, call.Ticks);
            outSummary.BinMost = System.Math.Max(outSummary.BinMost, call.Ticks);
        }

        double width = System.Math.Max(outSummary.BinMost - outSummary.BinLeast, 1);
        foreach (Call call in calls)
        {
            int bin = System.Math.Min(
                (int)((call.Ticks - outSummary.BinLeast) / width * Bins), Bins - 1);
            outSummary.BinCounts[bin]++;
            if (call.InChosen)
            {
                outSummary.Lit[bin] = true;
            }
        }
    }

    /// One of the name's children by name, or its own time.
    public sealed class Child
    {
        public string Name { get; set; } = string.Empty;

        public uint Id { get; set; }

        public long Ticks { get; set; }

        /// Its own time, not a child's.
        public bool IsSelf { get; set; }
    }

    /// What it says about the name chosen.
    public sealed class Summary
    {
        public bool Any { get; set; }

        public ulong Calls { get; set; }

        public long TotalTicks { get; set; }

        public long MaxTicks { get; set; }

        /// The lanes it ran in, by name.
        public string Lanes { get; set; } = string.Empty;

        /// What it was called from: "Physics.Step (Main)".
        public List<string> Callers { get; } = [];

        /// By their time, the longest first; its own time last.
        public List<Child> Children { get; } = [];

        /// Bins: its calls' durations over every frame held. (The Beef called this `Bins`, which
        /// the count takes here.)
        public List<uint> BinCounts { get; } = [];

        /// Bins: where a call of the frames chosen falls.
        public List<bool> Lit { get; } = [];

        public long BinLeast { get; set; }

        public long BinMost { get; set; }

        public ulong HeldCalls { get; set; }

        public uint HeldFrames { get; set; }

        /// Its longest call in the frames chosen.
        public long LongestBegin { get; set; }

        public long LongestEnd { get; set; }

        public void Clear()
        {
            Any = false;
            Calls = 0;
            TotalTicks = 0;
            MaxTicks = 0;
            Lanes = string.Empty;
            Callers.Clear();
            Children.Clear();
            BinCounts.Clear();
            Lit.Clear();
            BinLeast = 0;
            BinMost = 0;
            HeldCalls = 0;
            HeldFrames = 0;
            LongestBegin = 0;
            LongestEnd = 0;
        }
    }

    private readonly struct Call
    {
        public Call(long ticks, bool inChosen)
        {
            Ticks = ticks;
            InChosen = inChosen;
        }

        public long Ticks { get; }

        public bool InChosen { get; }
    }
}
