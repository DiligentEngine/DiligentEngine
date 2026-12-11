using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI;

// The frames chosen's scopes as a table: by default the call tree, each thread a group and the
// GPU's passes one, a scope under the one it ran in (the frames merged: a scope's every run in the
// same place is one row); sorted by any other heading, a flat list of names, the longest first
// (again: the other way). Columns: calls, total and self time (its children's taken out), the mean
// and the longest call, and its share of the frames' time. Over a span marked on the timeline, the
// span's: scopes cut to it.
//
// Mouse first: a click on a row chooses its name (the page's other views told), a click on a row's
// arrow folds or opens it, a click on a heading sorts by it, the wheel scrolls the rows. A filter
// shows the names holding its text (and in the tree, the rows they hang from).

/// A table's column, its heading's order.
public enum ScopeColumn : byte
{
    /// The call tree; the others sort a flat list.
    Name,
    Calls,
    Total,
    Self,
    Mean,
    Max,
    Share,
}

/// A row of the call tree: a thread's group, or a scope in the place it ran.
public sealed class ScopeNode
{
    public uint Name { get; set; }

    public bool Gpu { get; set; }

    /// A thread's (or the GPU's) group: a name, no numbers.
    public bool Group { get; set; }

    public string GroupName { get; set; } = string.Empty;

    public uint Thread { get; set; }

    public int Parent { get; set; } = -1;

    /// 0 for a group.
    public uint Depth { get; set; }

    public ulong Calls { get; set; }

    public long TotalTicks { get; set; }

    public long SelfTicks { get; set; }

    public long MaxTicks { get; set; }

    /// Its place, kept across rebuilds: the fold remembers it by this.
    public ulong Key { get; set; }

    public List<uint> Children { get; } = [];
}

/// What the call tree is built from: the frames chosen and the span marked, if any.
public sealed class ScopeTree
{
    /// Groups first in their order, then scopes as met.
    public List<ScopeNode> Nodes { get; } = [];

    /// The groups.
    public List<uint> Roots { get; } = [];

    /// The frames' (or the span's) length, for a scope's share.
    public long FrameTicks { get; set; }

    public void Clear()
    {
        Nodes.Clear();
        Roots.Clear();
        FrameTicks = 0;
    }

    /// Builds it from `source` over `frames`, the scopes cut to `span` when it is marked.
    public void Build(IProfileSource source, FrameRange frames, MarkedSpan span)
    {
        ArgumentNullException.ThrowIfNull(source);

        Clear();
        if (frames.Empty)
        {
            return;
        }

        List<int> order = [];
        List<uint> stack = [];
        List<ScopeEvent> passes = [];
        for (ulong n = frames.First; n <= frames.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            FrameTicks += Cut(frame.BeginTick, frame.EndTick, span);
            foreach (ThreadFrame thread in frame.Threads)
            {
                if (thread.Scopes.Count == 0)
                {
                    continue;
                }

                uint group = GroupOf(thread.Thread, false, source);
                AddRuns(thread.Scopes, group, false, span, order, stack);
            }

            if (frame.Gpu.Count != 0)
            {
                uint group = GroupOf(uint.MaxValue, true, source);
                passes.Clear();
                foreach (GpuPassEvent pass in frame.Gpu)
                {
                    passes.Add(
                        new ScopeEvent(pass.Name, pass.Depth, pass.BeginTick, pass.EndTick));
                }

                AddRuns(passes, group, true, span, order, stack);
            }
        }

        // Self: a node's total less its children's.
        foreach (ScopeNode node in Nodes)
        {
            long children = 0;
            foreach (uint child in node.Children)
            {
                children += Nodes[(int)child].TotalTicks;
            }

            node.SelfTicks = node.TotalTicks - System.Math.Min(children, node.TotalTicks);
        }

        // The GPU's group last; the threads' in their order.
        Roots.Sort((a, b) =>
        {
            ScopeNode x = Nodes[(int)a];
            ScopeNode y = Nodes[(int)b];
            if (x.Gpu != y.Gpu)
            {
                return x.Gpu ? 1 : -1;
            }

            return x.Thread.CompareTo(y.Thread);
        });
    }

    private static long Cut(long begin, long end, MarkedSpan span)
    {
        if (!span.Any)
        {
            return end - begin;
        }

        long from = System.Math.Max(begin, span.BeginTick);
        long to = System.Math.Min(end, span.EndTick);
        return (to > from) ? (to - from) : 0;
    }

    private static ulong Mix(ulong a, ulong b)
    {
        ulong h = a ^ (b + 0x9E3779B97F4A7C15UL + (a << 6) + (a >> 2));
        h ^= h >> 31;
        h *= 0xBF58476D1CE4E5B9UL;
        return h ^ (h >> 29);
    }

    private uint GroupOf(uint thread, bool gpu, IProfileSource source)
    {
        foreach (uint root in Roots)
        {
            if ((Nodes[(int)root].Gpu == gpu) && (Nodes[(int)root].Thread == thread))
            {
                return root;
            }
        }

        ScopeNode group = new ScopeNode
        {
            Group = true,
            Gpu = gpu,
            Thread = thread,
            Key = Mix(0x9E3779B97F4A7C15UL, gpu ? 0xFFFFFFFFUL : (thread + 1UL)),
        };

        if (gpu)
        {
            group.GroupName = "GPU";
        }
        else
        {
            foreach (ThreadInfo info in source.Threads)
            {
                if (info.Index == thread)
                {
                    group.GroupName = info.Name;
                }
            }

            if (group.GroupName.Length == 0)
            {
                group.GroupName = string.Create(
                    CultureInfo.InvariantCulture, $"Thread {thread}");
            }
        }

        Nodes.Add(group);
        Roots.Add((uint)(Nodes.Count - 1));
        return (uint)(Nodes.Count - 1);
    }

    // A thread's runs of one frame into the tree: in order of their start (the outer first), each
    // under the run it lies in.
    private void AddRuns(List<ScopeEvent> runs, uint group, bool gpu, MarkedSpan span,
        List<int> order, List<uint> stack)
    {
        order.Clear();
        for (int i = 0; i < runs.Count; i++)
        {
            order.Add(i);
        }

        order.Sort((a, b) => (runs[a].BeginTick != runs[b].BeginTick)
            ? runs[a].BeginTick.CompareTo(runs[b].BeginTick)
            : runs[a].Depth.CompareTo(runs[b].Depth));

        // The open runs' nodes, by depth.
        stack.Clear();
        List<uint> depths = [];
        foreach (int i in order)
        {
            ScopeEvent run = runs[i];
            while ((depths.Count != 0) && (depths[^1] >= (run.Depth + 1)))
            {
                depths.RemoveAt(depths.Count - 1);
                stack.RemoveAt(stack.Count - 1);
            }

            uint parent = (stack.Count == 0) ? group : stack[^1];
            uint node = Child(parent, run.Name, gpu);
            long ticks = Cut(run.BeginTick, run.EndTick, span);
            if ((ticks > 0) || !span.Any)
            {
                ScopeNode at = Nodes[(int)node];
                at.Calls++;
                at.TotalTicks += ticks;
                at.MaxTicks = System.Math.Max(at.MaxTicks, ticks);
            }

            stack.Add(node);
            depths.Add(run.Depth + 1);
        }
    }

    private uint Child(uint parent, uint name, bool gpu)
    {
        foreach (uint child in Nodes[(int)parent].Children)
        {
            if (Nodes[(int)child].Name == name)
            {
                return child;
            }
        }

        ScopeNode node = new ScopeNode
        {
            Name = name,
            Gpu = gpu,
            Parent = (int)parent,
            Thread = Nodes[(int)parent].Thread,
            Depth = Nodes[(int)parent].Depth + 1,
            Key = Mix(Nodes[(int)parent].Key, name + 1UL),
        };

        Nodes.Add(node);
        uint at = (uint)(Nodes.Count - 1);
        Nodes[(int)parent].Children.Add(at);
        return at;
    }
}

[GuiReflect(true)]
public partial class ScopeTable : ProfilerWidget
{
    public const float RowHeight = 22.0f;
    public const float HeadingHeight = 24.0f;
    public const float NumberWidth = 72.0f;
    public const float Indent = 16.0f;
    public const float ArrowWidth = 16.0f;

    /// Tree rows open to this depth until folded.
    public const uint OpenDepth = 3;
    public const int ColumnCount = 7;

    private static readonly string[] Headings =
        ["Name", "Calls", "Total ms", "Self ms", "Mean", "Max", "Frame"];

    private ScopeColumn m_sort = ScopeColumn.Name;
    private bool m_descending = true;
    private string m_filter = string.Empty;

    // Nodes folded or opened against their default, by their place.
    private readonly List<ulong> m_toggled = [];
    private float m_scroll;
    private int m_hovered = -1;

    private readonly ScopeTree m_tree = new ScopeTree();
    private readonly List<Row> m_rows = [];
    private MarkedSpan m_builtSpan;
    private bool m_treeDirty = true;
    private bool m_rowsDirty = true;

    public ScopeTable()
    {
        Tag = "scopetable";
        TabFocusable = false;
    }

    // === What it shows ===

    public ScopeColumn SortColumn => m_sort;

    public bool SortsDescending => m_descending;

    public string Filter => m_filter;

    // === The model (the draw and the tests read it) ===

    public ScopeTree Tree
    {
        get
        {
            Refresh();
            return m_tree;
        }
    }

    public IReadOnlyList<Row> Rows
    {
        get
        {
            Refresh();
            return m_rows;
        }
    }

    /// The parts it draws, which the sheet styles as `tag::part`.
    public override void CollectStyleParts(List<string> outParts)
    {
        base.CollectStyleParts(outParts);
        outParts.Add("heading");
        outParts.Add("sorted");
        outParts.Add("separator");
        outParts.Add("group");
        outParts.Add("fold");
        outParts.Add("chosen");
        outParts.Add("hover");
    }

    /// Sorts by `column` (Name: the tree), longest first unless `descending` is false.
    public void SortBy(ScopeColumn column, bool descending = true)
    {
        m_sort = column;
        m_descending = descending;
        m_scroll = 0.0f;
        m_rowsDirty = true;
        Invalidate();
    }

    /// Shows only the names holding `text` (any case); empty: all.
    public void SetFilter(ReadOnlySpan<char> text)
    {
        m_filter = text.ToString();
        m_scroll = 0.0f;
        m_rowsDirty = true;
        Invalidate();
    }

    /// Folds or opens a tree row (by its place).
    public void SetOpen(Row row, bool open)
    {
        if (row.Node < 0)
        {
            return;
        }

        ScopeNode node = Tree.Nodes[row.Node];
        bool byDefault = node.Group || (node.Depth < OpenDepth);
        _ = m_toggled.Remove(node.Key);
        if (open != byDefault)
        {
            m_toggled.Add(node.Key);
        }

        m_rowsDirty = true;
        Invalidate();
    }

    /// The row at a point's y (its own space), or -1.
    public int RowAt(float y)
    {
        Rect box = ContentBounds;
        float at = y - box.Y - HeadingHeight + m_scroll;
        if ((y < (box.Y + HeadingHeight)) || (at < 0.0f))
        {
            return -1;
        }

        int row = (int)(at / RowHeight);
        return (row < Rows.Count) ? row : -1;
    }

    /// The heading at a point's x (its own space).
    public ScopeColumn ColumnAt(float x)
    {
        Rect box = ContentBounds;
        float fromEnd = box.Right - x;
        if ((fromEnd < 0.0f) || (fromEnd >= (NumberWidth * (ColumnCount - 1))))
        {
            return ScopeColumn.Name;
        }

        return (ScopeColumn)(ColumnCount - 1 - (int)(fromEnd / NumberWidth));
    }

    /// A row's value in a column (ms, or calls), as the table writes it.
    public string CellText(Row row, ScopeColumn column)
    {
        IProfileSource? source = Source;
        if (row.Group || (source == null))
        {
            return string.Empty;
        }

        ulong frequency = source.TickFrequency;
        switch (column)
        {
            case ScopeColumn.Name:
                return row.Label;
            case ScopeColumn.Calls:
                return row.Calls.ToString(CultureInfo.InvariantCulture);
            case ScopeColumn.Total:
                return ProfileWindow.TicksToMs(row.TotalTicks, frequency)
                    .ToString("F2", CultureInfo.InvariantCulture);
            case ScopeColumn.Self:
                return ProfileWindow.TicksToMs(row.SelfTicks, frequency)
                    .ToString("F2", CultureInfo.InvariantCulture);
            case ScopeColumn.Mean:
                return ((row.Calls > 0)
                        ? (ProfileWindow.TicksToMs(row.TotalTicks, frequency) / row.Calls)
                        : 0.0f)
                    .ToString("F2", CultureInfo.InvariantCulture);
            case ScopeColumn.Max:
                return ProfileWindow.TicksToMs(row.MaxTicks, frequency)
                    .ToString("F2", CultureInfo.InvariantCulture);
            case ScopeColumn.Share:
                return ((m_tree.FrameTicks > 0)
                        ? (100.0 * row.TotalTicks / m_tree.FrameTicks)
                        : 0.0)
                    .ToString("F1", CultureInfo.InvariantCulture) + "%";
            default:
                return string.Empty;
        }
    }

    public override void OnProfileSourceChanged() => Dirty();

    public override void OnProfileFramesChanged() => Dirty();

    public override void OnProfileChoiceChanged()
    {
        // The span cuts the scopes; the name only lights its rows.
        MarkedSpan span = (Focus != null) ? Focus.Span : default;
        if (!span.Equals(m_builtSpan))
        {
            Dirty();
        }

        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Refresh();
        Rect box = ContentBounds;
        Color text = TextColor;
        Color dim = PartTextColor("group");
        Color heading = PartTextColor("heading");
        Color separator = PartColor("separator", new Color(0.5f, 0.5f, 0.5f, 0.3f));
        IProfileSource? source = Source;

        // The headings.
        ctx.VG.FillRect(
            new Rectangle(box.X, box.Y, box.Width, HeadingHeight),
            PartColor("heading", new Color(0.0f, 0.0f, 0.0f, 0.12f)));
        for (int c = 0; c < ColumnCount; c++)
        {
            ScopeColumn column = (ScopeColumn)c;
            Rect cell = CellBounds(column, box.Y, HeadingHeight);
            Color color = (column == m_sort) ? PartTextColor("sorted") : heading;
            string label = Headings[c];
            if ((column == m_sort) && (column != ScopeColumn.Name))
            {
                label += m_descending ? " ▾" : " ▴";
            }

            DrawLabel(
                ctx,
                label,
                cell,
                color,
                (column == ScopeColumn.Name) ? TextHAlign.Start : TextHAlign.End);
        }

        ctx.VG.FillRect(
            new Rectangle(box.X, box.Y + HeadingHeight - 1.0f, box.Width, 1.0f), separator);

        // The rows.
        ctx.PushClip(new Rect(
            box.X,
            box.Y + HeadingHeight,
            box.Width,
            CoreMath.Max(box.Height - HeadingHeight, 0.0f)));
        ChosenName chosen = (Focus != null) ? Focus.Name : default;
        Color fold = PartColor("fold", dim);
        for (int i = (int)(m_scroll / RowHeight); i < m_rows.Count; i++)
        {
            float y = box.Y + HeadingHeight + (i * RowHeight) - m_scroll;
            if (y > box.Bottom)
            {
                break;
            }

            Row row = m_rows[i];
            Rect line = new Rect(box.X, y, box.Width, RowHeight);
            if (!row.Group && chosen.Is(row.Name, row.Gpu))
            {
                ctx.VG.FillRect(
                    line.ToRectangle(),
                    PartColor("chosen", new Color(0.18f, 0.43f, 0.87f, 0.35f)));
            }
            else if (i == m_hovered)
            {
                ctx.VG.FillRect(
                    line.ToRectangle(),
                    PartColor("hover", new Color(1.0f, 1.0f, 1.0f, 0.05f)));
            }

            float x = box.X + 6.0f + (row.Depth * Indent);
            if (row.HasChildren)
            {
                DrawArrow(
                    ctx,
                    new Float2(x + (ArrowWidth * 0.5f), y + (RowHeight * 0.5f)),
                    !row.Open,
                    fold);
            }

            x += ArrowWidth;
            if (!row.Group && (source != null))
            {
                ctx.VG.FillRoundedRect(
                    new Rectangle(x, y + (RowHeight * 0.5f) - 5.0f, 10.0f, 10.0f),
                    2.0f,
                    NameColor(source.NameOf(row.Name)));
                x += 14.0f;
            }

            Rect name = CellBounds(ScopeColumn.Name, y, RowHeight);
            DrawLabel(
                ctx,
                row.Label,
                new Rect(x, y, CoreMath.Max(name.Right - x, 0.0f), RowHeight),
                row.Group ? dim : text);
            for (int c = 1; c < ColumnCount; c++)
            {
                ScopeColumn column = (ScopeColumn)c;
                DrawLabel(
                    ctx,
                    CellText(row, column),
                    CellBounds(column, y, RowHeight),
                    text,
                    TextHAlign.End);
            }
        }

        ctx.PopClip();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        Float2 at = Local(e.Position);
        Rect box = ContentBounds;
        if (at.Y < (box.Y + HeadingHeight))
        {
            ScopeColumn column = ColumnAt(at.X);
            SortBy(column, (column != m_sort) || !m_descending);
            return;
        }

        int index = RowAt(at.Y);
        if (index < 0)
        {
            Focus?.ClearName();
            return;
        }

        Row row = m_rows[index];
        float arrowX = box.X + 6.0f + (row.Depth * Indent);
        if (row.HasChildren && (at.X >= arrowX) && (at.X < (arrowX + ArrowWidth)))
        {
            SetOpen(row, !row.Open);
            return;
        }

        if (row.Group)
        {
            SetOpen(row, !row.Open);
            return;
        }

        Focus?.ChooseName(row.Name, row.Gpu);
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        int hovered = RowAt(Local(e.Position).Y);
        if (hovered != m_hovered)
        {
            m_hovered = hovered;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(MouseEvent e)
    {
        base.OnMouseLeave(e);
        m_hovered = -1;
        Invalidate();
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;
        Rect box = ContentBounds;
        float most = CoreMath.Max(
            (Rows.Count * RowHeight) - (box.Height - HeadingHeight), 0.0f);
        m_scroll = CoreMath.Clamp(m_scroll - (e.Delta.Y * RowHeight * 3.0f), 0.0f, most);
        Invalidate();
    }

    private static double Value(Row row, ScopeColumn column) => column switch
    {
        ScopeColumn.Calls => row.Calls,
        ScopeColumn.Self => row.SelfTicks,
        ScopeColumn.Mean => (row.Calls > 0) ? ((double)row.TotalTicks / row.Calls) : 0.0,
        ScopeColumn.Max => row.MaxTicks,
        _ => row.TotalTicks,
    };

    // A row's arrow: down when open, toward the name when folded.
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

    private void Dirty()
    {
        m_treeDirty = true;
        m_rowsDirty = true;
        Invalidate();
    }

    // A column's cell on a line at `y`: the numbers right to left from the end, the name the rest.
    private Rect CellBounds(ScopeColumn column, float y, float height)
    {
        Rect box = ContentBounds;
        float numbers = NumberWidth * (ColumnCount - 1);
        if (column == ScopeColumn.Name)
        {
            return new Rect(
                box.X + 6.0f, y, CoreMath.Max(box.Width - numbers - 12.0f, 0.0f), height);
        }

        int fromEnd = ColumnCount - 1 - (int)column;
        return new Rect(
            box.Right - ((fromEnd + 1) * NumberWidth), y, NumberWidth - 8.0f, height);
    }

    private void Refresh()
    {
        IProfileSource? source = Source;
        if (m_treeDirty)
        {
            m_treeDirty = false;
            m_rowsDirty = true;
            m_builtSpan = (Focus != null) ? Focus.Span : default;
            if ((source != null) && (Focus != null))
            {
                m_tree.Build(source, Focus.Frames, m_builtSpan);
            }
            else
            {
                m_tree.Clear();
            }
        }

        if (!m_rowsDirty)
        {
            return;
        }

        m_rowsDirty = false;
        m_rows.Clear();
        if (source == null)
        {
            return;
        }

        if (m_sort == ScopeColumn.Name)
        {
            foreach (uint root in m_tree.Roots)
            {
                AddTreeRows(root, source);
            }

            return;
        }

        AddFlatRows(source);
    }

    private bool Matches(string name) => (m_filter.Length == 0)
        || name.Contains(m_filter, StringComparison.OrdinalIgnoreCase);

    // Whether a node, or one under it, holds the filter's text.
    private bool Shows(uint index, IProfileSource source)
    {
        ScopeNode node = m_tree.Nodes[(int)index];

        // A node with no call ran only outside the span: shown for its children.
        if (!node.Group && (node.Calls > 0) && Matches(source.NameOf(node.Name)))
        {
            return true;
        }

        foreach (uint child in node.Children)
        {
            if (Shows(child, source))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsOpen(ScopeNode node)
    {
        bool open = node.Group || (node.Depth < OpenDepth);
        foreach (ulong key in m_toggled)
        {
            if (key == node.Key)
            {
                open = !open;
            }
        }

        // A filter opens what it shows.
        return open || (m_filter.Length != 0);
    }

    private void AddTreeRows(uint index, IProfileSource source)
    {
        ScopeNode node = m_tree.Nodes[(int)index];
        if (!Shows(index, source))
        {
            return;
        }

        Row row = new Row
        {
            Node = (int)index,
            Name = node.Name,
            Gpu = node.Gpu,
            Group = node.Group,
            Label = node.Group ? node.GroupName : source.NameOf(node.Name),
            Depth = node.Depth,
            HasChildren = node.Children.Count != 0,
            Open = IsOpen(node),
            Calls = node.Calls,
            TotalTicks = node.TotalTicks,
            SelfTicks = node.SelfTicks,
            MaxTicks = node.MaxTicks,
        };

        m_rows.Add(row);
        if (!row.Open)
        {
            return;
        }

        // Children by their total, the longest first.
        List<uint> children = [.. node.Children];
        children.Sort((a, b) =>
            m_tree.Nodes[(int)b].TotalTicks.CompareTo(m_tree.Nodes[(int)a].TotalTicks));
        foreach (uint child in children)
        {
            AddTreeRows(child, source);
        }
    }

    private void AddFlatRows(IProfileSource source)
    {
        foreach (ScopeNode node in m_tree.Nodes)
        {
            if (node.Group || (node.Calls == 0) || !Matches(source.NameOf(node.Name)))
            {
                continue;
            }

            int found = -1;
            for (int i = 0; i < m_rows.Count; i++)
            {
                if ((m_rows[i].Name == node.Name) && (m_rows[i].Gpu == node.Gpu))
                {
                    found = i;
                }
            }

            if (found < 0)
            {
                m_rows.Add(new Row
                {
                    Name = node.Name,
                    Gpu = node.Gpu,
                    Label = source.NameOf(node.Name),
                });

                found = m_rows.Count - 1;
            }

            // The Beef took the address of the element and added into it; a C# list hands back a
            // copy, so the row is read, added into and written back.
            Row row = m_rows[found];
            row.Calls += node.Calls;
            row.TotalTicks += node.TotalTicks;
            row.SelfTicks += node.SelfTicks;
            row.MaxTicks = System.Math.Max(row.MaxTicks, node.MaxTicks);
            m_rows[found] = row;
        }

        ScopeColumn column = m_sort;
        bool descending = m_descending;
        m_rows.Sort((a, b) =>
        {
            double x = Value(a, column);
            double y = Value(b, column);
            if (x != y)
            {
                return descending ? y.CompareTo(x) : x.CompareTo(y);
            }

            return string.Compare(a.Label, b.Label, StringComparison.Ordinal);
        });
    }

    /// A row shown: a tree node, or in the flat list a name's totals. Its label is the source's
    /// name or the tree's group name: good until the table rebuilds.
    public struct Row
    {
        /// The tree's node (the tree), or -1 (the flat list).
        public int Node;
        public uint Name;
        public bool Gpu;
        public bool Group;
        public string Label;
        public uint Depth;
        public bool HasChildren;
        public bool Open;
        public ulong Calls;
        public long TotalTicks;
        public long SelfTicks;
        public long MaxTicks;

        public Row()
        {
            Node = -1;
            Label = string.Empty;
        }
    }
}
