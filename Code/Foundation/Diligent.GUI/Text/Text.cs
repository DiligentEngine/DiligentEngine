namespace Diligent.GUI;

// A label's text with its access key marked (`&File`): what it shows (`File`, `&&` an
/// ampersand), the key (the marked character, lower case; 0 for none) and the bytes of the shown
/// text it underlines.
public partial class Mnemonic
{
}

/// Type-ahead: what a list, a tree or an open menu matches as text is typed. The text typed within
/// a second of the last is one prefix; one character typed again cycles through the items starting
/// with it. Typed text, so it follows the keyboard layout and an IME.
public partial class TypeAheadSearch
{
}

public partial class Text
{
    /// A layout laid out at one width.
    private partial class LayoutCache
    {
    }
}
