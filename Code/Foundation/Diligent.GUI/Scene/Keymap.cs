using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// Bindings from keys and gamepad buttons to commands. A binding names a keystroke or a chord
// ("ctrl-s", "ctrl-k ctrl-c", "escape", "pad-east"), a command (empty: the keystroke is unbound
// there) and, optionally, the contexts it applies in as a small predicate over the key contexts
// the focus path declares ("menu", "editor && mode == insert", "!modal"). Each node on the focus
// path may declare a context; a binding matches at the deepest depth whose contexts, root to
// there, satisfy it. Of the bindings for a keystroke, the deepest match wins, then the later
// binding, so a screen's binding beats the GUI's and a later one overrides an earlier.
//
// A context layer owns its text and is copied, a stack repeating its ancestors', so it is a class
// with a deep Set; a stack is a span of them, root first.
//
// A STACK IS A SPAN OF CLASS REFERENCES, which C# allows in a span without making anything a ref
// struct: what the Beef borrowed, this borrows too.

/// A gamepad's buttons as keystrokes take them (the d-pad moves focus, not through bindings).
public enum PadButton : uint
{
    /// A / Cross: activates when unbound.
    South,

    /// B / Circle.
    East,
    West,
    North,
    Start,
    Back,
    LeftShoulder,
    RightShoulder,
}

/// One key with its modifiers, or one gamepad button.
public partial struct Keystroke : IEquatable<Keystroke>
{
    public Keystroke()
    {
    }

    public Keystroke(uint code, uint modifiers, bool pad)
    {
        Code = code;
        Modifiers = modifiers;
        Pad = pad;
    }

    /// A KeyCode, or a PadButton when Pad.
    public uint Code { get; set; }

    public uint Modifiers { get; set; }

    public bool Pad { get; set; }

    public static bool operator ==(Keystroke a, Keystroke b) =>
        (a.Code == b.Code) && (a.Modifiers == b.Modifiers) && (a.Pad == b.Pad);

    public static bool operator !=(Keystroke a, Keystroke b) => !(a == b);

    public readonly bool Equals(Keystroke other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is Keystroke other) && (this == other);

    public override readonly int GetHashCode() => HashCode.Combine(Code, Modifiers, Pad);
}

/// The key context menus and menu bars declare, the commands their keys run there, and the
/// keystroke names. The Beef's free functions and constants, from a static block of its own.
public static class Keys
{
    /// The key context menus and menu bars declare. The arrows run these commands by default,
    /// which a game rebinds like any key; each widget gives a direction its meaning (Left closes a
    /// submenu, moves along a bar, and right to left the bar runs the other way).
    public const string MenuKeyContext = "menu";
    public const string MenuUpCommand = "menu.up";
    public const string MenuDownCommand = "menu.down";
    public const string MenuLeftCommand = "menu.left";
    public const string MenuRightCommand = "menu.right";

    /// Runs the focused item of an open menu (Return and Space by default).
    public const string MenuActivateCommand = "menu.activate";

    /// Back out of where one is: Escape, Back and the pad's East by default. The topmost auto
    /// popup answers it by closing, a modal dialog as its close button does, then whatever handles
    /// it on the focus path.
    public const string BackCommand = "back";

    /// "ctrl-shift-s", "escape", "pad-east": modifiers (ctrl, shift, alt, super) then a key,
    /// joined by '-'; "pad-" names a gamepad button. Null on an unknown name.
    public static Keystroke? ParseKeystroke(ReadOnlySpan<char> text)
    {
        Keystroke stroke = new Keystroke();
        ReadOnlySpan<char> rest = ParseUtil.Trim(text);
        if ((rest.Length > 4) && rest[..4].Equals("pad-", StringComparison.Ordinal))
        {
            ReadOnlySpan<char> padName = rest[4..];
            foreach (KeymapDetail.NamedCode named in KeymapDetail.PadNames)
            {
                if (padName.Equals(named.Name, StringComparison.Ordinal))
                {
                    return new Keystroke(named.Code, 0, true);
                }
            }

            return null;
        }

        while (true)
        {
            int dash = rest.Length;
            for (int i = 0; i < rest.Length; i++)
            {
                if (rest[i] == '-')
                {
                    dash = i;
                    break;
                }
            }

            if (dash == rest.Length)
            {
                break;
            }

            ReadOnlySpan<char> modifier = rest[..dash];
            if (modifier.Equals("ctrl", StringComparison.Ordinal))
            {
                stroke.Modifiers |= Events.KeyModCtrl;
            }
            else if (modifier.Equals("shift", StringComparison.Ordinal))
            {
                stroke.Modifiers |= Events.KeyModShift;
            }
            else if (modifier.Equals("alt", StringComparison.Ordinal))
            {
                stroke.Modifiers |= Events.KeyModAlt;
            }
            else if (modifier.Equals("super", StringComparison.Ordinal))
            {
                stroke.Modifiers |= Events.KeyModSuper;
            }
            else
            {
                return null;
            }

            rest = rest[(dash + 1)..];
        }

        foreach (KeymapDetail.NamedKey named in KeymapDetail.KeyNames)
        {
            if (rest.Equals(named.Name, StringComparison.Ordinal))
            {
                stroke.Code = (uint)named.Code;
                return stroke;
            }
        }

        // A letter, a digit, or f1 to f24.
        if ((rest.Length == 1) && (rest[0] >= 'a') && (rest[0] <= 'z'))
        {
            stroke.Code = (uint)Events.LetterKeys[rest[0] - 'a'];
            return stroke;
        }

        if ((rest.Length == 1) && (rest[0] >= '0') && (rest[0] <= '9'))
        {
            stroke.Code = (uint)KeyCode.Num0 + (uint)(rest[0] - '0');
            return stroke;
        }

        if ((rest.Length >= 2) && (rest.Length <= 3) && (rest[0] == 'f'))
        {
            uint n = 0;
            for (int i = 1; i < rest.Length; i++)
            {
                if ((rest[i] < '0') || (rest[i] > '9'))
                {
                    return null;
                }

                n = (n * 10) + (uint)(rest[i] - '0');
            }

            if ((n >= 1) && (n <= 24))
            {
                stroke.Code = (uint)KeymapDetail.FunctionKey(n);
                return stroke;
            }
        }

        return null;
    }

    /// A keystroke as a binding writes it ("ctrl-shift-s", "numpad5", "pad-north"), appended to
    /// `outText`: what ParseKeystroke reads back, so a rebinding screen saves what it captured.
    /// Nothing for a code with no name.
    public static void KeystrokeName(Keystroke stroke, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (stroke.Pad)
        {
            foreach (KeymapDetail.NamedCode named in KeymapDetail.PadNames)
            {
                if (named.Code == stroke.Code)
                {
                    outText.Append("pad-");
                    outText.Append(named.Name);
                }
            }

            return;
        }

        KeyCode key = (KeyCode)stroke.Code;
        StringBuilder name = new StringBuilder();
        foreach (KeymapDetail.NamedKey named in KeymapDetail.KeyNames)
        {
            if ((named.Code == key) && (named.Code != KeyCode.Return))
            {
                name.Append(named.Name);
                break;
            }
        }

        if (key == KeyCode.Return)
        {
            name.Clear();
            name.Append("enter");
        }

        for (int i = 0; (i < 26) && (name.Length == 0); i++)
        {
            if (Events.LetterKeys[i] == key)
            {
                name.Append((char)('a' + i));
            }
        }

        if ((name.Length == 0) && (stroke.Code >= (uint)KeyCode.Num0)
            && (stroke.Code <= (uint)KeyCode.Num9))
        {
            name.Append((char)('0' + (stroke.Code - (uint)KeyCode.Num0)));
        }

        uint number = KeymapDetail.FunctionKeyNumber(key);
        if ((name.Length == 0) && (number != 0))
        {
            name.Append('f');
            KeymapDetail.AppendNumber(number, name);
        }

        if (name.Length == 0)
        {
            return;
        }

        if ((stroke.Modifiers & Events.KeyModCtrl) != 0)
        {
            outText.Append("ctrl-");
        }

        if ((stroke.Modifiers & Events.KeyModShift) != 0)
        {
            outText.Append("shift-");
        }

        if ((stroke.Modifiers & Events.KeyModAlt) != 0)
        {
            outText.Append("alt-");
        }

        if ((stroke.Modifiers & Events.KeyModSuper) != 0)
        {
            outText.Append("super-");
        }

        outText.Append(name);
    }

    /// A keystroke as a menu shows it, appended to `outText`: "Ctrl+Shift+S", "F10", "Enter",
    /// "Pad East".
    public static void KeystrokeText(Keystroke stroke, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (stroke.Pad)
        {
            outText.Append("Pad ");
            if (stroke.Code < (uint)KeymapDetail.PadTexts.Length)
            {
                outText.Append(KeymapDetail.PadTexts[(int)stroke.Code]);
            }

            return;
        }

        if ((stroke.Modifiers & Events.KeyModCtrl) != 0)
        {
            outText.Append("Ctrl+");
        }

        if ((stroke.Modifiers & Events.KeyModAlt) != 0)
        {
            outText.Append("Alt+");
        }

        if ((stroke.Modifiers & Events.KeyModShift) != 0)
        {
            outText.Append("Shift+");
        }

        if ((stroke.Modifiers & Events.KeyModSuper) != 0)
        {
            outText.Append("Super+");
        }

        KeyCode key = (KeyCode)stroke.Code;
        foreach (KeymapDetail.NamedKey named in KeymapDetail.KeyNames)
        {
            if (named.Code == key)
            {
                outText.Append(named.Text);
                return;
            }
        }

        for (int i = 0; i < 26; i++)
        {
            if (Events.LetterKeys[i] == key)
            {
                outText.Append((char)('A' + i));
                return;
            }
        }

        uint number = KeymapDetail.FunctionKeyNumber(key);
        if ((stroke.Code >= (uint)KeyCode.Num0) && (stroke.Code <= (uint)KeyCode.Num9))
        {
            outText.Append((char)('0' + (stroke.Code - (uint)KeyCode.Num0)));
        }
        else if (number != 0)
        {
            outText.Append('F');
            KeymapDetail.AppendNumber(number, outText);
        }
    }
}

/// What Keymap keeps out of the public surface: the names keys and pad buttons go by.
internal static partial class KeymapDetail
{
    /// Every key with a name of its own: what a binding writes ("pageup", "numpad5") and what a
    /// menu shows ("PgUp", "Numpad 5"). Letters, digits and F1 to F24 are named by rule.
    ///
    /// Return is in here TWICE, as "enter" and as "return", which is why the suite asks for
    /// unique NAMES rather than unique codes, and why KeystrokeName skips Return in the loop and
    /// settles it afterwards: the first spelling has to win and the table's order must not decide
    /// it.
    public static readonly NamedKey[] KeyNames =
    [
        new NamedKey(KeyCode.Return, "enter", "Enter"),
        new NamedKey(KeyCode.Return, "return", "Enter"),
        new NamedKey(KeyCode.Escape, "escape", "Esc"),
        new NamedKey(KeyCode.Backspace, "backspace", "Backspace"),
        new NamedKey(KeyCode.Tab, "tab", "Tab"),
        new NamedKey(KeyCode.Space, "space", "Space"),
        new NamedKey(KeyCode.Delete, "delete", "Del"),
        new NamedKey(KeyCode.Insert, "insert", "Ins"),
        new NamedKey(KeyCode.Home, "home", "Home"),
        new NamedKey(KeyCode.End, "end", "End"),
        new NamedKey(KeyCode.PageUp, "pageup", "PgUp"),
        new NamedKey(KeyCode.PageDown, "pagedown", "PgDn"),
        new NamedKey(KeyCode.Left, "left", "Left"),
        new NamedKey(KeyCode.Right, "right", "Right"),
        new NamedKey(KeyCode.Up, "up", "Up"),
        new NamedKey(KeyCode.Down, "down", "Down"),
        new NamedKey(KeyCode.Minus, "minus", "-"),
        new NamedKey(KeyCode.Equals, "equals", "="),
        new NamedKey(KeyCode.LeftBracket, "leftbracket", "["),
        new NamedKey(KeyCode.RightBracket, "rightbracket", "]"),
        new NamedKey(KeyCode.Backslash, "backslash", "\\"),
        new NamedKey(KeyCode.Semicolon, "semicolon", ";"),
        new NamedKey(KeyCode.Apostrophe, "apostrophe", "'"),
        new NamedKey(KeyCode.Grave, "grave", "`"),
        new NamedKey(KeyCode.Comma, "comma", ","),
        new NamedKey(KeyCode.Period, "period", "."),
        new NamedKey(KeyCode.Slash, "slash", "/"),
        new NamedKey(KeyCode.CapsLock, "capslock", "Caps Lock"),
        new NamedKey(KeyCode.ScrollLock, "scrolllock", "Scroll Lock"),
        new NamedKey(KeyCode.NumLock, "numlock", "Num Lock"),
        new NamedKey(KeyCode.PrintScreen, "printscreen", "Print Screen"),
        new NamedKey(KeyCode.Pause, "pause", "Pause"),
        new NamedKey(KeyCode.Menu, "menu", "Menu"),
        new NamedKey(KeyCode.Back, "back", "Back"),
        new NamedKey(KeyCode.Keypad0, "numpad0", "Numpad 0"),
        new NamedKey(KeyCode.Keypad1, "numpad1", "Numpad 1"),
        new NamedKey(KeyCode.Keypad2, "numpad2", "Numpad 2"),
        new NamedKey(KeyCode.Keypad3, "numpad3", "Numpad 3"),
        new NamedKey(KeyCode.Keypad4, "numpad4", "Numpad 4"),
        new NamedKey(KeyCode.Keypad5, "numpad5", "Numpad 5"),
        new NamedKey(KeyCode.Keypad6, "numpad6", "Numpad 6"),
        new NamedKey(KeyCode.Keypad7, "numpad7", "Numpad 7"),
        new NamedKey(KeyCode.Keypad8, "numpad8", "Numpad 8"),
        new NamedKey(KeyCode.Keypad9, "numpad9", "Numpad 9"),
        new NamedKey(KeyCode.KeypadDivide, "numpaddivide", "Numpad /"),
        new NamedKey(KeyCode.KeypadMultiply, "numpadmultiply", "Numpad *"),
        new NamedKey(KeyCode.KeypadMinus, "numpadminus", "Numpad -"),
        new NamedKey(KeyCode.KeypadPlus, "numpadplus", "Numpad +"),
        new NamedKey(KeyCode.KeypadEnter, "numpadenter", "Numpad Enter"),
        new NamedKey(KeyCode.KeypadDecimal, "numpaddecimal", "Numpad ."),
        new NamedKey(KeyCode.LeftCtrl, "leftctrl", "Left Ctrl"),
        new NamedKey(KeyCode.LeftShift, "leftshift", "Left Shift"),
        new NamedKey(KeyCode.LeftAlt, "leftalt", "Left Alt"),
        new NamedKey(KeyCode.LeftSuper, "leftsuper", "Left Super"),
        new NamedKey(KeyCode.RightCtrl, "rightctrl", "Right Ctrl"),
        new NamedKey(KeyCode.RightShift, "rightshift", "Right Shift"),
        new NamedKey(KeyCode.RightAlt, "rightalt", "Right Alt"),
        new NamedKey(KeyCode.RightSuper, "rightsuper", "Right Super"),
    ];

    public static readonly NamedCode[] PadNames =
    [
        new NamedCode("south", (uint)PadButton.South),
        new NamedCode("east", (uint)PadButton.East),
        new NamedCode("west", (uint)PadButton.West),
        new NamedCode("north", (uint)PadButton.North),
        new NamedCode("start", (uint)PadButton.Start),
        new NamedCode("back", (uint)PadButton.Back),
        new NamedCode("lb", (uint)PadButton.LeftShoulder),
        new NamedCode("rb", (uint)PadButton.RightShoulder),
    ];

    /// By PadButton: what a menu shows.
    public static readonly string[] PadTexts =
        ["South", "East", "West", "North", "Start", "Back", "LB", "RB"];

    /// F1 to F24's place: 1 to 24, or 0 for a key that is none of them.
    public static uint FunctionKeyNumber(KeyCode key)
    {
        uint k = (uint)key;
        if ((k >= (uint)KeyCode.F1) && (k <= (uint)KeyCode.F12))
        {
            return k - (uint)KeyCode.F1 + 1;
        }

        if ((k >= (uint)KeyCode.F13) && (k <= (uint)KeyCode.F24))
        {
            return k - (uint)KeyCode.F13 + 13;
        }

        return 0;
    }

    public static KeyCode FunctionKey(uint number) => (number <= 12)
        ? (KeyCode)((uint)KeyCode.F1 + number - 1)
        : (KeyCode)((uint)KeyCode.F13 + number - 13);

    /// Appends F1 to F24's number.
    public static void AppendNumber(uint n, StringBuilder outText)
    {
        if (n >= 10)
        {
            outText.Append((char)('0' + (n / 10)));
        }

        outText.Append((char)('0' + (n % 10)));
    }

    public partial struct NamedCode
    {
        public NamedCode(string name, uint code)
        {
            Name = name;
            Code = code;
        }

        public string Name { get; }

        public uint Code { get; }
    }

    public partial struct NamedKey
    {
        public NamedKey(KeyCode code, string name, string text)
        {
            Code = code;
            Name = name;
            Text = text;
        }

        public KeyCode Code { get; }

        public string Name { get; }

        public string Text { get; }
    }
}

/// What one node's key context declares: identifiers ("menu") and key=value pairs
/// ("mode=insert"), separated by spaces. A layer of the stack the focus path builds holds the
/// declarations of every node from the root to there, a deeper value replacing an outer one.
public partial class KeyContextLayer
{
    public List<string> Keys { get; } = [];

    /// Parallel to Keys; empty for a bare identifier.
    public List<string> Values { get; } = [];

    public void Set(KeyContextLayer other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Keys.Clear();
        Values.Clear();
        Keys.AddRange(other.Keys);
        Values.AddRange(other.Values);
    }

    public void Declare(ReadOnlySpan<char> declaration)
    {
        List<Range> words = [];
        ParseUtil.SplitTopLevel(declaration, ' ', words);
        foreach (Range at in words)
        {
            ReadOnlySpan<char> word = declaration[at];
            ReadOnlySpan<char> key = word;
            ReadOnlySpan<char> value = default;
            for (int i = 0; i < word.Length; i++)
            {
                if (word[i] == '=')
                {
                    key = word[..i];
                    value = word[(i + 1)..];
                    break;
                }
            }

            bool replaced = false;
            for (int k = 0; k < Keys.Count; k++)
            {
                if (key.Equals(Keys[k], StringComparison.Ordinal))
                {
                    Values[k] = new string(value);
                    replaced = true;
                }
            }

            if (!replaced)
            {
                Keys.Add(new string(key));
                Values.Add(new string(value));
            }
        }
    }

    /// The value `key` is declared with, empty for a bare identifier, or null when it is not
    /// declared at all.
    public string? Find(ReadOnlySpan<char> key)
    {
        for (int k = 0; k < Keys.Count; k++)
        {
            if (key.Equals(Keys[k], StringComparison.Ordinal))
            {
                return Values[k];
            }
        }

        return null;
    }
}

// A context predicate: identifiers, `a == b`, `a != b`, `!p`, `p && q`, `p || q`, parentheses,
// and `p > q` (lowest precedence): q holds here, inside a context where p held that q did not (a
// text input inside a menu: "menu > textinput").
public partial class ContextPredicate
{
    private readonly List<PNode> m_nodes = [];

    /// The text being parsed, cut into tokens: ranges into it, held only while Parse runs. The
    /// Beef kept StringViews here; ranges say the same thing without borrowing the text.
    private readonly List<Range> m_tokens = [];

    private int m_root = -1;

    public bool IsEmpty => m_root == -1;

    /// Parses `text`; false, and matching nothing, when it does not parse. Empty text matches
    /// everywhere.
    public bool Parse(ReadOnlySpan<char> text)
    {
        m_nodes.Clear();
        m_tokens.Clear();
        m_root = -1;
        if (ParseUtil.Trim(text).Length == 0)
        {
            return true;
        }

        try
        {
            if (!Tokenize(text))
            {
                return false;
            }

            int at = 0;
            m_root = ParseInside(text, ref at);
            if ((m_root < 0) || (at != m_tokens.Count))
            {
                // Malformed: matches nothing.
                m_root = -2;
                return false;
            }

            return true;
        }
        finally
        {
            m_tokens.Clear();
        }
    }

    /// Whether it holds at layer `depth` of `stack`, root first.
    public bool Eval(ReadOnlySpan<KeyContextLayer> stack, int depth)
    {
        if (m_root == -1)
        {
            return true;
        }

        return (m_root >= 0) && (depth < stack.Length) && EvalNode(m_root, stack, depth);
    }

    /// Whether it holds in one layer alone, nothing around it.
    public bool Eval(KeyContextLayer layer)
    {
        KeyContextLayer[] one = [layer];
        return Eval(one, 0);
    }

    private bool Tokenize(ReadOnlySpan<char> text)
    {
        int i = 0;
        static bool Two(ReadOnlySpan<char> t, int at, string op) =>
            (at + 1 < t.Length) && (t[at] == op[0]) && (t[at + 1] == op[1]);

        while (i < text.Length)
        {
            char c = text[i];
            if ((c == ' ') || (c == '\t'))
            {
                i++;
                continue;
            }

            if (Two(text, i, "&&") || Two(text, i, "||") || Two(text, i, "==")
                || Two(text, i, "!="))
            {
                m_tokens.Add(new Range(i, i + 2));
                i += 2;
                continue;
            }

            if ((c == '!') || (c == '(') || (c == ')') || (c == '>'))
            {
                m_tokens.Add(new Range(i, i + 1));
                i++;
                continue;
            }

            int start = i;
            while ((i < text.Length)
                && (((text[i] >= 'a') && (text[i] <= 'z'))
                    || ((text[i] >= 'A') && (text[i] <= 'Z'))
                    || ((text[i] >= '0') && (text[i] <= '9')) || (text[i] == '_')
                    || (text[i] == '-') || (text[i] == '.')))
            {
                i++;
            }

            if (i == start)
            {
                return false;
            }

            m_tokens.Add(new Range(start, i));
        }

        return true;
    }

    private bool Is(ReadOnlySpan<char> text, int at, string token) =>
        (at < m_tokens.Count) && text[m_tokens[at]].Equals(token, StringComparison.Ordinal);

    private int Add(ContextPredicateOp kind, ReadOnlySpan<char> a, ReadOnlySpan<char> b, int left,
        int right)
    {
        m_nodes.Add(new PNode
        {
            Kind = kind,
            A = new string(a),
            B = new string(b),
            Left = left,
            Right = right,
        });
        return m_nodes.Count - 1;
    }

    private int ParseInside(ReadOnlySpan<char> text, ref int at)
    {
        int left = ParseOr(text, ref at);
        while ((left >= 0) && Is(text, at, ">"))
        {
            at++;
            int right = ParseOr(text, ref at);
            if (right < 0)
            {
                return -1;
            }

            left = Add(ContextPredicateOp.Inside, default, default, left, right);
        }

        return left;
    }

    private int ParseOr(ReadOnlySpan<char> text, ref int at)
    {
        int left = ParseAnd(text, ref at);
        while ((left >= 0) && Is(text, at, "||"))
        {
            at++;
            int right = ParseAnd(text, ref at);
            if (right < 0)
            {
                return -1;
            }

            left = Add(ContextPredicateOp.Or, default, default, left, right);
        }

        return left;
    }

    private int ParseAnd(ReadOnlySpan<char> text, ref int at)
    {
        int left = ParseUnary(text, ref at);
        while ((left >= 0) && Is(text, at, "&&"))
        {
            at++;
            int right = ParseUnary(text, ref at);
            if (right < 0)
            {
                return -1;
            }

            left = Add(ContextPredicateOp.And, default, default, left, right);
        }

        return left;
    }

    private int ParseUnary(ReadOnlySpan<char> text, ref int at)
    {
        if (Is(text, at, "!"))
        {
            at++;
            int inner = ParseUnary(text, ref at);
            return (inner < 0) ? -1 : Add(ContextPredicateOp.Not, default, default, inner, -1);
        }

        if (Is(text, at, "("))
        {
            at++;
            int inner = ParseInside(text, ref at);
            if ((inner < 0) || !Is(text, at, ")"))
            {
                return -1;
            }

            at++;
            return inner;
        }

        if ((at >= m_tokens.Count) || Is(text, at, ")") || Is(text, at, "&&")
            || Is(text, at, "||") || Is(text, at, "==") || Is(text, at, "!=")
            || Is(text, at, ">"))
        {
            return -1;
        }

        ReadOnlySpan<char> name = text[m_tokens[at++]];
        if (Is(text, at, "==") || Is(text, at, "!="))
        {
            ContextPredicateOp op = Is(text, at, "==")
                ? ContextPredicateOp.Equal
                : ContextPredicateOp.NotEqual;
            at++;
            if (at >= m_tokens.Count)
            {
                return -1;
            }

            ReadOnlySpan<char> value = text[m_tokens[at++]];
            return Add(op, name, value, -1, -1);
        }

        return Add(ContextPredicateOp.Identifier, name, default, -1, -1);
    }

    private bool EvalNode(int index, ReadOnlySpan<KeyContextLayer> stack, int depth)
    {
        PNode n = m_nodes[index];
        KeyContextLayer layer = stack[depth];
        switch (n.Kind)
        {
            case ContextPredicateOp.Identifier:
                return layer.Find(n.A) != null;

            case ContextPredicateOp.Equal:
                string? equal = layer.Find(n.A);
                return (equal != null) && string.Equals(equal, n.B, StringComparison.Ordinal);

            case ContextPredicateOp.NotEqual:
                string? other = layer.Find(n.A);
                return (other == null) || !string.Equals(other, n.B, StringComparison.Ordinal);

            case ContextPredicateOp.Not:
                return !EvalNode(n.Left, stack, depth);

            case ContextPredicateOp.And:
                return EvalNode(n.Left, stack, depth) && EvalNode(n.Right, stack, depth);

            case ContextPredicateOp.Or:
                return EvalNode(n.Left, stack, depth) || EvalNode(n.Right, stack, depth);

            case ContextPredicateOp.Inside:
                // The inner holds here, and an outer layer has the outer context without the
                // inner.
                if (!EvalNode(n.Right, stack, depth))
                {
                    return false;
                }

                for (int outer = depth - 1; outer >= 0; outer--)
                {
                    if (EvalNode(n.Left, stack, outer) && !EvalNode(n.Right, stack, outer))
                    {
                        return true;
                    }
                }

                return false;

            default:
                return false;
        }
    }

    private partial class PNode
    {
        public ContextPredicateOp Kind { get; set; }

        /// An identifier; or the key of a comparison.
        public string A { get; set; } = string.Empty;

        /// A comparison's value.
        public string B { get; set; } = string.Empty;

        public int Left { get; set; } = -1;

        public int Right { get; set; } = -1;
    }
}

/// The predicate's operators. The Beef nested this enum inside ContextPredicate as a private Op;
/// a nested private enum cannot be named in the signature of a private method of the same class
/// in C# without the file reading worse, and CA1034 asks that nested types not be public, so it
/// sits here at namespace scope, internal.
internal enum ContextPredicateOp : byte
{
    Identifier,
    Equal,
    NotEqual,
    Not,
    And,
    Or,

    /// Left > Right.
    Inside,
}

public enum KeymapMatch : byte
{
    /// No binding: the keystroke goes on, to navigation.
    None,

    /// The start of a chord: wait for the next keystroke.
    Pending,

    /// A command to run, or an unbinding, which is an empty command.
    Matched,
}

public partial class Keymap
{
    private readonly List<KeyBinding> m_bindings = [];

    /// A binding added: shortcut text follows.
    private readonly Observable m_changed = new Observable();

    public int BindingCount => m_bindings.Count;

    /// Binds `keys` (a keystroke, or a chord of them separated by spaces) to `command` where
    /// `context` holds (empty: everywhere); an empty command unbinds the keys there. False when
    /// the keys or the context do not parse.
    public bool Bind(ReadOnlySpan<char> keys, ReadOnlySpan<char> command,
        ReadOnlySpan<char> context = default)
    {
        KeyBinding binding = new KeyBinding();
        List<Range> parts = [];
        ParseUtil.SplitTopLevel(keys, ' ', parts);
        foreach (Range at in parts)
        {
            Keystroke? stroke = Keys.ParseKeystroke(keys[at]);
            if (!stroke.HasValue)
            {
                return false;
            }

            binding.Sequence.Add(stroke.Value);
        }

        if ((binding.Sequence.Count == 0) || !binding.Context.Parse(context))
        {
            return false;
        }

        binding.Command = new string(command);
        binding.ContextText = new string(ParseUtil.Trim(context));
        m_bindings.Add(binding);
        m_changed.Notify();
        return true;
    }

    /// Binds one keystroke, made rather than parsed, as from an input map, to `command` where
    /// `context` holds; false when the context does not parse.
    public bool Bind(Keystroke stroke, ReadOnlySpan<char> command,
        ReadOnlySpan<char> context = default)
    {
        KeyBinding binding = new KeyBinding();
        binding.Sequence.Add(stroke);
        if (!binding.Context.Parse(context))
        {
            return false;
        }

        binding.Command = new string(command);
        binding.ContextText = new string(ParseUtil.Trim(context));
        m_bindings.Add(binding);
        m_changed.Notify();
        return true;
    }

    /// Binds `keys` to `command` where `context` holds in place of the keys bound to it there
    /// before, by a Bind or Rebind with the same context: those keys no longer run it, as a user's
    /// shortcut setting does, where a Bind adds and the old key still works. False when the keys
    /// or the context do not parse, and nothing changes then.
    public bool Rebind(ReadOnlySpan<char> keys, ReadOnlySpan<char> command,
        ReadOnlySpan<char> context = default)
    {
        ContextPredicate check = new ContextPredicate();
        if (!check.Parse(context))
        {
            return false;
        }

        List<Range> parts = [];
        ParseUtil.SplitTopLevel(keys, ' ', parts);
        foreach (Range at in parts)
        {
            if (!Keys.ParseKeystroke(keys[at]).HasValue)
            {
                return false;
            }
        }

        UnbindCommand(command, context);
        return Bind(keys, command, context);
    }

    /// Takes away the keys bound to `command` where `context` holds, by a Bind with the same
    /// context: how many bindings went. Other commands on those keys keep them.
    public int UnbindCommand(ReadOnlySpan<char> command, ReadOnlySpan<char> context = default)
    {
        ReadOnlySpan<char> contextText = ParseUtil.Trim(context);
        int removed = 0;
        for (int i = m_bindings.Count - 1; i >= 0; i--)
        {
            if (command.Equals(m_bindings[i].Command, StringComparison.Ordinal)
                && contextText.Equals(m_bindings[i].ContextText, StringComparison.Ordinal))
            {
                m_bindings.RemoveAt(i);
                removed++;
            }
        }

        if (removed != 0)
        {
            m_changed.Notify();
        }

        return removed;
    }

    /// The keys bound to `command` as a menu shows them ("Ctrl+S", a chord's strokes spaced), from
    /// the latest binding to it, the one that wins a tie, appended to `outText`; nothing when
    /// none. A read a binding follows: a rebinding changes it.
    public void ShortcutText(ReadOnlySpan<char> command, StringBuilder outText) =>
        ShortcutText(command, default, outText);

    /// The keys that run `command` where the context `stack` holds (root first; a menu item's
    /// own), appended to `outText`: the binding a keystroke there would match, so a shortcut shown
    /// is one that works there. With an empty stack, any binding, the last first.
    public void ShortcutText(ReadOnlySpan<char> command, ReadOnlySpan<KeyContextLayer> stack,
        StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        m_changed.Track();
        KeyBinding? chosen = null;
        int bestDepth = -2;
        for (int i = m_bindings.Count - 1; i >= 0; i--)
        {
            KeyBinding b = m_bindings[i];
            if (!command.Equals(b.Command, StringComparison.Ordinal))
            {
                continue;
            }

            int depth = (stack.Length == 0) ? -1 : MatchDepth(b, stack);

            // Deeper wins; at a tie, the later binding, which is met first here.
            if (depth > bestDepth)
            {
                bestDepth = depth;
                chosen = b;
            }
        }

        if (chosen == null)
        {
            return;
        }

        for (int k = 0; k < chosen.Sequence.Count; k++)
        {
            if (k > 0)
            {
                outText.Append(' ');
            }

            Keys.KeystrokeText(chosen.Sequence[k], outText);
        }
    }

    /// The binding `typed` is whole for in `stack`, none longer considered: what a chord cut short
    /// (timed out, or broken off by a key that continues no binding) runs, its command set into
    /// `command`. False when none.
    public bool MatchWhole(ReadOnlySpan<Keystroke> typed, ReadOnlySpan<KeyContextLayer> stack,
        StringBuilder command)
    {
        ArgumentNullException.ThrowIfNull(command);

        int bestDepth = -2;
        KeyBinding? best = null;
        foreach (KeyBinding binding in m_bindings)
        {
            if (binding.Sequence.Count != typed.Length)
            {
                continue;
            }

            bool same = true;
            for (int i = 0; (i < typed.Length) && same; i++)
            {
                same = binding.Sequence[i] == typed[i];
            }

            if (!same)
            {
                continue;
            }

            int depth = MatchDepth(binding, stack);
            if ((depth >= -1) && (depth >= bestDepth))
            {
                bestDepth = depth;
                best = binding;
            }
        }

        if ((best == null) || (best.Command.Length == 0))
        {
            return false;
        }

        command.Clear();
        command.Append(best.Command);
        return true;
    }

    /// Matches what was typed, a chord so far, against the bindings in the context `stack`, root
    /// first. On Matched, `command` is set to the winner's, empty for an unbinding.
    public KeymapMatch Match(ReadOnlySpan<Keystroke> typed, ReadOnlySpan<KeyContextLayer> stack,
        StringBuilder command)
    {
        ArgumentNullException.ThrowIfNull(command);

        int bestDepth = -2;
        KeyBinding? best = null;
        bool pending = false;
        foreach (KeyBinding binding in m_bindings)
        {
            if (binding.Sequence.Count < typed.Length)
            {
                continue;
            }

            bool prefix = true;
            for (int i = 0; i < typed.Length; i++)
            {
                if (binding.Sequence[i] != typed[i])
                {
                    prefix = false;
                    break;
                }
            }

            if (!prefix)
            {
                continue;
            }

            int depth = MatchDepth(binding, stack);
            if (depth < -1)
            {
                // Its context does not hold at the focus.
                continue;
            }

            if (binding.Sequence.Count > typed.Length)
            {
                pending = true;
                continue;
            }

            // Deeper wins; at a tie, the later binding.
            if (depth >= bestDepth)
            {
                bestDepth = depth;
                best = binding;
            }
        }

        if (pending && ((best == null) || (bestDepth < 0)))
        {
            // A chord may follow; a contextual full match still wins.
            return KeymapMatch.Pending;
        }

        if (best == null)
        {
            return KeymapMatch.None;
        }

        command.Clear();
        command.Append(best.Command);
        return KeymapMatch.Matched;
    }

    /// How deep the binding's context sits: it must hold at the focus, the deepest layer, which
    /// carries every context declared above it, and its depth is the shallowest layer from which
    /// it holds all the way down. A layer repeats its ancestors' contexts, so "game" set on the
    /// screen holds at the menu's layer too, yet it sits at the screen's depth and the menu's own
    /// bindings outrank it. -1 for a binding with no context, the least specific; -2 when its
    /// context does not hold at the focus.
    private static int MatchDepth(KeyBinding binding, ReadOnlySpan<KeyContextLayer> stack)
    {
        if (binding.Context.IsEmpty)
        {
            return -1;
        }

        if ((stack.Length == 0) || !binding.Context.Eval(stack, stack.Length - 1))
        {
            return -2;
        }

        int depth = stack.Length - 1;
        while ((depth > 0) && binding.Context.Eval(stack, depth - 1))
        {
            depth--;
        }

        return depth;
    }

    private partial class KeyBinding
    {
        public List<Keystroke> Sequence { get; } = [];

        public string Command { get; set; } = string.Empty;

        public ContextPredicate Context { get; } = new ContextPredicate();

        /// As written, so a Rebind finds the bindings it replaces.
        public string ContextText { get; set; } = string.Empty;
    }
}
