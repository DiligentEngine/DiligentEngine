using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// Flex: CSS's flexbox algorithm. Base sizes, then lines, then grow or shrink with minimums
// freezing, then stretch, justify and align.
//
// ARRAYS, NOT LISTS, FOR THE ITEMS AND LINES. The Beef wrote `items[i].Main = ...` straight
// through its List indexer, which Beef allows because its indexer hands back a reference; C#'s
// hands back a COPY, so the same line would compile and then silently do nothing. An array's
// element is addressable, so the algorithm keeps the Beef's shape and the compiler keeps it
// honest.
//
// THE SHRINK LOOP IS ITERATIVE AND BOUNDED BY THE ITEM COUNT, because freezing an item at its
// minimum gives the others more to absorb, which can freeze another. Each round freezes at least
// one item or breaks, so the count is enough.
//
// AN ITEM'S AUTO MINIMUM IS ITS CONTENT'S, measured only when the shrink loop actually needs it,
// which is why MinMainKnown exists rather than measuring every item up front. Two cases cut it
// away: a scroll container has NO content minimum on an axis it scrolls, as in CSS, because its
// content scrolls inside it rather than sizing it; and a specified size caps it, so a narrow
// width wins over wide content.
//
// MEASURING AND PLACING DISAGREE ABOUT THE MAIN EXTENT ON PURPOSE. Measuring, the space along the
// main axis is a LIMIT: the content is as long as its items are before they grow, so a button
// asked its size in a wide column is as wide as its text, not as the column. Placing, it is the
// SIZE the items were given. The one line that encodes this is the contentMain assignment, and
// getting it wrong makes every auto-sized flex container fill its parent.

internal static partial class LayoutImplDetail
{
    public static Float2 Flex(Flow f)
    {
        LayoutStyle s = f.Style;
        bool row = (s.Direction == FlexDirection.Row)
            || (s.Direction == FlexDirection.RowReverse);
        bool reverse = (s.Direction == FlexDirection.RowReverse)
            || (s.Direction == FlexDirection.ColumnReverse);
        float mainAvail = row ? f.Width : f.Height;
        float crossAvail = row ? f.Height : f.Width;
        bool mainDefinite = !LayoutConstraints.IsUnbounded(mainAvail);
        bool crossDefinite = !LayoutConstraints.IsUnbounded(crossAvail);
        float mainGap = row ? ColumnGapOf(f) : RowGapOf(f);
        float crossGap = row ? RowGapOf(f) : ColumnGapOf(f);
        Float2 percentBase = new Float2(BaseOf(f.Width), BaseOf(f.Height));

        List<Node> children = [];
        FlowChildren(f.Container, children);

        FlexItem[] items = new FlexItem[children.Count];
        for (int n = 0; n < children.Count; n++)
        {
            Node child = children[n];
            LayoutStyle cs = child.LayoutStyle;
            items[n] = new FlexItem
            {
                Node = child,
                Margin = FlowMargin(f, child),
            };
            items[n].MarginMain = row
                ? items[n].Margin.TotalHorizontal
                : items[n].Margin.TotalVertical;
            items[n].MarginCross = row
                ? items[n].Margin.TotalVertical
                : items[n].Margin.TotalHorizontal;
            items[n].Align = SelfAlign(cs.AlignSelf, s.AlignItems);
            LayoutLength crossSize = row ? cs.Height : cs.Width;
            items[n].Stretch = (items[n].Align == Align.Stretch) && crossSize.IsAuto;

            // The base size: flex-basis, else the main size its style gives, else its content's,
            // which is max-content along the main axis at the cross size it will have when
            // stretched.
            float? basis = cs.Basis.Resolve(BaseOf(mainAvail));
            if (basis.HasValue)
            {
                items[n].Base = basis.Value;
            }
            else
            {
                float crossLimit = Less(crossAvail, items[n].MarginCross);
                float? crossTight = (items[n].Stretch && crossDefinite) ? crossLimit : null;
                Float2 b = row
                    ? MeasureBorder(child, null, crossTight, LayoutConstraints.Unbounded,
                        crossLimit, percentBase)
                    : MeasureBorder(child, crossTight, null, crossLimit,
                        LayoutConstraints.Unbounded, percentBase);
                items[n].Base = row ? b.X : b.Y;
            }

            LayoutLength minL = row ? cs.MinWidth : cs.MinHeight;
            LayoutLength maxL = row ? cs.MaxWidth : cs.MaxHeight;
            float? mn = minL.Resolve(BaseOf(mainAvail));
            if (mn.HasValue)
            {
                items[n].MinMain = mn.Value;
                items[n].MinMainKnown = true;
            }

            float? mx = maxL.Resolve(BaseOf(mainAvail));
            if (mx.HasValue)
            {
                items[n].MaxMain = mx.Value;
            }
        }

        // Lines: break where the next item does not fit, when wrapping into a known length.
        List<FlexLine> lineList = [];
        {
            FlexLine line = new FlexLine();
            float usedSoFar = 0.0f;
            for (int i = 0; i < items.Length; i++)
            {
                float size = items[i].Base + items[i].MarginMain;
                float needed = (line.Count == 0) ? size : usedSoFar + mainGap + size;
                if ((s.Wrap != FlexWrap.NoWrap) && mainDefinite && (line.Count > 0)
                    && (needed > mainAvail + 0.5f))
                {
                    lineList.Add(line);
                    line = new FlexLine(i, 0, 0.0f);
                    usedSoFar = 0.0f;
                }

                usedSoFar = (line.Count == 0) ? size : usedSoFar + mainGap + size;
                line.Count++;
            }

            if ((line.Count > 0) || (lineList.Count == 0))
            {
                lineList.Add(line);
            }
        }

        FlexLine[] lines = [.. lineList];

        float contentMain = 0.0f;
        for (int li = 0; li < lines.Length; li++)
        {
            float gaps = mainGap * ((lines[li].Count > 0) ? lines[li].Count - 1 : 0);
            int from = lines[li].Start;
            int to = lines[li].Start + lines[li].Count;

            float used = gaps;
            for (int i = from; i < to; i++)
            {
                items[i].Main = items[i].Base;
                items[i].Frozen = false;
                used += items[i].Base + items[i].MarginMain;
            }

            // The free space the line's items grew into.
            float grown = 0.0f;
            if (mainDefinite)
            {
                float free = mainAvail - used;
                if (free > 0.0f)
                {
                    float grow = 0.0f;
                    for (int i = from; i < to; i++)
                    {
                        grow += items[i].Node!.LayoutStyle.Grow;
                    }

                    if (grow > 0.0f)
                    {
                        for (int i = from; i < to; i++)
                        {
                            items[i].Main += free * items[i].Node!.LayoutStyle.Grow / grow;
                        }

                        grown = free;
                    }
                }
                else if (free < 0.0f)
                {
                    Shrink(items, from, to, gaps, mainAvail, crossAvail, row, percentBase);
                }
            }

            float lineMain = gaps;
            float lineCross = 0.0f;

            // The baseline-aligned items' reach above and below it.
            float aboveBaseline = 0.0f;
            float belowBaseline = 0.0f;
            for (int i = from; i < to; i++)
            {
                items[i].Main = Diligent.Core.Math.Clamp(items[i].Main,
                    items[i].MinMainKnown ? MathF.Min(items[i].MinMain, items[i].Main) : 0.0f,
                    items[i].MaxMain);
                LayoutStyle ns = items[i].Node!.LayoutStyle;
                if ((ns.MinWidth.Kind == LayoutLengthKind.Px) && row)
                {
                    items[i].Main = MathF.Max(items[i].Main, ns.MinWidth.Value);
                }

                if ((ns.MinHeight.Kind == LayoutLengthKind.Px) && !row)
                {
                    items[i].Main = MathF.Max(items[i].Main, ns.MinHeight.Value);
                }

                // Its cross size at that main size, since text wraps to the width it was given.
                // A row's item that does not stretch is as tall as its content, as a box's height
                // follows its content whatever the space, so it overflows a short row; a column's
                // is kept within the width, where text wraps.
                float crossLimit = (row && !items[i].Stretch)
                    ? LayoutConstraints.Unbounded
                    : Less(crossAvail, items[i].MarginCross);
                Float2 b = row
                    ? MeasureBorder(items[i].Node!, items[i].Main, null, items[i].Main, crossLimit,
                        percentBase)
                    : MeasureBorder(items[i].Node!, null, items[i].Main, crossLimit, items[i].Main,
                        percentBase);
                items[i].Cross = row ? b.Y : b.X;
                lineCross = MathF.Max(lineCross, items[i].Cross + items[i].MarginCross);
                lineMain += items[i].Main + items[i].MarginMain;

                // Baselines line up across a row; in a column, baseline is start, as in CSS.
                if (row && (items[i].Align == Align.Baseline))
                {
                    items[i].Baseline = items[i].Margin.Top
                        + items[i].Node!.BaselineAt(new Float2(items[i].Main, items[i].Cross));
                    aboveBaseline = MathF.Max(aboveBaseline, items[i].Baseline);
                    belowBaseline = MathF.Max(belowBaseline,
                        items[i].Cross + items[i].MarginCross - items[i].Baseline);
                }
            }

            lines[li].Baseline = aboveBaseline;
            lines[li].Cross = MathF.Max(lineCross, aboveBaseline + belowBaseline);

            // See the file comment: measuring and placing differ here on purpose.
            contentMain = MathF.Max(contentMain,
                (f.Arrange || (grown <= 0.0f))
                    ? lineMain
                    : MathF.Max(lineMain - grown, MathF.Min(used, lineMain)));
        }

        // One line is as deep as the container, once it is laid out at its size. Measuring, the
        // space across is a limit, not a size: the content is as deep as its line, and a size the
        // container is told exactly is given by Measure.
        if ((lines.Length == 1) && crossDefinite && f.Arrange)
        {
            lines[0].Cross = crossAvail;
        }

        float contentCross = crossGap * ((lines.Length > 0) ? lines.Length - 1 : 0);
        foreach (FlexLine line in lines)
        {
            contentCross += line.Cross;
        }

        if (f.Arrange)
        {
            PlaceFlex(f, items, lines, row, reverse, mainAvail, crossAvail, mainDefinite,
                crossDefinite, mainGap, crossGap, contentMain, contentCross);
        }

        return row
            ? new Float2(contentMain, contentCross)
            : new Float2(contentCross, contentMain);
    }

    /// Shrinks a line's items out of its overflow, each in proportion to its shrink times its
    /// base size, freezing at its minimum.
    private static void Shrink(FlexItem[] items, int from, int to, float gaps, float mainAvail,
        float crossAvail, bool row, Float2 percentBase)
    {
        for (int round = 0; round <= (to - from); round++)
        {
            float fixedSum = gaps;
            float scaled = 0.0f;
            for (int i = from; i < to; i++)
            {
                float shrink = items[i].Node!.LayoutStyle.Shrink;
                if (items[i].Frozen || (shrink <= 0.0f))
                {
                    fixedSum += items[i].Main + items[i].MarginMain;
                }
                else
                {
                    fixedSum += items[i].Base + items[i].MarginMain;
                    scaled += shrink * items[i].Base;
                }
            }

            float overflow = fixedSum - mainAvail;
            if ((overflow <= 0.0f) || (scaled <= 0.0f))
            {
                break;
            }

            bool froze = false;
            for (int i = from; i < to; i++)
            {
                float shrink = items[i].Node!.LayoutStyle.Shrink;
                if (items[i].Frozen || (shrink <= 0.0f))
                {
                    continue;
                }

                if (!items[i].MinMainKnown)
                {
                    items[i].MinMain = AutoMinimum(items[i], row, crossAvail, mainAvail);
                    items[i].MinMainKnown = true;
                }

                items[i].Main = items[i].Base - (overflow * shrink * items[i].Base / scaled);
                if (items[i].Main <= items[i].MinMain)
                {
                    items[i].Main = items[i].MinMain;
                    items[i].Frozen = true;
                    froze = true;
                }
            }

            if (!froze)
            {
                break;
            }
        }
    }

    /// An item's automatic minimum main size: its content's minimum, capped by a size its style
    /// specifies, and none at all on an axis it scrolls.
    private static float AutoMinimum(FlexItem item, bool row, float crossAvail, float mainAvail)
    {
        Node n = item.Node!;
        Thickness chrome = n.Chrome;
        Float2 content = n.MeasureContentOnGrid(row
            ? new Float2(0.0f, Less(crossAvail, item.MarginCross + chrome.TotalVertical))
            : new Float2(Less(crossAvail, item.MarginCross + chrome.TotalHorizontal), 0.0f));
        float minContent = row
            ? content.X + chrome.TotalHorizontal
            : content.Y + chrome.TotalVertical;

        LayoutStyle ns = n.LayoutStyle;

        // A scroll container's is none, as CSS's is: its content scrolls inside it rather than
        // sizing it, and a virtualised list would otherwise grow with the rows it realises.
        if (NodeDetail.Scrolls(row ? ns.OverflowX : ns.OverflowY))
        {
            minContent = row ? chrome.TotalHorizontal : chrome.TotalVertical;
        }

        float? specified = (row ? ns.Width : ns.Height).Resolve(BaseOf(mainAvail));
        if (specified.HasValue)
        {
            minContent = MathF.Min(minContent, specified.Value);
        }

        return minContent;
    }

    private static void PlaceFlex(Flow f, FlexItem[] items, FlexLine[] lines, bool row,
        bool reverse, float mainAvail, float crossAvail, bool mainDefinite, bool crossDefinite,
        float mainGap, float crossGap, float contentMain, float contentCross)
    {
        LayoutStyle s = f.Style;

        // Lines across: align-content shares the free cross space, and stretch grows each line
        // by the same amount.
        float crossStart = 0.0f;
        float crossBetween = 0.0f;
        if (crossDefinite && (lines.Length > 1))
        {
            float free = crossAvail - contentCross;
            if ((s.AlignContent == Justify.Stretch) && (free > 0.0f))
            {
                for (int li = 0; li < lines.Length; li++)
                {
                    lines[li].Cross += free / lines.Length;
                }
            }
            else
            {
                Distribute(s.AlignContent, free, lines.Length, out crossStart, out crossBetween);
            }
        }

        float crossPos = crossStart;
        float mainExtent = mainDefinite ? mainAvail : contentMain;
        for (int li = 0; li < lines.Length; li++)
        {
            FlexLine line = lines[(s.Wrap == FlexWrap.WrapReverse) ? lines.Length - 1 - li : li];
            float used = mainGap * ((line.Count > 0) ? line.Count - 1 : 0);
            for (int i = line.Start; i < line.Start + line.Count; i++)
            {
                used += items[i].Main + items[i].MarginMain;
            }

            Distribute(s.JustifyContent, mainDefinite ? mainAvail - used : 0.0f, line.Count,
                out float start, out float between);
            float mainPos = start;
            for (int k = 0; k < line.Count; k++)
            {
                FlexItem item = items[line.Start + k];
                float cross = item.Cross;
                float crossOffset = 0.0f;
                float room = line.Cross - item.MarginCross;
                switch (item.Align)
                {
                    case Align.End:
                        crossOffset = room - cross;
                        break;
                    case Align.Center:
                        crossOffset = (room - cross) * 0.5f;
                        break;
                    case Align.Stretch:
                        if (item.Stretch)
                        {
                            LayoutStyle cs = item.Node!.LayoutStyle;
                            float? mx = (row ? cs.MaxHeight : cs.MaxWidth)
                                .Resolve(BaseOf(crossAvail));
                            cross = mx.HasValue ? MathF.Min(room, mx.Value) : room;
                        }

                        break;
                    case Align.Baseline:
                        if (row)
                        {
                            crossOffset = line.Baseline - item.Baseline;
                        }

                        break;
                    default:
                        break;
                }

                float mainEdge = reverse
                    ? mainExtent - mainPos - item.Main - item.MarginMain
                    : mainPos;
                float mainAt = mainEdge + (row ? item.Margin.Left : item.Margin.Top);
                float crossAt = crossPos + crossOffset
                    + (row ? item.Margin.Top : item.Margin.Left);
                if (row)
                {
                    Place(f, item.Node!, mainAt, crossAt, item.Main, cross);
                }
                else
                {
                    Place(f, item.Node!, crossAt, mainAt, cross, item.Main);
                }

                mainPos += item.Main + item.MarginMain + mainGap + between;
            }

            crossPos += line.Cross + crossGap + crossBetween;
        }
    }

    public struct FlexItem
    {
        public FlexItem()
        {
        }

        public Node? Node { get; set; }

        public Thickness Margin { get; set; }

        public float MarginMain { get; set; }

        public float MarginCross { get; set; }

        /// The flex base size, as a border box.
        public float Base { get; set; }

        /// Resolved.
        public float Main { get; set; }

        /// Border box.
        public float Cross { get; set; }

        /// Down from its margin box's top, when it aligns by baseline.
        public float Baseline { get; set; }

        public float MinMain { get; set; }

        public float MaxMain { get; set; } = LayoutConstraints.Unbounded;

        public bool MinMainKnown { get; set; }

        public bool Frozen { get; set; }

        public bool Stretch { get; set; }

        public Align Align { get; set; } = Align.Start;
    }

    public struct FlexLine
    {
        public FlexLine()
        {
        }

        public FlexLine(int start, int count, float cross)
        {
            Start = start;
            Count = count;
            Cross = cross;
        }

        public int Start { get; set; }

        public int Count { get; set; }

        public float Cross { get; set; }

        /// Where its baseline-aligned items' baselines meet, down from its top.
        public float Baseline { get; set; }
    }
}
