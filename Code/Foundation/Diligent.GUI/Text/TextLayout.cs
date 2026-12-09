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

/// What CSS chooses of a font past its family and size: the families a character the font lacks
/// falls back to, the weight and the style.
public partial class FontSelection
{
}

/// Which way a text's paragraphs run: one way, or (Auto) each as its first strong character reads,
/// one with none as `AutoRightToLeft` says (its node's way).
public partial struct ParagraphDirection
{
}

/// What a run takes when its markup leaves a style unset, and how the lines go.
public partial class TextLayoutStyle
{
}

/// A run's glyphs on one line: positions in layout coordinates, y on the baseline.
public partial class LaidOutGlyphs
{
}

/// One laid-out line.
public partial struct LaidOutLine
{
}

/// A rectangle a part of the text covers, with its run (an icon's, an underline's, a link's).
public partial struct LaidOutBox
{
}

/// A document laid out.
public partial class TextLayout
{
    /// A caret place across a line, for OffsetVisually.
    private partial struct Stop
    {
    }
}

/// The font a run draws in, the faces it falls back to for what that one lacks (the rest of its
/// `font-family` list), and what of its style the face lacks (to synthesize).
public partial struct ResolvedRunFont
{
}

/// The face matching, measuring, bidi and ellipsis steps TextLayout.bf keeps out of the public
/// surface.
internal static partial class TextLayoutDetail
{
    /// The face a family draws a weight and style in, and what of them it must synthesize.
    public partial class FaceChoice
    {
    }

    /// A piece the lines are made of: a word with the spaces after it, an icon, or a break. Its
    /// text is borrowed from its run.
    public partial struct TextPiece
    {
    }

    /// The lines LayOutText makes as it walks its pieces: where the current line starts, how far
    /// across it has come, and where the next line's text starts. Its lists are borrowed.
    public partial struct LineBuilder
    {
    }
}
