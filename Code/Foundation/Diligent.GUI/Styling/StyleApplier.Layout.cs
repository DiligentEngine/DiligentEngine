using System;

namespace Diligent.GUI;

// The layout fields a sheet sets, taken across only where code has not pinned them.
//
// A PINNED FIELD IS CODE'S AND THE SHEET DOES NOT TOUCH IT. Every field here is guarded by its own
// slot, which is what makes a sheet and code able to set different parts of the same layout
// without either losing. The slots are per field rather than per property because a shorthand such
// as `flex` sets three of them and code may have pinned one.
//
// THE MARGIN AND THE GAPS' PERCENTAGES ARE NOT HERE. The Beef's comment says they are the
// caller's: ApplyStyle resolves them against the parent's width, which this function has no way to
// know, so it would otherwise take across a half-resolved value.
//
// THE TRACK LISTS ARE COPIED, NOT ASSIGNED, since they are lists the layout style owns. The
// columns carry their auto-repeat position with them, which has to move in the same step or the
// repeat would point into the wrong list.

internal static partial class StyleApplierDetail
{
    /// The layout fields a sheet sets as one property each, from `from` into `to` where code has
    /// not pinned them. See the file comment on the margin and the gaps.
    public static void TakeFreeLayoutFields(Node node, LayoutStyle from, LayoutStyle to)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        if (Free(StyleSlot.SlotWidth))
        {
            to.Width = from.Width;
        }

        if (Free(StyleSlot.SlotHeight))
        {
            to.Height = from.Height;
        }

        if (Free(StyleSlot.SlotMinWidth))
        {
            to.MinWidth = from.MinWidth;
        }

        if (Free(StyleSlot.SlotMinHeight))
        {
            to.MinHeight = from.MinHeight;
        }

        if (Free(StyleSlot.SlotMaxWidth))
        {
            to.MaxWidth = from.MaxWidth;
        }

        if (Free(StyleSlot.SlotMaxHeight))
        {
            to.MaxHeight = from.MaxHeight;
        }

        if (Free(StyleSlot.SlotTop))
        {
            to.Top = from.Top;
        }

        if (Free(StyleSlot.SlotRight))
        {
            to.Right = from.Right;
        }

        if (Free(StyleSlot.SlotBottom))
        {
            to.Bottom = from.Bottom;
        }

        if (Free(StyleSlot.SlotLeft))
        {
            to.Left = from.Left;
        }

        if (Free(StyleSlot.SlotFlexBasis))
        {
            to.Basis = from.Basis;
        }

        if (Free(StyleSlot.SlotFlexGrow))
        {
            to.Grow = from.Grow;
        }

        if (Free(StyleSlot.SlotFlexShrink))
        {
            to.Shrink = from.Shrink;
        }

        if (Free(StyleSlot.SlotOrder))
        {
            to.Order = from.Order;
        }

        if (Free(StyleSlot.SlotZIndex))
        {
            to.ZIndex = from.ZIndex;
        }

        if (Free(StyleSlot.SlotRowGap))
        {
            to.RowGap = from.RowGap;
        }

        if (Free(StyleSlot.SlotColumnGap))
        {
            to.ColumnGap = from.ColumnGap;
        }

        if (Free(StyleSlot.SlotDisplay))
        {
            to.Kind = from.Kind;
        }

        if (Free(StyleSlot.SlotPosition))
        {
            to.Placement = from.Placement;
        }

        if (Free(StyleSlot.SlotBoxSizing))
        {
            to.Sizing = from.Sizing;
        }

        if (Free(StyleSlot.SlotAspectRatio))
        {
            to.AspectRatio = from.AspectRatio;
        }

        if (Free(StyleSlot.SlotOverflowX))
        {
            to.OverflowX = from.OverflowX;
        }

        if (Free(StyleSlot.SlotOverflowY))
        {
            to.OverflowY = from.OverflowY;
        }

        if (Free(StyleSlot.SlotFlexDirection))
        {
            to.Direction = from.Direction;
        }

        if (Free(StyleSlot.SlotFlexWrap))
        {
            to.Wrap = from.Wrap;
        }

        if (Free(StyleSlot.SlotJustifyContent))
        {
            to.JustifyContent = from.JustifyContent;
        }

        if (Free(StyleSlot.SlotAlignContent))
        {
            to.AlignContent = from.AlignContent;
        }

        if (Free(StyleSlot.SlotAlignItems))
        {
            to.AlignItems = from.AlignItems;
        }

        if (Free(StyleSlot.SlotJustifyItems))
        {
            to.JustifyItems = from.JustifyItems;
        }

        if (Free(StyleSlot.SlotAlignSelf))
        {
            to.AlignSelf = from.AlignSelf;
        }

        if (Free(StyleSlot.SlotJustifySelf))
        {
            to.JustifySelf = from.JustifySelf;
        }

        if (Free(StyleSlot.SlotGridAutoFlow))
        {
            to.AutoFlow = from.AutoFlow;
        }

        if (Free(StyleSlot.SlotDock))
        {
            to.DockSide = from.DockSide;
        }

        if (Free(StyleSlot.SlotGridTemplateColumns))
        {
            // Copied, and the repeat moves with them. See the file comment.
            to.Columns.Clear();
            to.Columns.AddRange(from.Columns);
            to.ColumnsRepeatAt = from.ColumnsRepeatAt;
            to.ColumnsRepeatSize = from.ColumnsRepeatSize;
        }

        if (Free(StyleSlot.SlotGridTemplateRows))
        {
            to.Rows.Clear();
            to.Rows.AddRange(from.Rows);
        }

        if (Free(StyleSlot.SlotGridAutoRows))
        {
            to.AutoRows = from.AutoRows;
        }

        if (Free(StyleSlot.SlotGridAutoColumns))
        {
            to.AutoColumns = from.AutoColumns;
        }

        if (Free(StyleSlot.SlotGridColumn))
        {
            to.Column = from.Column;
        }

        if (Free(StyleSlot.SlotGridRow))
        {
            to.Row = from.Row;
        }

        if (Free(StyleSlot.SlotScrollBehavior))
        {
            to.Scrolling = from.Scrolling;
        }

        if (Free(StyleSlot.SlotOverscrollBehavior))
        {
            to.Overscroll = from.Overscroll;
        }

        if (Free(StyleSlot.SlotScrollbarWidth))
        {
            to.BarWidth = from.BarWidth;
        }

        if (Free(StyleSlot.SlotScrollbarVisibility))
        {
            to.BarVisibility = from.BarVisibility;
        }

        bool Free(StyleSlot slot) => !node.IsStylePinned(slot);
    }
}
