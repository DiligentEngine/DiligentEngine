using System;

namespace Diligent.GUI;

// A sheet's keywords read as the layout's enumerations.
//
// THIS IS THE FIRST STAGE OF StyleApplier.bf: the keyword readers and the url() unwrapper. The
// rest of that file, ApplyStyle itself and the box, grid and reflected-property work it leans on,
// is still to come, so StyleApplier.bf stays.
//
// AN UNKNOWN KEYWORD IS null, NEVER A DEFAULT. Every reader here returns a nullable and the caller
// decides, which is what lets a sheet's misspelling leave a property at whatever the node already
// had rather than silently resetting it to the first enumerator.
//
// SEVERAL KEYWORDS DELIBERATELY SHARE AN ANSWER, and each is a CSS fact rather than an oversight:
// `block` lays out as flex, since this engine has no block flow; `clip` behaves as hidden, lacking
// a separate no-scroll clip; `none` for overscroll behaves as contain, both stopping the chain;
// `flex-start` and `flex-end` are the older spellings of start and end; `normal` means stretch for
// both justification and alignment.

internal static partial class StyleApplierDetail
{
    public static readonly string[] BorderWidths =
    [
        "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
    ];

    public static readonly string[] BorderStyles =
    [
        "border-top-style", "border-right-style", "border-bottom-style", "border-left-style",
    ];

    public static readonly string[] BorderColors =
    [
        "border-top-color", "border-right-color", "border-bottom-color", "border-left-color",
    ];

    public static readonly string[] BorderRadii =
    [
        "border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius",
        "border-bottom-left-radius",
    ];

    public static LayoutLength LayoutKeyword(ReadOnlySpan<char> k)
    {
        if (k.Equals("fit-content", StringComparison.Ordinal))
        {
            return new LayoutLength(LayoutLengthKind.FitContent, 0.0f);
        }

        if (k.Equals("min-content", StringComparison.Ordinal))
        {
            return new LayoutLength(LayoutLengthKind.MinContent, 0.0f);
        }

        if (k.Equals("max-content", StringComparison.Ordinal))
        {
            return new LayoutLength(LayoutLengthKind.MaxContent, 0.0f);
        }

        if (k.Equals("none", StringComparison.Ordinal))
        {
            return LayoutLength.None();
        }

        return new LayoutLength();
    }

    /// `block` lays out as flex: this engine has no block flow. See the file comment.
    public static Display? DisplayNamed(ReadOnlySpan<char> k) => k switch
    {
        "flex" => Display.Flex,
        "grid" => Display.Grid,
        "stack" => Display.Stack,
        "dock" => Display.Dock,
        "none" => Display.None,
        "block" => Display.Flex,
        _ => null,
    };

    public static Position? PositionNamed(ReadOnlySpan<char> k) => k switch
    {
        "static" => Position.Static,
        "relative" => Position.Relative,
        "absolute" => Position.Absolute,
        _ => null,
    };

    public static BoxSizing? BoxSizingNamed(ReadOnlySpan<char> k) => k switch
    {
        "border-box" => BoxSizing.BorderBox,
        "content-box" => BoxSizing.ContentBox,
        _ => null,
    };

    /// `clip` behaves as hidden: there is no separate no-scroll clip. See the file comment.
    public static Overflow? OverflowNamed(ReadOnlySpan<char> k) => k switch
    {
        "visible" => Overflow.Visible,
        "hidden" => Overflow.Hidden,
        "clip" => Overflow.Hidden,
        "scroll" => Overflow.Scroll,
        "auto" => Overflow.Auto,
        _ => null,
    };

    public static ScrollBehavior? ScrollBehaviorNamed(ReadOnlySpan<char> k) => k switch
    {
        "auto" => ScrollBehavior.Auto,
        "smooth" => ScrollBehavior.Smooth,
        _ => null,
    };

    /// `none` behaves as contain: both stop the scroll chain. See the file comment.
    public static OverscrollBehavior? OverscrollBehaviorNamed(ReadOnlySpan<char> k) => k switch
    {
        "auto" => OverscrollBehavior.Auto,
        "contain" => OverscrollBehavior.Contain,
        "none" => OverscrollBehavior.Contain,
        _ => null,
    };

    public static ScrollbarWidth? ScrollbarWidthNamed(ReadOnlySpan<char> k) => k switch
    {
        "auto" => ScrollbarWidth.Auto,
        "thin" => ScrollbarWidth.Thin,
        "none" => ScrollbarWidth.None,
        _ => null,
    };

    public static ScrollbarVisibility? ScrollbarVisibilityNamed(ReadOnlySpan<char> k) => k switch
    {
        "auto" => ScrollbarVisibility.Auto,
        "overlay" => ScrollbarVisibility.Overlay,
        _ => null,
    };

    public static FlexDirection? DirectionNamed(ReadOnlySpan<char> k) => k switch
    {
        "row" => FlexDirection.Row,
        "column" => FlexDirection.Column,
        "row-reverse" => FlexDirection.RowReverse,
        "column-reverse" => FlexDirection.ColumnReverse,
        _ => null,
    };

    public static FlexWrap? WrapNamed(ReadOnlySpan<char> k) => k switch
    {
        "nowrap" => FlexWrap.NoWrap,
        "wrap" => FlexWrap.Wrap,
        "wrap-reverse" => FlexWrap.WrapReverse,
        _ => null,
    };

    /// `flex-start` and `flex-end` are the older spellings, `normal` means stretch. See the file
    /// comment.
    public static Justify? JustifyNamed(ReadOnlySpan<char> k) => k switch
    {
        "start" or "flex-start" => Justify.Start,
        "end" or "flex-end" => Justify.End,
        "center" => Justify.Center,
        "space-between" => Justify.SpaceBetween,
        "space-around" => Justify.SpaceAround,
        "space-evenly" => Justify.SpaceEvenly,
        "stretch" or "normal" => Justify.Stretch,
        _ => null,
    };

    public static Align? AlignNamed(ReadOnlySpan<char> k) => k switch
    {
        "auto" => Align.Auto,
        "start" or "flex-start" => Align.Start,
        "end" or "flex-end" => Align.End,
        "center" => Align.Center,
        "stretch" or "normal" => Align.Stretch,
        "baseline" => Align.Baseline,
        _ => null,
    };

    public static GridAutoFlow? AutoFlowNamed(ReadOnlySpan<char> k) => k switch
    {
        "row" => GridAutoFlow.Row,
        "column" => GridAutoFlow.Column,
        _ => null,
    };

    public static Dock? DockNamed(ReadOnlySpan<char> k) => k switch
    {
        "fill" => Dock.Fill,
        "left" => Dock.Left,
        "top" => Dock.Top,
        "right" => Dock.Right,
        "bottom" => Dock.Bottom,
        "start" => Dock.Start,
        "end" => Dock.End,
        _ => null,
    };
}

/// The style applier: a resolved style's typed values written onto a node.
public static partial class StyleApplier
{
    /// Strips a CSS url(...) wrapper, and any quotes, to the inner resource name; returns the
    /// value unchanged when it is not a url() form.
    public static ReadOnlySpan<char> ParseUrl(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> v = ParseUtil.Trim(value);
        if ((v.Length >= 5) && v[..4].Equals("url(", StringComparison.Ordinal)
            && (v[^1] == ')'))
        {
            v = ParseUtil.Trim(v[4..^1]);
        }

        if ((v.Length >= 2) && ((v[0] == '"') || (v[0] == '\'')) && (v[^1] == v[0]))
        {
            v = v[1..^1];
        }

        return v;
    }
}
