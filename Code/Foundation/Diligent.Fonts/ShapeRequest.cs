using System;

namespace Diligent.Fonts;

/// What to shape: text in a list of fonts (a character takes the first font that has its glyph;
/// one no font has takes the first), read in a direction, as a script and a language. The shaper
/// splits the text into runs where the font or the script changes.
///
/// A `ref struct`, because the Beef's fields are a borrowed string view and a borrowed span of
/// fonts and C# will not put a span in an ordinary struct. Nothing stored a request in the Beef
/// either: its spans were just as borrowed, so the restriction costs nothing and states what was
/// already true.
public ref struct ShapeRequest
{
    public ReadOnlySpan<char> Text;

    /// In order of preference. BORROWED.
    public ReadOnlySpan<IFont> Fonts;

    public TextDirection Direction;

    /// An ISO 15924 script tag (ScriptTag("Arab"), ScriptTag("Latn"), ...), 0 to find each run's
    /// from its characters.
    public uint Script;

    /// A BCP 47 language ("sr", "ar"), empty for none: a font may draw some characters as that
    /// language writes them (a Serbian be).
    public ReadOnlySpan<char> Language;

    public float StartX;

    public float StartY;

    /// A request for `text` in `fonts`.
    public ShapeRequest(ReadOnlySpan<char> text, ReadOnlySpan<IFont> fonts)
    {
        Text = text;
        Fonts = fonts;
        Direction = TextDirection.Auto;
    }

    /// An ISO 15924 script tag from its four letters ("Arab" to 'Arab').
    public static uint ScriptTag(ReadOnlySpan<char> letters)
    {
        if (letters.Length != 4)
        {
            return 0;
        }

        return ((uint)(byte)letters[0] << 24) | ((uint)(byte)letters[1] << 16)
            | ((uint)(byte)letters[2] << 8) | (byte)letters[3];
    }
}
