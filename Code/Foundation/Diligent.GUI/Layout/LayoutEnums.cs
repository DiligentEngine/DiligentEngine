namespace Diligent.GUI;

// The vocabulary a node's layout record is written in. Split out of the Beef's LayoutStyle.bf,
// which held the enums, the value types, the record itself and the slot machinery in one file;
// the four parts are four files here and nothing else about them changed.

/// A length as layout reads it: auto (the content's, or what the container gives), pixels, a
/// percentage of the container's content box, or one of CSS's content sizes. None is a max-width
/// or max-height with no bound.
public enum LayoutLengthKind : byte
{
    Auto,
    Px,
    Percent,
    FitContent,
    MinContent,
    MaxContent,
    None,

    /// Value pixels and PercentPart of the base (a calc() mixing them).
    Calc,
}

/// A bar's or a track's direction (a scrollbar, a tab strip).
public enum Orientation : byte
{
    Horizontal,
    Vertical,
}

/// How a node lays out its children (CSS `display`). A plain container is a flex column.
public enum Display : byte
{
    Flex,
    Grid,

    /// Children over each other in the content box, each aligned on its own.
    Stack,

    /// Children docked to the sides in order, the last filling what remains.
    Dock,

    /// The node and its subtree take no space and draw nothing.
    None,
}

/// In its container's flow, offset after it, or out of it (placed by its insets).
public enum Position : byte
{
    Static,
    Relative,
    Absolute,
}

public enum FlexDirection : byte
{
    Row,
    Column,
    RowReverse,
    ColumnReverse,
}

public enum FlexWrap : byte
{
    NoWrap,
    Wrap,
    WrapReverse,
}

/// Distribution along an axis (justify-content, align-content).
public enum Justify : byte
{
    Start,
    End,
    Center,
    SpaceBetween,
    SpaceAround,
    SpaceEvenly,

    /// align-content's normal: lines share the free space.
    Stretch,
}

/// Placement across an axis (align-items, align-self, justify-items, justify-self). Auto on an
/// item takes the container's.
public enum Align : byte
{
    Auto,
    Start,
    End,
    Center,
    Stretch,
    Baseline,
}

public enum Dock : byte
{
    Fill,
    Left,
    Top,
    Right,
    Bottom,

    /// The inline start: left, or right in right to left.
    Start,

    /// The inline end.
    End,
}

/// Visible draws children outside the box; hidden clips them; scroll and auto clip and scroll
/// (scroll always shows its bar, auto when the content overflows).
public enum Overflow : byte
{
    Visible,
    Hidden,
    Scroll,
    Auto,
}

/// How a scroll moves (CSS's scroll-behavior): at once, or easing to where it is going. A call
/// may ask for either, or for Auto, the node's own (`scroll-behavior: smooth` opts in).
public enum ScrollBehavior : byte
{
    Auto,
    Instant,
    Smooth,
}

/// What a scroller at its end does with the wheel (CSS's overscroll-behavior): passes it to the
/// scroller around it, or keeps it (`contain`, a popup's list that must not scroll the page).
public enum OverscrollBehavior : byte
{
    Auto,
    Contain,
}

/// How thick a scroller's bars are (CSS's scrollbar-width); `none` hides them, the node still
/// scrolling by the wheel, the keys and touch.
public enum ScrollbarWidth : byte
{
    Auto,
    Thin,
    None,
}

/// Whether a scroller's bars stay shown (while it overflows, or always for `overflow: scroll`)
/// or are an overlay that shows while it scrolls or is hovered and then fades.
public enum ScrollbarVisibility : byte
{
    Auto,
    Overlay,
}

/// Where a scroll into view puts what it shows: the least move that shows it, or its start,
/// centre or end at the box's.
public enum ScrollAlign : byte
{
    Nearest,
    Start,
    Center,
    End,
}

/// Whether width and height include the padding and border (the GUI's default, what a UI author
/// means by a 120 pixel button) or are the content's alone, CSS's initial value.
public enum BoxSizing : byte
{
    BorderBox,
    ContentBox,
}

public enum GridAutoFlow : byte
{
    Row,
    Column,
}
