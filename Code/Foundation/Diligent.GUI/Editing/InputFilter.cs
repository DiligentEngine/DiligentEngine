using System;

namespace Diligent.GUI;

/// What a text field lets in, one character at a time: everything, digits, hex digits, or a
/// predicate of its own. Typed and pasted text both pass through it.
///
/// Copied from foundation.ui's input filter, and the GUI's own from then on.
///
/// Still a class, though the reason changed: the Beef made it one because it OWNED its predicate
/// and had to delete it. Here the collector owns the predicate, so nothing is deleted on
/// replacement and a caller may keep its own reference to what it passed in.
public sealed class InputFilter
{
    private Func<int, bool>? m_customPredicate;

    public InputFilterMode Mode { get; set; } = InputFilterMode.None;

    /// A filter of digits.
    public static InputFilter Digits() => new InputFilter
    {
        Mode = InputFilterMode.Digits,
    };

    /// A filter of hex digits.
    public static InputFilter HexDigits() => new InputFilter
    {
        Mode = InputFilterMode.HexDigits,
    };

    /// A predicate of its own (the mode becomes Custom).
    ///
    /// The character is an `int` rather than the Beef's `char32`, because a C# `char` is UTF-16
    /// and cannot hold a code point above the basic plane: a filter asked about an emoji would
    /// otherwise see half a surrogate pair. Rune would say it better, and this takes the code
    /// point the text model already carries.
    public void SetCustomFilter(Func<int, bool>? predicate)
    {
        m_customPredicate = predicate;
        Mode = InputFilterMode.Custom;
    }

    /// Whether it lets `c` in.
    public bool Accept(int c) => Mode switch
    {
        InputFilterMode.Digits => (c >= '0') && (c <= '9'),
        InputFilterMode.HexDigits => ((c >= '0') && (c <= '9'))
            || ((c >= 'a') && (c <= 'f')) || ((c >= 'A') && (c <= 'F')),
        InputFilterMode.Custom => m_customPredicate?.Invoke(c) ?? true,

        // None, and anything the enum gains before this switch does.
        _ => true,
    };
}

public enum InputFilterMode
{
    None,
    Digits,
    HexDigits,
    Custom,
}
