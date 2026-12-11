using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// Grid: explicit and implicit tracks of lengths, percentages, auto and fr, with items placed by
// line or flowed into the first free cells, and spans.
//
// PLACEMENT RUNS ALONG ONE AXIS AND ACROSS THE OTHER, and the whole of PlaceGridItems is written
// in those terms rather than in rows and columns: `a` is along the flow, `b` across it, and which
// is which depends on grid-auto-flow. That is what lets one body place both flows. The occupancy
// grid grows along the flow on demand, since the cross axis is bounded by the track count but the
// flow axis is not.
//
// AN EXPLICIT LINE PAST THE EXPLICIT TRACKS WIDENS THEM, and the Beef's comment says why it must:
// without it no free place is ever found, because the search would look for room on an axis that
// stops short of where the item says it goes.
//
// TRACK SIZING IS THREE PASSES, in this order and not another: fixed and percentage tracks take
// their length, content-sized tracks take their single-span items' largest size, then fr tracks
// share what is left. Only after all that do items SPANNING several tracks widen the
// content-sized ones among them, because what is left to widen depends on everything before.
//
// A TRACK IS CONTENT-SIZED when it is an fr track on an axis with no limit, or when its minimum
// and maximum are not one and the same length. That second case is the subtle one: `100px` is
// fixed, `minmax(100px, 1fr)` is not.
//
// ROW SIZING IS GIVEN THE COLUMN WIDTHS, not an unbounded width, which is why the two SizeTracks
// calls differ: an item's height depends on how wide its area turned out, since text wraps.

internal static partial class LayoutImplDetail
{
    /// Places items on the grid: those with both lines where they say, the rest flowed into the
    /// first cells free, row by row or column by column. Gives the track counts.
    public static void PlaceGridItems(LayoutStyle s, List<GridTrack> templateColumns,
        GridItem[] items, out int columns, out int rows)
    {
        bool byRow = s.AutoFlow == GridAutoFlow.Row;
        int columnCount = Math.Max(1, templateColumns.Count);
        int rowCount = Math.Max(0, s.Rows.Count);

        // Explicit lines widen their axis, and a span widens the flow's cross axis. A row line
        // past the explicit rows has to widen them too, or no free place is ever found.
        foreach (GridItem item in items)
        {
            if (item.Column > 0)
            {
                columnCount = Math.Max(columnCount, item.Column + item.ColumnSpan - 1);
            }

            if (item.Row > 0)
            {
                rowCount = Math.Max(rowCount, item.Row + item.RowSpan - 1);
            }

            if (byRow)
            {
                columnCount = Math.Max(columnCount, item.ColumnSpan);
            }
            else
            {
                rowCount = Math.Max(rowCount, item.RowSpan);
            }
        }

        GridOccupancy taken = new GridOccupancy(byRow ? columnCount : Math.Max(1, rowCount));

        int cursorA = 0;
        int cursorB = 0;
        for (int k = 0; k < items.Length; k++)
        {
            // Along the flow, and across it.
            int a = byRow ? items[k].Row : items[k].Column;
            int b = byRow ? items[k].Column : items[k].Row;
            int spanA = byRow ? items[k].RowSpan : items[k].ColumnSpan;
            int spanB = Math.Min(byRow ? items[k].ColumnSpan : items[k].RowSpan, taken.Across);

            if ((a > 0) && (b > 0))
            {
                a--;
                b--;
                taken.Take(a, b, spanA, spanB);
            }
            else if (b > 0)
            {
                // Its cross line given: the first free place along it.
                b--;
                int at = 0;
                while (!taken.Fits(at, b, spanA, spanB))
                {
                    at++;
                }

                a = at;
                taken.Take(a, b, spanA, spanB);
            }
            else if (a > 0)
            {
                // Its line along the flow given: the first free cell in it.
                a--;
                int at = 0;
                while ((at < taken.Across) && !taken.Fits(a, at, spanA, spanB))
                {
                    at++;
                }

                b = Math.Min(at, taken.Across - spanB);
                taken.Take(a, b, spanA, spanB);
            }
            else
            {
                while (!taken.Fits(cursorA, cursorB, spanA, spanB))
                {
                    if (++cursorB + spanB > taken.Across)
                    {
                        cursorB = 0;
                        cursorA++;
                    }
                }

                a = cursorA;
                b = cursorB;
                taken.Take(a, b, spanA, spanB);
                cursorB += spanB;
            }

            if (byRow)
            {
                items[k].Row = a;
                items[k].Column = b;
            }
            else
            {
                items[k].Column = a;
                items[k].Row = b;
            }
        }

        if (byRow)
        {
            rowCount = Math.Max(rowCount, taken.Along);
        }
        else
        {
            columnCount = Math.Max(columnCount, taken.Along);
        }

        columns = columnCount;
        rows = rowCount;
    }

    /// Sizes one axis's tracks into `outSizes`: fixed and percentage tracks at their length, auto
    /// tracks at their single-span items' largest size, fr tracks sharing what is left, or at
    /// their content when the axis has no limit. Items spanning auto tracks widen them to fit.
    public static void SizeTracks(List<GridTrack> explicitTracks, GridTrack implicitTrack,
        int count, float available, float gap, GridItem[] items, bool columns,
        GridContentMeasure contentOf, List<float> outSizes)
    {
        List<GridTrack> tracks = [];
        for (int i = 0; i < count; i++)
        {
            tracks.Add((i < explicitTracks.Count) ? explicitTracks[i] : implicitTrack);
        }

        float baseLength = BaseOf(available);
        float fixedTotal = gap * ((count > 0) ? count - 1 : 0);
        float frTotal = 0.0f;
        foreach (GridTrack t in tracks)
        {
            float size = 0.0f;
            if (t.Fr <= 0.0f)
            {
                float? lo = t.Min.Resolve(baseLength);
                float? hi = t.Max.Resolve(baseLength);
                size = (lo.HasValue && hi.HasValue && (lo.Value == hi.Value))
                    ? lo.Value
                    : (lo ?? 0.0f);
            }

            outSizes.Add(size);
        }

        // Content-sized tracks from their single-span items.
        foreach (GridItem item in items)
        {
            if ((columns ? item.ColumnSpan : item.RowSpan) != 1)
            {
                continue;
            }

            int i = columns ? item.Column : item.Row;
            if ((i < outSizes.Count) && ContentSized(tracks[i], available, baseLength))
            {
                outSizes[i] = Math.Max(outSizes[i], contentOf(item));
            }
        }

        for (int i = 0; i < tracks.Count; i++)
        {
            if ((tracks[i].Fr > 0.0f) && !LayoutConstraints.IsUnbounded(available))
            {
                frTotal += tracks[i].Fr;
            }
            else
            {
                fixedTotal += outSizes[i];
            }
        }

        if (frTotal > 0.0f)
        {
            float free = Math.Max(0.0f, available - fixedTotal);
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i].Fr > 0.0f)
                {
                    float? lo = tracks[i].Min.Resolve(baseLength);
                    outSizes[i] = Math.Max(lo ?? 0.0f, free * tracks[i].Fr / frTotal);
                }
            }
        }

        // Items spanning several tracks widen the content-sized ones among them to fit.
        foreach (GridItem item in items)
        {
            int span = columns ? item.ColumnSpan : item.RowSpan;
            if (span <= 1)
            {
                continue;
            }

            int first = columns ? item.Column : item.Row;
            int last = Math.Min(outSizes.Count, first + span);
            float have = gap * (last - first - 1);
            int flexible = 0;
            for (int i = first; i < last; i++)
            {
                have += outSizes[i];
                flexible += ContentSized(tracks[i], available, baseLength) ? 1 : 0;
            }

            float need = contentOf(item) - have;
            if ((need > 0.0f) && (flexible > 0))
            {
                for (int i = first; i < last; i++)
                {
                    if (ContentSized(tracks[i], available, baseLength))
                    {
                        outSizes[i] += need / flexible;
                    }
                }
            }
        }
    }

    /// The column tracks with a `repeat(auto-fill, ...)` repeated as often as `available` holds
    /// them, as CSS counts: each track at its fixed maximum, else its fixed minimum, with the
    /// gaps, at least once; and once when the width is not known.
    public static void TemplateColumns(LayoutStyle s, float available, float gap,
        List<GridTrack> outTracks)
    {
        if ((s.ColumnsRepeatAt < 0) || (s.ColumnsRepeatSize <= 0))
        {
            outTracks.AddRange(s.Columns);
            return;
        }

        int at = s.ColumnsRepeatAt;
        int size = s.ColumnsRepeatSize;

        float unit = 0.0f;
        float others = 0.0f;
        for (int i = 0; i < s.Columns.Count; i++)
        {
            if ((i >= at) && (i < at + size))
            {
                unit += FixedSize(s.Columns[i]);
            }
            else
            {
                others += FixedSize(s.Columns[i]);
            }
        }

        int otherCount = s.Columns.Count - size;
        int repeats = 1;
        if (!LayoutConstraints.IsUnbounded(available) && ((unit + (gap * size)) > 0.0f))
        {
            // others + n * unit + gap * (otherCount + n * size - 1) is at most available.
            float room = available - others - (gap * (otherCount - 1.0f));
            repeats = Math.Max(1, (int)(room / (unit + (gap * size))));
        }

        for (int i = 0; i < at; i++)
        {
            outTracks.Add(s.Columns[i]);
        }

        for (int n = 0; n < repeats; n++)
        {
            for (int i = at; i < at + size; i++)
            {
                outTracks.Add(s.Columns[i]);
            }
        }

        for (int i = at + size; i < s.Columns.Count; i++)
        {
            outTracks.Add(s.Columns[i]);
        }
    }

    public static Float2 Grid(Flow f)
    {
        LayoutStyle s = f.Style;
        float columnGap = ColumnGapOf(f);
        float rowGap = RowGapOf(f);
        Float2 percentBase = new Float2(BaseOf(f.Width), BaseOf(f.Height));

        List<Node> children = [];
        FlowChildren(f.Container, children);

        GridItem[] items = new GridItem[children.Count];
        for (int i = 0; i < children.Count; i++)
        {
            LayoutStyle cs = children[i].LayoutStyle;
            items[i] = new GridItem(children[i], cs.Column.Start, cs.Row.Start,
                Math.Max(1, cs.Column.Span), Math.Max(1, cs.Row.Span));
        }

        List<GridTrack> templateColumns = [];
        TemplateColumns(s, f.Width, columnGap, templateColumns);
        PlaceGridItems(s, templateColumns, items, out int columns, out int rows);

        List<float> widths = [];
        SizeTracks(templateColumns, s.AutoColumns, columns, f.Width, columnGap, items, true,
            item => MeasureItem(item.Node!, LayoutConstraints.Unbounded,
                LayoutConstraints.Unbounded, percentBase).X,
            widths);

        List<float> heights = [];
        SizeTracks(s.Rows, s.AutoRows, rows, f.Height, rowGap, items, false,
            item => MeasureItem(item.Node!,
                AreaSpan(widths, columnGap, item.Column, item.ColumnSpan, columns),
                LayoutConstraints.Unbounded, percentBase).Y,
            heights);

        float contentW = columnGap * ((columns > 0) ? columns - 1 : 0);
        float contentH = rowGap * ((rows > 0) ? rows - 1 : 0);
        foreach (float w in widths)
        {
            contentW += w;
        }

        foreach (float h in heights)
        {
            contentH += h;
        }

        if (f.Arrange)
        {
            PlaceGrid(f, items, widths, heights, columns, rows, columnGap, rowGap, percentBase);
        }

        return new Float2(contentW, contentH);
    }

    /// A track's fixed size for counting auto-fill repeats: its maximum when that is a length,
    /// else its minimum when that is.
    private static float FixedSize(GridTrack t)
    {
        if ((t.Fr <= 0.0f) && (t.Max.Kind == LayoutLengthKind.Px))
        {
            return t.Max.Value;
        }

        return (t.Min.Kind == LayoutLengthKind.Px) ? t.Min.Value : 0.0f;
    }

    /// Whether a track is sized by what is in it: an fr track on an axis with no limit, else one
    /// whose minimum and maximum are not one length.
    private static bool ContentSized(GridTrack t, float available, float baseLength)
    {
        if (t.Fr > 0.0f)
        {
            return LayoutConstraints.IsUnbounded(available);
        }

        float? lo = t.Min.Resolve(baseLength);
        float? hi = t.Max.Resolve(baseLength);
        return !(lo.HasValue && hi.HasValue && (lo.Value == hi.Value));
    }

    /// The length an item's area spans across tracks: its tracks' sizes and the gaps between.
    private static float AreaSpan(List<float> sizes, float gap, int start, int span, int count)
    {
        float length = gap * (span - 1);
        for (int i = start; (i < start + span) && (i < count); i++)
        {
            length += sizes[i];
        }

        return length;
    }

    private static float AlignOffset(Align a, float room, float size) =>
        (a == Align.End) ? room - size : ((a == Align.Center) ? (room - size) * 0.5f : 0.0f);

    private static void PlaceGrid(Flow f, GridItem[] items, List<float> widths,
        List<float> heights, int columns, int rows, float columnGap, float rowGap,
        Float2 percentBase)
    {
        LayoutStyle s = f.Style;

        List<float> xs = [];
        List<float> ys = [];
        float at = 0.0f;
        foreach (float w in widths)
        {
            xs.Add(at);
            at += w + columnGap;
        }

        at = 0.0f;
        foreach (float h in heights)
        {
            ys.Add(at);
            at += h + rowGap;
        }

        foreach (GridItem item in items)
        {
            LayoutStyle cs = item.Node!.LayoutStyle;
            Thickness m = FlowMargin(f, item.Node);
            float areaW = AreaSpan(widths, columnGap, item.Column, item.ColumnSpan, columns);
            float areaH = AreaSpan(heights, rowGap, item.Row, item.RowSpan, rows);
            Align jx = SelfAlign(cs.JustifySelf, s.JustifyItems);
            Align ay = SelfAlign(cs.AlignSelf, s.AlignItems);
            float roomW = Math.Max(0.0f, areaW - m.TotalHorizontal);
            float roomH = Math.Max(0.0f, areaH - m.TotalVertical);
            bool fillW = (jx == Align.Stretch) && cs.Width.IsAuto;
            bool fillH = (ay == Align.Stretch) && cs.Height.IsAuto;
            Float2 b = MeasureBorder(item.Node, fillW ? roomW : null, fillH ? roomH : null,
                roomW, roomH, percentBase);
            int ci = (item.Column < columns) ? item.Column : 0;
            int ri = (item.Row < rows) ? item.Row : 0;
            Place(f, item.Node,
                xs[ci] + m.Left + AlignOffset(jx, roomW, b.X),
                ys[ri] + m.Top + AlignOffset(ay, roomH, b.Y),
                b.X, b.Y);
        }
    }

    public struct GridItem
    {
        public GridItem()
        {
        }

        public GridItem(Node node, int column, int row, int columnSpan, int rowSpan)
        {
            Node = node;
            Column = column;
            Row = row;
            ColumnSpan = columnSpan;
            RowSpan = rowSpan;
        }

        public Node? Node { get; set; }

        public int Column { get; set; }

        public int Row { get; set; }

        public int ColumnSpan { get; set; } = 1;

        public int RowSpan { get; set; } = 1;
    }

    /// Which cells of the grid are taken, in the flow's own terms: `across` is bounded by the
    /// track count, and the along axis grows on demand.
    ///
    /// A CLASS WHERE THE BEEF HAD THREE LOCAL FUNCTIONS over a scoped list. Grow, Fits and Take
    /// closed over the list, the stride and the count, one of which they also wrote; a C# local
    /// function cannot be static while it captures, and three of them sharing mutable state reads
    /// better as the small object it already was.
    private sealed class GridOccupancy
    {
        private readonly List<bool> m_taken = [];

        public GridOccupancy(int across) => Across = across;

        /// How many places there are across the flow.
        public int Across { get; }

        /// How far along the flow the grid has grown.
        public int Along { get; private set; }

        public bool Fits(int a, int b, int spanA, int spanB)
        {
            if (b + spanB > Across)
            {
                return false;
            }

            Grow(a + spanA);
            for (int i = a; i < a + spanA; i++)
            {
                for (int j = b; j < b + spanB; j++)
                {
                    if (m_taken[(i * Across) + j])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public void Take(int a, int b, int spanA, int spanB)
        {
            Grow(a + spanA);
            for (int i = a; i < a + spanA; i++)
            {
                for (int j = b; j < b + spanB; j++)
                {
                    m_taken[(i * Across) + j] = true;
                }
            }
        }

        private void Grow(int to)
        {
            while (Along < to)
            {
                for (int b = 0; b < Across; b++)
                {
                    m_taken.Add(false);
                }

                Along++;
            }
        }
    }
}

/// An item's content size along one axis, which the track sizing asks for.
internal delegate float GridContentMeasure(LayoutImplDetail.GridItem item);
