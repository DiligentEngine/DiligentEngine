using System;

namespace Diligent.Shell.Web;

/// Turns a DOM KeyboardEvent.code into a KeyCode.
///
/// `code` is the PHYSICAL key and is layout independent: "KeyW" is the same key whatever the
/// keyboard prints on it, which is what a binding wants. The layout dependent `key` produces
/// characters and belongs to text input instead.
internal static class WebKeyMap
{
    /// Takes a span rather than a string, where the Beef took a `StringView`: the caller has the
    /// decoded characters and nothing here needs to own them.
    public static KeyCode FromDom(ReadOnlySpan<char> code)
    {
        if (code.IsEmpty)
        {
            return KeyCode.Unknown;
        }

        // The runs first, since they are the bulk of the keyboard and cost one compare each.
        if ((code.Length == 4) && code.StartsWith("Key", StringComparison.Ordinal))
        {
            char letter = code[3];
            if ((letter >= 'A') && (letter <= 'Z'))
            {
                return (KeyCode)((uint)KeyCode.A + (uint)(letter - 'A'));
            }
        }

        if ((code.Length == 6) && code.StartsWith("Digit", StringComparison.Ordinal))
        {
            char digit = code[5];
            if ((digit >= '0') && (digit <= '9'))
            {
                return (KeyCode)((uint)KeyCode.Num0 + (uint)(digit - '0'));
            }
        }

        if ((code.Length == 7) && code.StartsWith("Numpad", StringComparison.Ordinal))
        {
            char digit = code[6];
            if ((digit >= '0') && (digit <= '9'))
            {
                return (KeyCode)((uint)KeyCode.Keypad0 + (uint)(digit - '0'));
            }
        }

        // Function keys, one or two digits, F1 through F24.
        if ((code.Length >= 2) && (code[0] == 'F') && (code[1] >= '1') && (code[1] <= '9'))
        {
            int number = code[1] - '0';
            if ((code.Length == 3) && (code[2] >= '0') && (code[2] <= '9'))
            {
                number = (number * 10) + (code[2] - '0');
            }
            else if (code.Length != 2)
            {
                number = 0;
            }

            if ((number >= 1) && (number <= 24))
            {
                return (KeyCode)((uint)KeyCode.F1 + (uint)(number - 1));
            }
        }

        return code switch
        {
            "Space" => KeyCode.Space,
            "Enter" => KeyCode.Return,
            "Escape" => KeyCode.Escape,
            "Backspace" => KeyCode.Backspace,
            "Tab" => KeyCode.Tab,
            "Minus" => KeyCode.Minus,
            "Equal" => KeyCode.Equals,
            "BracketLeft" => KeyCode.LeftBracket,
            "BracketRight" => KeyCode.RightBracket,
            "Backslash" => KeyCode.Backslash,
            "Semicolon" => KeyCode.Semicolon,
            "Quote" => KeyCode.Apostrophe,
            "Backquote" => KeyCode.Grave,
            "Comma" => KeyCode.Comma,
            "Period" => KeyCode.Period,
            "Slash" => KeyCode.Slash,
            "CapsLock" => KeyCode.CapsLock,
            "ArrowRight" => KeyCode.Right,
            "ArrowLeft" => KeyCode.Left,
            "ArrowDown" => KeyCode.Down,
            "ArrowUp" => KeyCode.Up,
            "Insert" => KeyCode.Insert,
            "Home" => KeyCode.Home,
            "PageUp" => KeyCode.PageUp,
            "Delete" => KeyCode.Delete,
            "End" => KeyCode.End,
            "PageDown" => KeyCode.PageDown,
            "ControlLeft" => KeyCode.LeftCtrl,
            "ShiftLeft" => KeyCode.LeftShift,
            "AltLeft" => KeyCode.LeftAlt,
            "MetaLeft" => KeyCode.LeftGui,
            "ControlRight" => KeyCode.RightCtrl,
            "ShiftRight" => KeyCode.RightShift,
            "AltRight" => KeyCode.RightAlt,
            "MetaRight" => KeyCode.RightGui,
            "ContextMenu" => KeyCode.Menu,
            "BrowserBack" => KeyCode.Back,
            "NumpadEnter" => KeyCode.KeypadEnter,
            "NumpadAdd" => KeyCode.KeypadPlus,
            "NumpadSubtract" => KeyCode.KeypadMinus,
            "NumpadMultiply" => KeyCode.KeypadMultiply,
            "NumpadDivide" => KeyCode.KeypadDivide,
            "NumpadDecimal" => KeyCode.KeypadDecimal,
            "PrintScreen" => KeyCode.PrintScreen,
            "ScrollLock" => KeyCode.ScrollLock,
            "Pause" => KeyCode.Pause,
            "NumLock" => KeyCode.NumLock,
            _ => KeyCode.Unknown,
        };
    }

    /// The modifier set a browser event carries. The DOM reports Ctrl, Shift, Alt and Meta
    /// WITHOUT SIDES, so both bits of each pair are set: a binding asking for either side still
    /// answers correctly, and one asking for a specific side cannot be served at all.
    public static KeyModifiers Modifiers(bool ctrl, bool shift, bool alt, bool meta)
    {
        KeyModifiers modifiers = KeyModifiers.None;
        if (ctrl)
        {
            modifiers |= KeyModifiers.Ctrl;
        }

        if (shift)
        {
            modifiers |= KeyModifiers.Shift;
        }

        if (alt)
        {
            modifiers |= KeyModifiers.Alt;
        }

        if (meta)
        {
            modifiers |= KeyModifiers.Gui;
        }

        return modifiers;
    }
}
