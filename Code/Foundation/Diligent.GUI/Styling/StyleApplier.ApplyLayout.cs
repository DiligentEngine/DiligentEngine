using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// The layout half of ApplyStyle: the sheet's layout values over the node's own, then each field
// code pinned as code left it.
//
// IT BUILDS A WHOLE LayoutStyle AND ASSIGNS IT ONCE, rather than writing field by field onto the
// node. The sheet's values go onto a copy of the node's OWN layout, the pinned fields are then
// taken from the node's current layout, and the result is assigned only if something actually
// changed. Assigning unconditionally would mark layout dirty on every restyle.
//
// THE MARGIN AND THE GAPS ARE HANDLED HERE, NOT IN TakeFreeLayoutFields, because their percentage
// halves have to move with their pixel halves, and the pinning is per side.
//
// A TRACK LIST IS COMPARED BEFORE IT IS TAKEN. Rebuilding the list every restyle would make the
// grid re-place its items each time even where the sheet said the same thing; SameTracks is what
// stops that, and the auto-repeat position is part of the comparison because a list identical in
// sizes but repeating elsewhere is a different grid.
//
// CLIPPING FOLLOWS overflow ONLY WHERE THE SHEET SAID SOMETHING. A widget that clips its own parts
// keeps doing so unless a sheet writes an overflow of its own, which is why the node's own value
// is restored when neither axis is declared.

public static partial class StyleApplier
{
    private static void ApplyLayout(UINode node, ResolvedStyle style, LengthContext lengths,
        Node.UnstyledValues own, bool rtl)
    {
        LayoutStyle ls = new LayoutStyle();
        ls.Set(own.Layout);

        SizeOf("width", ref ls.Width);
        SizeOf("height", ref ls.Height);
        SizeOf("min-width", ref ls.MinWidth);
        SizeOf("min-height", ref ls.MinHeight);
        SizeOf("max-width", ref ls.MaxWidth);
        SizeOf("max-height", ref ls.MaxHeight);
        SizeOf("top", ref ls.Top);
        SizeOf("right", ref ls.Right);
        SizeOf("bottom", ref ls.Bottom);
        SizeOf("left", ref ls.Left);
        SizeOf(Logical("inset-", !rtl), ref ls.Left);
        SizeOf(Logical("inset-", rtl), ref ls.Right);
        SizeOf("flex-basis", ref ls.Basis);

        ApplyMargin(node, style, lengths, ls, rtl);

        float? grow = NumberOf("flex-grow");
        if (grow.HasValue)
        {
            ls.Grow = grow.Value;
        }

        float? shrink = NumberOf("flex-shrink");
        if (shrink.HasValue)
        {
            ls.Shrink = shrink.Value;
        }

        float? order = NumberOf("order");
        if (order.HasValue)
        {
            ls.Order = (int)order.Value;
        }

        float? zIndex = NumberOf("z-index");
        if (zIndex.HasValue)
        {
            ls.ZIndex = (int)zIndex.Value;
        }

        Gap("row-gap", ref ls.RowGap, ref ls.RowGapPercent);
        Gap("column-gap", ref ls.ColumnGap, ref ls.ColumnGapPercent);

        ApplyLayoutKeywords(style, ls);
        ApplyGridTracks(style, lengths, ls);

        LayoutStyle result = new LayoutStyle();
        result.Set(node.LayoutStyle);
        StyleApplierDetail.TakeFreeLayoutFields(node, ls, result);

        if (Free(StyleSlot.SlotMarginTop))
        {
            result.Margin.Top = ls.Margin.Top;
            result.MarginPercent.Top = ls.MarginPercent.Top;
        }

        if (Free(StyleSlot.SlotMarginRight))
        {
            result.Margin.Right = ls.Margin.Right;
            result.MarginPercent.Right = ls.MarginPercent.Right;
        }

        if (Free(StyleSlot.SlotMarginBottom))
        {
            result.Margin.Bottom = ls.Margin.Bottom;
            result.MarginPercent.Bottom = ls.MarginPercent.Bottom;
        }

        if (Free(StyleSlot.SlotMarginLeft))
        {
            result.Margin.Left = ls.Margin.Left;
            result.MarginPercent.Left = ls.MarginPercent.Left;
        }

        if (Free(StyleSlot.SlotRowGap))
        {
            result.RowGapPercent = ls.RowGapPercent;
        }

        if (Free(StyleSlot.SlotColumnGap))
        {
            result.ColumnGapPercent = ls.ColumnGapPercent;
        }

        // Assigned only where something changed. See the file comment.
        if (LayoutStyle.ChangedSlots(result, node.LayoutStyle).Any)
        {
            node.LayoutStyle = result;
        }

        // See the file comment on clipping.
        if (Free(StyleSlot.SlotOverflowX) && Free(StyleSlot.SlotOverflowY))
        {
            if ((KeywordOf("overflow-x").Length != 0) || (KeywordOf("overflow-y").Length != 0))
            {
                node.ClipChildren = (result.OverflowX != Overflow.Visible)
                    || (result.OverflowY != Overflow.Visible);
            }
            else
            {
                node.ClipChildren = own.ClipChildren;
            }
        }

        bool Free(StyleSlot slot) => !node.IsStylePinned(slot);

        ReadOnlySpan<char> KeywordOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return (v != null) ? v.Keyword : default;
        }

        void SizeOf(ReadOnlySpan<char> name, ref LayoutLength field)
        {
            StyleValue? v = style.Value(name);
            if (v == null)
            {
                return;
            }

            if (v.Kind == StyleValueKind.Length)
            {
                field = StyleApplierDetail.ToLayoutLength(v.Length, lengths);
            }
            else if (v.Kind == StyleValueKind.Keyword)
            {
                field = StyleApplierDetail.LayoutKeyword(v.Keyword);
            }
        }

        float? NumberOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return ((v != null) && (v.Kind == StyleValueKind.Number)) ? v.Number : null;
        }

        void Gap(ReadOnlySpan<char> name, ref float field, ref float percentField)
        {
            float? percent = PercentOf(style, name);
            if (percent.HasValue)
            {
                percentField = percent.Value;
                field = LengthOf(style, lengths, name).GetValueOrDefault(0.0f);
                return;
            }

            float? v = LengthOf(style, lengths, name);
            if (v.HasValue)
            {
                field = v.Value;
            }
        }
    }

    private static void ApplyMargin(UINode node, ResolvedStyle style, LengthContext lengths,
        LayoutStyle ls, bool rtl)
    {
        Thickness margin = ls.Margin;
        Thickness percent = ls.MarginPercent;

        MarginSide("margin-top", ref margin.Top, ref percent.Top);
        MarginSide("margin-right", ref margin.Right, ref percent.Right);
        MarginSide("margin-bottom", ref margin.Bottom, ref percent.Bottom);
        MarginSide("margin-left", ref margin.Left, ref percent.Left);

        // The logical sides second, so they win.
        MarginSide(Logical("margin-", !rtl), ref margin.Left, ref percent.Left);
        MarginSide(Logical("margin-", rtl), ref margin.Right, ref percent.Right);

        ls.Margin = margin;
        ls.MarginPercent = percent;

        void MarginSide(ReadOnlySpan<char> name, ref float field, ref float percentField)
        {
            float? p = PercentOf(style, name);
            if (p.HasValue)
            {
                percentField = p.Value;

                // A calc()'s pixels beside its percent.
                field = LengthOf(style, lengths, name).GetValueOrDefault(0.0f);
                return;
            }

            float? v = LengthOf(style, lengths, name);
            if (v.HasValue)
            {
                field = v.Value;
                percentField = 0.0f;
            }
        }
    }

    private static void ApplyLayoutKeywords(ResolvedStyle style, LayoutStyle ls)
    {
        Display? display = StyleApplierDetail.DisplayNamed(KeywordOf("display"));
        if (display.HasValue)
        {
            ls.Kind = display.Value;
        }

        Position? position = StyleApplierDetail.PositionNamed(KeywordOf("position"));
        if (position.HasValue)
        {
            ls.Placement = position.Value;
        }

        BoxSizing? sizing = StyleApplierDetail.BoxSizingNamed(KeywordOf("box-sizing"));
        if (sizing.HasValue)
        {
            ls.Sizing = sizing.Value;
        }

        Overflow? overflowX = StyleApplierDetail.OverflowNamed(KeywordOf("overflow-x"));
        if (overflowX.HasValue)
        {
            ls.OverflowX = overflowX.Value;
        }

        Overflow? overflowY = StyleApplierDetail.OverflowNamed(KeywordOf("overflow-y"));
        if (overflowY.HasValue)
        {
            ls.OverflowY = overflowY.Value;
        }

        ScrollBehavior? scrolling =
            StyleApplierDetail.ScrollBehaviorNamed(KeywordOf("scroll-behavior"));
        if (scrolling.HasValue)
        {
            ls.Scrolling = scrolling.Value;
        }

        OverscrollBehavior? overscroll =
            StyleApplierDetail.OverscrollBehaviorNamed(KeywordOf("overscroll-behavior"));
        if (overscroll.HasValue)
        {
            ls.Overscroll = overscroll.Value;
        }

        ScrollbarWidth? barWidth =
            StyleApplierDetail.ScrollbarWidthNamed(KeywordOf("scrollbar-width"));
        if (barWidth.HasValue)
        {
            ls.BarWidth = barWidth.Value;
        }

        ScrollbarVisibility? barVisibility =
            StyleApplierDetail.ScrollbarVisibilityNamed(KeywordOf("scrollbar-visibility"));
        if (barVisibility.HasValue)
        {
            ls.BarVisibility = barVisibility.Value;
        }

        FlexDirection? direction =
            StyleApplierDetail.DirectionNamed(KeywordOf("flex-direction"));
        if (direction.HasValue)
        {
            ls.Direction = direction.Value;
        }

        FlexWrap? wrap = StyleApplierDetail.WrapNamed(KeywordOf("flex-wrap"));
        if (wrap.HasValue)
        {
            ls.Wrap = wrap.Value;
        }

        Justify? justifyContent = StyleApplierDetail.JustifyNamed(KeywordOf("justify-content"));
        if (justifyContent.HasValue)
        {
            ls.JustifyContent = justifyContent.Value;
        }

        Justify? alignContent = StyleApplierDetail.JustifyNamed(KeywordOf("align-content"));
        if (alignContent.HasValue)
        {
            ls.AlignContent = alignContent.Value;
        }

        Align? alignItems = StyleApplierDetail.AlignNamed(KeywordOf("align-items"));
        if (alignItems.HasValue)
        {
            ls.AlignItems = alignItems.Value;
        }

        Align? justifyItems = StyleApplierDetail.AlignNamed(KeywordOf("justify-items"));
        if (justifyItems.HasValue)
        {
            ls.JustifyItems = justifyItems.Value;
        }

        Align? alignSelf = StyleApplierDetail.AlignNamed(KeywordOf("align-self"));
        if (alignSelf.HasValue)
        {
            ls.AlignSelf = alignSelf.Value;
        }

        Align? justifySelf = StyleApplierDetail.AlignNamed(KeywordOf("justify-self"));
        if (justifySelf.HasValue)
        {
            ls.JustifySelf = justifySelf.Value;
        }

        GridAutoFlow? autoFlow = StyleApplierDetail.AutoFlowNamed(KeywordOf("grid-auto-flow"));
        if (autoFlow.HasValue)
        {
            ls.AutoFlow = autoFlow.Value;
        }

        Dock? dock = StyleApplierDetail.DockNamed(KeywordOf("dock"));
        if (dock.HasValue)
        {
            ls.DockSide = dock.Value;
        }

        ReadOnlySpan<char> KeywordOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return (v != null) ? v.Keyword : default;
        }
    }

    private static void ApplyGridTracks(ResolvedStyle style, LengthContext lengths,
        LayoutStyle ls)
    {
        List<GridTrack> tracks = [];

        ReadOnlySpan<char> columns = KeywordOf("grid-template-columns");
        if (columns.Length != 0)
        {
            tracks.Clear();
            if (StyleApplierDetail.ParseGridTracks(columns, lengths, tracks,
                    out StyleApplierDetail.GridAutoRepeat columnsRepeat)
                && (!LayoutStyle.SameTracks(ls.Columns, tracks)
                    || (ls.ColumnsRepeatAt != columnsRepeat.At)
                    || (ls.ColumnsRepeatSize != columnsRepeat.Size)))
            {
                ls.Columns.Clear();
                ls.Columns.AddRange(tracks);
                ls.ColumnsRepeatAt = columnsRepeat.At;
                ls.ColumnsRepeatSize = columnsRepeat.Size;
            }
        }

        ReadOnlySpan<char> rows = KeywordOf("grid-template-rows");
        if (rows.Length != 0)
        {
            tracks.Clear();
            if (StyleApplierDetail.ParseGridTracks(rows, lengths, tracks)
                && !LayoutStyle.SameTracks(ls.Rows, tracks))
            {
                ls.Rows.Clear();
                ls.Rows.AddRange(tracks);
            }
        }

        ReadOnlySpan<char> autoRows = KeywordOf("grid-auto-rows");
        if (autoRows.Length != 0)
        {
            tracks.Clear();
            if (StyleApplierDetail.ParseGridTracks(autoRows, lengths, tracks)
                && (tracks.Count == 1))
            {
                ls.AutoRows = tracks[0];
            }
        }

        ReadOnlySpan<char> autoColumns = KeywordOf("grid-auto-columns");
        if (autoColumns.Length != 0)
        {
            tracks.Clear();
            if (StyleApplierDetail.ParseGridTracks(autoColumns, lengths, tracks)
                && (tracks.Count == 1))
            {
                ls.AutoColumns = tracks[0];
            }
        }

        ReadOnlySpan<char> gridColumn = KeywordOf("grid-column");
        if (gridColumn.Length != 0)
        {
            GridPlacement? g = StyleApplierDetail.ParseGridPlacement(gridColumn);
            if (g.HasValue)
            {
                ls.Column = g.Value;
            }
        }

        ReadOnlySpan<char> gridRow = KeywordOf("grid-row");
        if (gridRow.Length != 0)
        {
            GridPlacement? g = StyleApplierDetail.ParseGridPlacement(gridRow);
            if (g.HasValue)
            {
                ls.Row = g.Value;
            }
        }

        ReadOnlySpan<char> aspectRatio = KeywordOf("aspect-ratio");
        if (aspectRatio.Length != 0)
        {
            float? ratio = StyleApplierDetail.ParseAspectRatio(aspectRatio);
            if (ratio.HasValue)
            {
                ls.AspectRatio = ratio.Value;
            }
        }

        ReadOnlySpan<char> KeywordOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return (v != null) ? v.Keyword : default;
        }
    }

    private static float? LengthOf(ResolvedStyle style, LengthContext lengths,
        ReadOnlySpan<char> name)
    {
        StyleValue? v = style.Value(name);
        if ((v == null) || (v.Kind != StyleValueKind.Length))
        {
            return null;
        }

        return CSSValues.ResolveLengthValue(v.Length, lengths, 0.0f);
    }

    private static float? PercentOf(ResolvedStyle style, ReadOnlySpan<char> name)
    {
        StyleValue? v = style.Value(name);
        if ((v == null) || (v.Kind != StyleValueKind.Length)
            || (v.Length.PercentPart == 0.0f))
        {
            return null;
        }

        return v.Length.PercentPart;
    }
}
