namespace Diligent.GUI;

public enum TextHAlign
{
    Left,
    Center,
    Right,
    /// The line's start: left, or right in a right-to-left paragraph.
    Start,
    /// The line's end.
    End,
}

public enum TextVAlign
{
    Top,
    Middle,
    Bottom,
}

/// CSS's white-space: whether spaces and line breaks collapse, and whether lines wrap.
public enum TextWhiteSpace : byte
{
    /// Collapse; wrap.
    Normal,
    /// Collapse; one line unless the text breaks it.
    NoWrap,
    /// Keep; break only where the text does.
    Pre,
    /// Keep; wrap.
    PreWrap,
}

/// CSS's text-overflow, with the GUI's start and middle ellipses (for paths).
public enum TextOverflow : byte
{
    Clip,
    /// "Long text that…"
    Ellipsis,
    /// "…the end of it"
    EllipsisStart,
    /// "/home/…/file.txt"
    EllipsisMiddle,
}
