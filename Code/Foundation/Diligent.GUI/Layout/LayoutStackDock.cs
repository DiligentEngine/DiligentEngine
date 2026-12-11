using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// Stack and dock, and the switch that picks a display kind's algorithm.
//
// STACK puts every child over every other, each aligned on its own, so the content is as big as
// the largest child on each axis independently.
//
// DOCK RUNS IN TWO PASSES, and that is the whole trick of it: the children docked to sides first,
// in order, then the ones that FILL. A fill takes what every side left, wherever it stands among
// them, so moving a filling child earlier in the markup does not change the result; and several
// fills share that box, over each other, as a stack's children do. One pass in document order
// would give a fill only what the sides before it had taken.
//
// DOCK STAYS PHYSICAL while the rest of layout mirrors for right to left: its sides say where
// they go. Only `start` and `end` are logical, and they resolve to left or right here, once, at
// the top of each child's turn.

internal static partial class LayoutImplDetail
{
    public static Float2 Stack(Flow f)
    {
        LayoutStyle s = f.Style;
        Float2 percentBase = new Float2(BaseOf(f.Width), BaseOf(f.Height));
        Float2 content = new Float2(0.0f, 0.0f);

        List<Node> children = [];
        FlowChildren(f.Container, children);
        foreach (Node child in children)
        {
            Float2 size = MeasureItem(child, f.Width, f.Height, percentBase);
            content.X = Math.Max(content.X, size.X);
            content.Y = Math.Max(content.Y, size.Y);
        }

        if (f.Arrange)
        {
            float w = LayoutConstraints.IsUnbounded(f.Width) ? content.X : f.Width;
            float h = LayoutConstraints.IsUnbounded(f.Height) ? content.Y : f.Height;
            foreach (Node child in children)
            {
                LayoutStyle cs = child.LayoutStyle;
                Thickness m = FlowMargin(f, child);
                Align jx = SelfAlign(cs.JustifySelf, s.JustifyItems);
                Align ay = SelfAlign(cs.AlignSelf, s.AlignItems);
                float roomW = Math.Max(0.0f, w - m.TotalHorizontal);
                float roomH = Math.Max(0.0f, h - m.TotalVertical);
                bool fillW = (jx == Align.Stretch) && cs.Width.IsAuto;
                bool fillH = (ay == Align.Stretch) && cs.Height.IsAuto;
                Float2 b = MeasureBorder(child, fillW ? roomW : null, fillH ? roomH : null,
                    roomW, roomH, percentBase);
                Place(f, child,
                    m.Left + AlignOffset(jx, roomW, b.X),
                    m.Top + AlignOffset(ay, roomH, b.Y),
                    b.X, b.Y);
            }
        }

        return content;
    }

    public static Float2 DockChildren(Flow f)
    {
        Float2 percentBase = new Float2(BaseOf(f.Width), BaseOf(f.Height));

        // What the docked children took.
        float left = 0.0f;
        float top = 0.0f;
        float right = 0.0f;
        float bottom = 0.0f;
        float needW = 0.0f;
        float needH = 0.0f;

        // Start and end are the sides it runs from and to.
        bool rtl = f.Container.IsRightToLeft;

        List<Node> children = [];
        FlowChildren(f.Container, children);

        // The docked children first, then those that fill. See the file comment.
        List<Node> ordered = [];
        foreach (bool fills in (bool[])[false, true])
        {
            foreach (Node child in children)
            {
                if ((child.LayoutStyle.DockSide == Dock.Fill) == fills)
                {
                    ordered.Add(child);
                }
            }
        }

        foreach (Node child in ordered)
        {
            Dock side = child.LayoutStyle.DockSide;
            if ((side == Dock.Start) || (side == Dock.End))
            {
                side = ((side == Dock.Start) != rtl) ? Dock.Left : Dock.Right;
            }

            float availW = Less(f.Width, left + right);
            float availH = Less(f.Height, top + bottom);
            Thickness m = child.GetMarginWithin(percentBase.X);
            bool horizontal = (side == Dock.Left) || (side == Dock.Right);
            bool vertical = (side == Dock.Top) || (side == Dock.Bottom);

            // Docked to a side, it fills that side's length; filling, it takes what is left.
            float? tightW = ((vertical || (side == Dock.Fill))
                && !LayoutConstraints.IsUnbounded(availW))
                ? Less(availW, m.TotalHorizontal)
                : null;
            float? tightH = ((horizontal || (side == Dock.Fill))
                && !LayoutConstraints.IsUnbounded(availH))
                ? Less(availH, m.TotalVertical)
                : null;
            Float2 b = MeasureBorder(child,
                child.LayoutStyle.Width.IsAuto ? tightW : null,
                child.LayoutStyle.Height.IsAuto ? tightH : null,
                Less(availW, m.TotalHorizontal),
                Less(availH, m.TotalVertical),
                percentBase);
            float w = b.X + m.TotalHorizontal;
            float h = b.Y + m.TotalVertical;

            switch (side)
            {
                case Dock.Start:
                case Dock.End:
                case Dock.Left:
                    // Start and end were resolved above.
                    Place(f, child, left + m.Left, top + m.Top, b.X, b.Y);
                    needH = Math.Max(needH, top + bottom + h);
                    left += w;
                    break;

                case Dock.Right:
                    Place(f, child,
                        (LayoutConstraints.IsUnbounded(f.Width) ? left : f.Width - right - w)
                            + m.Left,
                        top + m.Top, b.X, b.Y);
                    needH = Math.Max(needH, top + bottom + h);
                    right += w;
                    break;

                case Dock.Top:
                    Place(f, child, left + m.Left, top + m.Top, b.X, b.Y);
                    needW = Math.Max(needW, left + right + w);
                    top += h;
                    break;

                case Dock.Bottom:
                    Place(f, child, left + m.Left,
                        (LayoutConstraints.IsUnbounded(f.Height) ? top : f.Height - bottom - h)
                            + m.Top,
                        b.X, b.Y);
                    needW = Math.Max(needW, left + right + w);
                    bottom += h;
                    break;

                case Dock.Fill:
                    Place(f, child, left + m.Left, top + m.Top, b.X, b.Y);
                    needW = Math.Max(needW, left + right + w);
                    needH = Math.Max(needH, top + bottom + h);
                    break;

                default:
                    break;
            }
        }

        return new Float2(Math.Max(needW, left + right), Math.Max(needH, top + bottom));
    }

    /// Runs the container's display kind over its children, measuring or placing as the flow says.
    public static Float2 RunFlow(Flow f) => f.Style.Kind switch
    {
        Display.Grid => Grid(f),
        Display.Stack => Stack(f),
        Display.Dock => DockChildren(f),
        Display.None => new Float2(0.0f, 0.0f),
        _ => Flex(f),
    };
}
