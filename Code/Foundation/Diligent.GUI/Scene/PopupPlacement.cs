using Diligent.Core;

namespace Diligent.GUI;

// Where a popup goes: one helper every popup places itself with, a combo box's list, a menu and
// its submenus, a tooltip and a context menu. A size goes against an anchor rectangle on a
// preferred side (below, above, or at the anchor's inline end or start), aligned along that side
// (start, centre or end) and a gap away; when it does not fit there it flips to the other side if
// that side has more room, shrinks to the room on the side it goes (a list then scrolls), and is
// clamped into the bounds (the root's), all in the root's units. The sides across the line and
// the alignment along it are logical: in right to left the inline end is the left, and a
// dropdown's start lines up the right edges, as CSS's logical properties and Godot's and eepp's
// right-to-left menus place them.
// After Godot's popup clamping, GPUI's `anchored` and foundation.ui's PopupPositioner.

/// The side of the anchor a popup goes on: below or above it, or at its inline end or start
/// (right or left in left to right, left or right in right to left).
public enum PopupSide : byte
{
    Below,
    Above,
    InlineEnd,
    InlineStart,
}

/// How a popup lines up along the side it goes on: its start with the anchor's start (a
/// dropdown's inline-start edges, a submenu's tops), centred on it, or its end with the
/// anchor's end.
public enum PopupAlign : byte
{
    Start,
    Center,
    End,
}

public struct PopupPlacement
{
    public PopupSide Side = PopupSide.Below;
    public PopupAlign Align = PopupAlign.Start;

    /// Between the anchor and the popup.
    public float Gap = 0.0f;

    /// Made smaller to fit the room on its side, rather than covering the anchor.
    public bool Shrink = true;

    /// Along its side's line, from where its alignment puts it, toward the line's end (down
    /// beside a side, toward the inline end below or above).
    public float Shift = 0.0f;

    /// Lined up by its content's edge rather than its box's: moved back along the line by its
    /// own padding and border as they are when it is placed (a submenu's first row level with
    /// the row that opened it).
    public bool AlignContent = false;

    public PopupPlacement()
    {
    }
}

/// Where it went, and on which side (after a flip, the other one).
public struct PlacedPopup
{
    public Float2 Position = new Float2(0.0f, 0.0f);

    /// What it was given, its own or shrunk to fit.
    public Float2 Size = new Float2(0.0f, 0.0f);

    public PopupSide Side = PopupSide.Below;

    public PlacedPopup()
    {
    }
}

/// Placing a popup: the Beef's free functions, under a type because C# has none.
public static class PopupPlacing
{
    public static PopupSide OppositeSide(PopupSide side)
    {
        switch (side)
        {
            case PopupSide.Below:
                return PopupSide.Above;

            case PopupSide.Above:
                return PopupSide.Below;

            case PopupSide.InlineEnd:
                return PopupSide.InlineStart;

            default:
                return PopupSide.InlineEnd;
        }
    }

    /// Places `size` against `anchor` within `bounds` as `placement` prefers, its logical side
    /// and alignment taken in the direction `rightToLeft` says (the anchor's).
    public static PlacedPopup PlacePopup(Rect anchor, Float2 size, Rect bounds,
        PopupPlacement placement, bool rightToLeft)
    {
        Float2 wanted = size;
        PopupSide side = placement.Side;
        bool vertical = (side == PopupSide.Below) || (side == PopupSide.Above);
        float need = vertical ? wanted.Y : wanted.X;
        float room = PopupPlacementDetail.RoomOn(
            PopupPlacementDetail.OnScreen(side, rightToLeft), anchor, bounds, placement.Gap);
        if ((room < need)
            && (PopupPlacementDetail.RoomOn(
                PopupPlacementDetail.OnScreen(OppositeSide(side), rightToLeft), anchor, bounds,
                placement.Gap) > room))
        {
            side = OppositeSide(side);
        }

        PopupPlacementDetail.ScreenSide screen =
            PopupPlacementDetail.OnScreen(side, rightToLeft);

        PlacedPopup result = new PlacedPopup
        {
            Side = side,
        };

        // Shrunk to the room on its side (along it) and to the bounds (across).
        if (placement.Shrink)
        {
            float sideRoom = System.Math.Max(0.0f,
                PopupPlacementDetail.RoomOn(screen, anchor, bounds, placement.Gap));
            if (vertical)
            {
                wanted.Y = System.Math.Min(wanted.Y, sideRoom);
                wanted.X = System.Math.Min(wanted.X, bounds.Width);
            }
            else
            {
                wanted.X = System.Math.Min(wanted.X, sideRoom);
                wanted.Y = System.Math.Min(wanted.Y, bounds.Height);
            }
        }

        result.Size = wanted;
        float gap = placement.Gap;
        switch (screen)
        {
            case PopupPlacementDetail.ScreenSide.Below:
                result.Position.Y = anchor.Y + anchor.Height + gap;
                break;

            case PopupPlacementDetail.ScreenSide.Above:
                result.Position.Y = anchor.Y - gap - wanted.Y;
                break;

            case PopupPlacementDetail.ScreenSide.Right:
                result.Position.X = anchor.X + anchor.Width + gap;
                break;

            default:
                result.Position.X = anchor.X - gap - wanted.X;
                break;
        }

        if (vertical)
        {
            // Along the line: the start is the right in right to left.
            PopupAlign align = placement.Align;
            if (rightToLeft && (align != PopupAlign.Center))
            {
                align = (align == PopupAlign.Start) ? PopupAlign.End : PopupAlign.Start;
            }

            result.Position.X =
                PopupPlacementDetail.Aligned(align, anchor.X, anchor.Width, wanted.X)
                + (rightToLeft ? -placement.Shift : placement.Shift);
        }
        else
        {
            result.Position.Y = PopupPlacementDetail.Aligned(placement.Align, anchor.Y,
                anchor.Height, wanted.Y) + placement.Shift;
        }

        result.Position.X = PopupPlacementDetail.Clamped(result.Position.X, wanted.X, bounds.X,
            bounds.Width);
        result.Position.Y = PopupPlacementDetail.Clamped(result.Position.Y, wanted.Y, bounds.Y,
            bounds.Height);
        return result;
    }

    /// A popup at a point (a context menu at the pointer): below it and toward the inline end,
    /// above it where it does not fit below, slid back in from the edges.
    public static PlacedPopup PlaceAtPoint(Float2 point, Float2 size, Rect bounds,
        bool rightToLeft) =>
        PlacePopup(new Rect(point.X, point.Y, 0.0f, 0.0f), size, bounds, new PopupPlacement(),
            rightToLeft);
}

/// What PopupPlacement keeps out of the public surface: the sides as the screen has them.
internal static class PopupPlacementDetail
{
    /// The sides as they fall on the screen.
    public enum ScreenSide : byte
    {
        Below,
        Above,
        Right,
        Left,
    }

    public static ScreenSide OnScreen(PopupSide side, bool rightToLeft)
    {
        switch (side)
        {
            case PopupSide.Below:
                return ScreenSide.Below;

            case PopupSide.Above:
                return ScreenSide.Above;

            case PopupSide.InlineEnd:
                return rightToLeft ? ScreenSide.Left : ScreenSide.Right;

            default:
                return rightToLeft ? ScreenSide.Right : ScreenSide.Left;
        }
    }

    /// The room between the anchor and the bounds' edge on `side`.
    public static float RoomOn(ScreenSide side, Rect anchor, Rect bounds, float gap)
    {
        switch (side)
        {
            case ScreenSide.Below:
                return bounds.Y + bounds.Height - (anchor.Y + anchor.Height) - gap;

            case ScreenSide.Above:
                return anchor.Y - bounds.Y - gap;

            case ScreenSide.Right:
                return bounds.X + bounds.Width - (anchor.X + anchor.Width) - gap;

            default:
                return anchor.X - bounds.X - gap;
        }
    }

    /// Lined up along a side: from `start` (the anchor's) over `length`, a popup `extent` long.
    public static float Aligned(PopupAlign align, float start, float length, float extent)
    {
        switch (align)
        {
            case PopupAlign.Center:
                return start + ((length - extent) * 0.5f);

            case PopupAlign.End:
                return start + length - extent;

            default:
                return start;
        }
    }

    /// Into [low, low + room]: a popup longer than the room starts at its low edge.
    public static float Clamped(float at, float extent, float low, float room)
    {
        float result = at;
        if (result + extent > low + room)
        {
            result = low + room - extent;
        }

        return (result < low) ? low : result;
    }
}
