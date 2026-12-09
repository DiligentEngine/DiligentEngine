using System;
using System.Runtime.CompilerServices;

namespace Diligent.GUI;

/// The properties a sheet may set through a node's setters, one bit each: code that sets one
/// makes it its own, as CSS's inline style, and the sheet leaves it be (Node pins it).
public enum StyleSlot : uint
{
    SlotOpacity,
    SlotPaddingTop,
    SlotPaddingRight,
    SlotPaddingBottom,
    SlotPaddingLeft,
    SlotMarginTop,
    SlotMarginRight,
    SlotMarginBottom,
    SlotMarginLeft,
    SlotWidth,
    SlotHeight,
    SlotMinWidth,
    SlotMinHeight,
    SlotMaxWidth,
    SlotMaxHeight,
    SlotTop,
    SlotRight,
    SlotBottom,
    SlotLeft,
    SlotFlexBasis,
    SlotFlexGrow,
    SlotFlexShrink,
    SlotOrder,
    SlotZIndex,
    SlotRowGap,
    SlotColumnGap,
    SlotDisplay,
    SlotPosition,
    SlotBoxSizing,
    SlotOverflowX,
    SlotOverflowY,
    SlotFlexDirection,
    SlotFlexWrap,
    SlotJustifyContent,
    SlotAlignContent,
    SlotAlignItems,
    SlotJustifyItems,
    SlotAlignSelf,
    SlotJustifySelf,
    SlotGridAutoFlow,
    SlotDock,
    SlotGridTemplateColumns,
    SlotGridTemplateRows,
    SlotGridAutoRows,
    SlotGridAutoColumns,
    SlotGridColumn,
    SlotGridRow,
    SlotScrollBehavior,
    SlotOverscrollBehavior,
    SlotScrollbarWidth,
    SlotScrollbarVisibility,
    SlotEnabled,
    SlotVisibility,
    SlotColor,
    SlotFontFamily,
    SlotFontSize,
    SlotTextAlign,
    SlotVerticalAlign,
    SlotWhiteSpace,
    SlotLineHeight,
    SlotLetterSpacing,
    SlotDirection,
    SlotFontWeight,
    SlotFontStyle,
    SlotOverflowWrap,
    SlotAspectRatio,
    SlotCount,
}

/// The two words a StyleSlotSet is, as an inline array so the set stays one value.
[InlineArray(StyleSlotSet.WordCount)]
public struct SlotWords
{
    private ulong m_element;
}

/// A set of StyleSlots: what code pinned, what a change touched. Two words: the slots pass 64.
public struct StyleSlotSet : IEquatable<StyleSlotSet>
{
    public const int WordCount = 2;

    public SlotWords Words;

    public StyleSlotSet()
    {
    }

    public StyleSlotSet(ulong low, ulong high)
    {
        Words[0] = low;
        Words[1] = high;
    }

    /// Whether any slot is in it.
    public readonly bool Any => (Words[0] | Words[1]) != 0;

    public static StyleSlotSet operator |(StyleSlotSet a, StyleSlotSet b) =>
        new StyleSlotSet(a.Words[0] | b.Words[0], a.Words[1] | b.Words[1]);

    public static StyleSlotSet operator &(StyleSlotSet a, StyleSlotSet b) =>
        new StyleSlotSet(a.Words[0] & b.Words[0], a.Words[1] & b.Words[1]);

    public static StyleSlotSet operator ~(StyleSlotSet a) =>
        new StyleSlotSet(~a.Words[0], ~a.Words[1]);

    public static bool operator ==(StyleSlotSet a, StyleSlotSet b) =>
        (a.Words[0] == b.Words[0]) && (a.Words[1] == b.Words[1]);

    public static bool operator !=(StyleSlotSet a, StyleSlotSet b) => !(a == b);

    public readonly bool Has(StyleSlot slot) =>
        (Words[(int)slot / 64] & (1UL << ((int)slot % 64))) != 0;

    public readonly bool Equals(StyleSlotSet other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is StyleSlotSet other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Words[0], Words[1]);
}

/// The slot helpers the Beef kept as free functions in a `static { }` block, gathered under a
/// type because C# has none.
public static class StyleSlots
{
    /// The longhand each slot is, in slot order.
    private static readonly string[] SlotNames =
    [
        "opacity",
        "padding-top", "padding-right", "padding-bottom", "padding-left",
        "margin-top", "margin-right", "margin-bottom", "margin-left",
        "width", "height", "min-width", "min-height", "max-width", "max-height",
        "top", "right", "bottom", "left",
        "flex-basis", "flex-grow", "flex-shrink", "order", "z-index", "row-gap", "column-gap",
        "display", "position", "box-sizing", "overflow-x", "overflow-y",
        "flex-direction", "flex-wrap", "justify-content", "align-content", "align-items",
        "justify-items", "align-self", "justify-self", "grid-auto-flow", "dock",
        "grid-template-columns", "grid-template-rows", "grid-auto-rows", "grid-auto-columns",
        "grid-column", "grid-row",
        "scroll-behavior", "overscroll-behavior", "scrollbar-width", "scrollbar-visibility",
        "enabled", "visibility",
        "color", "font-family", "font-size", "text-align", "vertical-align",
        "white-space", "line-height", "letter-spacing",
        "direction",
        "font-weight", "font-style", "overflow-wrap",
        "aspect-ratio",
    ];

    /// The set holding `slot` alone.
    public static StyleSlotSet SlotBit(StyleSlot slot)
    {
        StyleSlotSet set = new StyleSlotSet();
        set.Words[(int)slot / 64] = 1UL << ((int)slot % 64);
        return set;
    }

    /// The longhand a slot is, as a sheet names it (the inspector's "set by code").
    public static string StyleSlotProperty(StyleSlot slot) => SlotNames[(int)slot];
}
