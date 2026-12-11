using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// What a node asks of layout, one record on every node, filled from its sheet, its markup or
// code: how it sizes (width, height, min, max: a length, a percentage of its container, or auto),
// how it lays out its children (display: flex, grid, stack, dock or none, with each kind's
// properties), how its container places it (the flex, grid and dock item properties, margin),
// whether it is out of flow (position and insets), and whether it clips or scrolls (overflow).
// Lengths in em, rem, vw and vh are resolved to pixels when the style is applied; percentages and
// auto wait for layout, which knows the container.

/// A class, not a struct: it owns its grid track lists, which a struct copy would share. Set
/// copies another one deeply.
public sealed class LayoutStyle
{
    // --- The node's own box ---
    public LayoutLength Width = new LayoutLength();
    public LayoutLength Height = new LayoutLength();

    /// Auto: none, but a flex item's content minimum.
    public LayoutLength MinWidth = new LayoutLength();
    public LayoutLength MinHeight = new LayoutLength();
    public LayoutLength MaxWidth = LayoutLength.None();
    public LayoutLength MaxHeight = LayoutLength.None();

    /// Width over height (CSS's `aspect-ratio: 16 / 9`), of the box its sizing names: with one
    /// side given or fixed by its container and the other auto, the other follows. Nought: none.
    public float AspectRatio;

    public Thickness Margin = new Thickness();

    /// Percentages of the containing box's width each side adds (CSS's `margin: 5%`), resolved at
    /// layout, where that width is known.
    public Thickness MarginPercent = new Thickness();

    public BoxSizing Sizing = BoxSizing.BorderBox;
    public Overflow OverflowX = Overflow.Visible;
    public Overflow OverflowY = Overflow.Visible;
    public ScrollBehavior Scrolling = ScrollBehavior.Auto;
    public OverscrollBehavior Overscroll = OverscrollBehavior.Auto;
    public ScrollbarWidth BarWidth = ScrollbarWidth.Auto;
    public ScrollbarVisibility BarVisibility = ScrollbarVisibility.Auto;

    // --- Out of flow ---
    public Position Placement = Position.Static;
    public LayoutLength Left = new LayoutLength();
    public LayoutLength Top = new LayoutLength();
    public LayoutLength Right = new LayoutLength();
    public LayoutLength Bottom = new LayoutLength();
    public int ZIndex;

    // --- How it lays out its children ---
    public Display Kind = Display.Flex;
    public FlexDirection Direction = FlexDirection.Column;
    public FlexWrap Wrap = FlexWrap.NoWrap;
    public Justify JustifyContent = Justify.Start;
    public Align AlignItems = Align.Stretch;
    public Justify AlignContent = Justify.Stretch;

    /// Grid and stack.
    public Align JustifyItems = Align.Stretch;

    public float RowGap;
    public float ColumnGap;

    /// Of the container's content height, resolved at layout.
    public float RowGapPercent;

    /// Of its content width.
    public float ColumnGapPercent;

    /// An auto-fill repeat among the columns: the ColumnsRepeatSize tracks of Columns
    /// from ColumnsRepeatAt repeat as often as the grid's width holds them, at least once
    /// (ColumnsRepeatAt -1: none).
    public int ColumnsRepeatAt = -1;
    public int ColumnsRepeatSize;

    public GridTrack AutoRows = new GridTrack();
    public GridTrack AutoColumns = new GridTrack();
    public GridAutoFlow AutoFlow = GridAutoFlow.Row;

    // --- How its container places it ---
    public float Grow;
    public float Shrink = 1.0f;
    public LayoutLength Basis = new LayoutLength();
    public Align AlignSelf = Align.Auto;
    public Align JustifySelf = Align.Auto;
    public int Order;
    public GridPlacement Column = new GridPlacement();
    public GridPlacement Row = new GridPlacement();
    public Dock DockSide = Dock.Fill;

    /// The grid's column tracks. A get-only property over the Beef's owned list: the list is the
    /// record's, as it was there, and Set replaces its contents rather than the list.
    public List<GridTrack> Columns { get; } = [];

    public List<GridTrack> Rows { get; } = [];

    /// The slots whose values differ between two layout styles: each field a sheet sets as one
    /// property, then the margin (four properties in one field) and the gaps' percentages.
    ///
    /// A static method here, where the Beef had a free function: it reads two of these and
    /// belongs with them.
    public static StyleSlotSet ChangedSlots(LayoutStyle a, LayoutStyle b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        StyleSlotSet bits = new StyleSlotSet();
        if (a.Width != b.Width)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotWidth);
        }

        if (a.Height != b.Height)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotHeight);
        }

        if (a.MinWidth != b.MinWidth)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMinWidth);
        }

        if (a.MinHeight != b.MinHeight)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMinHeight);
        }

        if (a.MaxWidth != b.MaxWidth)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMaxWidth);
        }

        if (a.MaxHeight != b.MaxHeight)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMaxHeight);
        }

        if (a.Top != b.Top)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotTop);
        }

        if (a.Right != b.Right)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotRight);
        }

        if (a.Bottom != b.Bottom)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotBottom);
        }

        if (a.Left != b.Left)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotLeft);
        }

        if (a.Basis != b.Basis)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotFlexBasis);
        }

        if (a.Grow != b.Grow)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotFlexGrow);
        }

        if (a.Shrink != b.Shrink)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotFlexShrink);
        }

        if (a.Order != b.Order)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotOrder);
        }

        if (a.ZIndex != b.ZIndex)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotZIndex);
        }

        if (a.RowGap != b.RowGap)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotRowGap);
        }

        if (a.ColumnGap != b.ColumnGap)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotColumnGap);
        }

        if (a.Kind != b.Kind)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotDisplay);
        }

        if (a.Placement != b.Placement)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotPosition);
        }

        if (a.Sizing != b.Sizing)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotBoxSizing);
        }

        if (a.AspectRatio != b.AspectRatio)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotAspectRatio);
        }

        if (a.OverflowX != b.OverflowX)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotOverflowX);
        }

        if (a.OverflowY != b.OverflowY)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotOverflowY);
        }

        if (a.Direction != b.Direction)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotFlexDirection);
        }

        if (a.Wrap != b.Wrap)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotFlexWrap);
        }

        if (a.JustifyContent != b.JustifyContent)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotJustifyContent);
        }

        if (a.AlignContent != b.AlignContent)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotAlignContent);
        }

        if (a.AlignItems != b.AlignItems)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotAlignItems);
        }

        if (a.JustifyItems != b.JustifyItems)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotJustifyItems);
        }

        if (a.AlignSelf != b.AlignSelf)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotAlignSelf);
        }

        if (a.JustifySelf != b.JustifySelf)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotJustifySelf);
        }

        if (a.AutoFlow != b.AutoFlow)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridAutoFlow);
        }

        if (a.DockSide != b.DockSide)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotDock);
        }

        if (!SameTracks(a.Columns, b.Columns)
            || (a.ColumnsRepeatAt != b.ColumnsRepeatAt)
            || (a.ColumnsRepeatSize != b.ColumnsRepeatSize))
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridTemplateColumns);
        }

        if (!SameTracks(a.Rows, b.Rows))
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridTemplateRows);
        }

        if (a.AutoRows != b.AutoRows)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridAutoRows);
        }

        if (a.AutoColumns != b.AutoColumns)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridAutoColumns);
        }

        if (a.Column != b.Column)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridColumn);
        }

        if (a.Row != b.Row)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotGridRow);
        }

        if (a.Scrolling != b.Scrolling)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotScrollBehavior);
        }

        if (a.Overscroll != b.Overscroll)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotOverscrollBehavior);
        }

        if (a.BarWidth != b.BarWidth)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotScrollbarWidth);
        }

        if (a.BarVisibility != b.BarVisibility)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotScrollbarVisibility);
        }

        if ((a.Margin.Top != b.Margin.Top) || (a.MarginPercent.Top != b.MarginPercent.Top))
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMarginTop);
        }

        if ((a.Margin.Right != b.Margin.Right)
            || (a.MarginPercent.Right != b.MarginPercent.Right))
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMarginRight);
        }

        if ((a.Margin.Bottom != b.Margin.Bottom)
            || (a.MarginPercent.Bottom != b.MarginPercent.Bottom))
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMarginBottom);
        }

        if ((a.Margin.Left != b.Margin.Left) || (a.MarginPercent.Left != b.MarginPercent.Left))
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotMarginLeft);
        }

        if (a.RowGapPercent != b.RowGapPercent)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotRowGap);
        }

        if (a.ColumnGapPercent != b.ColumnGapPercent)
        {
            bits |= StyleSlots.SlotBit(StyleSlot.SlotColumnGap);
        }

        return bits;
    }

    /// Makes this a copy of `other`, its track lists included.
    public void Set(LayoutStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Width = other.Width;
        Height = other.Height;
        MinWidth = other.MinWidth;
        MinHeight = other.MinHeight;
        MaxWidth = other.MaxWidth;
        MaxHeight = other.MaxHeight;
        AspectRatio = other.AspectRatio;
        Margin = other.Margin;
        MarginPercent = other.MarginPercent;
        Sizing = other.Sizing;
        OverflowX = other.OverflowX;
        OverflowY = other.OverflowY;
        Scrolling = other.Scrolling;
        Overscroll = other.Overscroll;
        BarWidth = other.BarWidth;
        BarVisibility = other.BarVisibility;
        Placement = other.Placement;
        Left = other.Left;
        Top = other.Top;
        Right = other.Right;
        Bottom = other.Bottom;
        ZIndex = other.ZIndex;
        Kind = other.Kind;
        Direction = other.Direction;
        Wrap = other.Wrap;
        JustifyContent = other.JustifyContent;
        AlignItems = other.AlignItems;
        AlignContent = other.AlignContent;
        JustifyItems = other.JustifyItems;
        RowGap = other.RowGap;
        ColumnGap = other.ColumnGap;
        RowGapPercent = other.RowGapPercent;
        ColumnGapPercent = other.ColumnGapPercent;
        Columns.Clear();
        Columns.AddRange(other.Columns);
        ColumnsRepeatAt = other.ColumnsRepeatAt;
        ColumnsRepeatSize = other.ColumnsRepeatSize;
        Rows.Clear();
        Rows.AddRange(other.Rows);
        AutoRows = other.AutoRows;
        AutoColumns = other.AutoColumns;
        AutoFlow = other.AutoFlow;
        Grow = other.Grow;
        Shrink = other.Shrink;
        Basis = other.Basis;
        AlignSelf = other.AlignSelf;
        JustifySelf = other.JustifySelf;
        Order = other.Order;
        Column = other.Column;
        Row = other.Row;
        DockSide = other.DockSide;
    }

    /// Whether two track lists say the same thing.
    ///
    /// INTERNAL, NOT PRIVATE: the Beef put it on LayoutStyleDetail, an internal static class, and
    /// the style applier asks it too, to avoid rebuilding a grid whose sheet said the same sizes.
    internal static bool SameTracks(List<GridTrack> a, List<GridTrack> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }
}
