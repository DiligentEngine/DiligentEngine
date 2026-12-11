using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The layout engine: the display kinds Node's measure and arrange run. Flex is CSS's algorithm,
// with base sizes, lines, grow and shrink with minimums freezing, stretch, justify and align;
// grid has explicit and implicit tracks of lengths, percentages, auto and fr, with items placed by
// line or flowed, and spans; stack puts children over each other, each aligned on its own; dock
// sends children to the sides in order. The out-of-flow children are placed by their insets after.
//
// ONE ALGORITHM PER KIND SERVES BOTH MEASURING AND ARRANGING, which is the single most important
// thing about this file. A Flow carries the content box, where it starts, and whether to PLACE the
// children or only measure them; every kind reads that one flag. The two can therefore never
// disagree about where a child would go, which is the bug this design exists to prevent: a
// container that measures its content one way and then arranges it another leaves children
// overflowing a box that was sized to hold them.

/// What the layout engine keeps out of the public surface: the display kinds' algorithms.
internal static partial class LayoutImplDetail
{
    /// A finger's speed has a ceiling: a stray sample must not throw the page a mile.
    public const float MaxFlingSpeed = 8000.0f;

    /// Seconds for a fling's speed to fall to a third.
    public const float FlingTau = 0.35f;

    /// The speed, in offset units a second, that counts as stopped.
    public const float FlingStopSpeed = 12.0f;

    /// Whether a node is laid out in its container's flow at all.
    public static bool InFlow(Node node) =>
        node.Displayed && !node.InTopLayer
        && (node.LayoutStyle.Placement != Position.Absolute);

    /// Both axes sized by the style rather than by what is inside, so the node's size does not
    /// follow its content and a change inside it stops at it.
    public static bool HasDefiniteSize(Node node)
    {
        LayoutStyle s = node.LayoutStyle;
        return Definite(s.Width) && Definite(s.Height);
    }

    /// A length of its container: nothing when the container's axis has no limit.
    public static bool IsRelative(LayoutLength l) =>
        (l.Kind == LayoutLengthKind.Percent) || (l.Kind == LayoutLengthKind.Calc);

    public static float Less(float available, float by) =>
        LayoutConstraints.IsUnbounded(available)
            ? LayoutConstraints.Unbounded
            : MathF.Max(0.0f, available - by);

    public static float BaseOf(float available) =>
        LayoutConstraints.IsUnbounded(available) ? -1.0f : available;

    /// A child's margin-box size within the space given: the size its own style and content want,
    /// kept within the space less its margins.
    public static Float2 MeasureItem(Node child, float availW, float availH, Float2 percentBase)
    {
        Thickness m = child.GetMarginWithin(percentBase.X);
        LayoutConstraints c = new LayoutConstraints
        {
            Max = new Float2(Less(availW, m.TotalHorizontal), Less(availH, m.TotalVertical)),
            PercentBase = percentBase,
        };
        Float2 border = child.Measure(c);
        return new Float2(border.X + m.TotalHorizontal, border.Y + m.TotalVertical);
    }

    /// The border-box size of a child given its size on some axes, which are tight, and a limit
    /// on the others.
    public static Float2 MeasureBorder(Node child, float? w, float? h, float maxW, float maxH,
        Float2 percentBase)
    {
        LayoutConstraints c = new LayoutConstraints
        {
            Min = new Float2(w ?? 0.0f, h ?? 0.0f),
            Max = new Float2(w ?? maxW, h ?? maxH),
            PercentBase = percentBase,
            ExactWidth = w.HasValue,
            ExactHeight = h.HasValue,
        };
        return child.Measure(c);
    }

    /// The child's margin as the flow lays it out: in right to left, left and right swapped, and
    /// the mirror afterwards puts them back.
    public static Thickness FlowMargin(Flow f, Node child)
    {
        Thickness m = child.GetMarginWithin(BaseOf(f.Width));
        if (f.Rtl)
        {
            (m.Left, m.Right) = (m.Right, m.Left);
        }

        return m;
    }

    /// The gap between a container's columns: its length and its percentage of the content width,
    /// which is none where that is unbounded.
    public static float ColumnGapOf(Flow f) =>
        f.Style.ColumnGap
        + (LayoutConstraints.IsUnbounded(f.Width)
            ? 0.0f
            : f.Style.ColumnGapPercent * 0.01f * f.Width);

    /// The gap between a container's rows.
    public static float RowGapOf(Flow f) =>
        f.Style.RowGap
        + (LayoutConstraints.IsUnbounded(f.Height)
            ? 0.0f
            : f.Style.RowGapPercent * 0.01f * f.Height);

    /// Places a child, when this flow is arranging rather than measuring.
    public static void Place(Flow f, Node child, float x, float y, float w, float h)
    {
        if (f.Arrange)
        {
            child.Arrange(new Rect(
                f.Origin.X + x,
                f.Origin.Y + y,
                MathF.Max(0.0f, w),
                MathF.Max(0.0f, h)));
        }
    }

    public static Align SelfAlign(Align self, Align container) =>
        (self == Align.Auto) ? container : self;

    /// The in-flow children in their `order`, stably.
    public static void FlowChildren(Node container, List<Node> outItems)
    {
        for (int i = 0; i < container.ChildCount; i++)
        {
            Node? child = container.GetChildAt(i);
            if ((child != null) && InFlow(child))
            {
                outItems.Add(child);
            }
        }

        // An insertion sort: stable, and lists are short.
        for (int i = 1; i < outItems.Count; i++)
        {
            for (int j = i;
                (j > 0) && (outItems[j].LayoutStyle.Order < outItems[j - 1].LayoutStyle.Order);
                j--)
            {
                (outItems[j - 1], outItems[j]) = (outItems[j], outItems[j - 1]);
            }
        }
    }

    /// Where `count` items along `free` space start, and how far apart they are.
    public static void Distribute(Justify justify, float free, int count, out float start,
        out float between)
    {
        start = 0.0f;
        between = 0.0f;
        if ((free <= 0.0f) || (count == 0))
        {
            if (justify == Justify.End)
            {
                start = free;
            }
            else if (justify == Justify.Center)
            {
                start = free * 0.5f;
            }

            return;
        }

        switch (justify)
        {
            case Justify.End:
                start = free;
                break;
            case Justify.Center:
                start = free * 0.5f;
                break;
            case Justify.SpaceBetween:
                between = (count > 1) ? free / (count - 1) : 0.0f;
                break;
            case Justify.SpaceAround:
                between = free / count;
                start = between * 0.5f;
                break;
            case Justify.SpaceEvenly:
                between = free / (count + 1);
                start = between;
                break;
            default:
                break;
        }
    }

    private static bool Definite(LayoutLength l) =>
        (l.Kind == LayoutLengthKind.Px)
        || (l.Kind == LayoutLengthKind.Percent)
        || (l.Kind == LayoutLengthKind.Calc);

    /// One layout run over a container's children: its content box, with Unbounded on an axis
    /// with no limit, where that box starts, and whether to place the children or only measure
    /// them.
    public struct Flow
    {
        public Flow(Node container, LayoutStyle style, float width, float height, Float2 origin,
            bool arrange)
        {
            Container = container;
            Style = style;
            Width = width;
            Height = height;
            Origin = origin;
            Arrange = arrange;
        }

        public Node Container { get; set; }

        public LayoutStyle Style { get; set; }

        public float Width { get; set; }

        public float Height { get; set; }

        public Float2 Origin { get; set; }

        public bool Arrange { get; set; }

        /// Right to left: laid out as left to right with each child's left and right margins
        /// swapped, then mirrored within the box, so its margins stay where its style puts them.
        public bool Rtl { get; set; }
    }
}
