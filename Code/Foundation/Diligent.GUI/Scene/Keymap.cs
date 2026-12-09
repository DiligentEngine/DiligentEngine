namespace Diligent.GUI;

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
public partial struct Keystroke
{
}

/// What Keymap.bf keeps out of the public surface: the names keys and pad buttons go by.
internal static partial class KeymapDetail
{
    public partial struct NamedCode
    {
    }

    /// Every key with a name of its own: what a binding writes ("pageup", "numpad5") and what a
    /// menu shows ("PgUp", "Numpad 5"). Letters, digits and F1 to F24 are named by rule.
    public partial struct NamedKey
    {
    }
}

/// What one node's key context declares: identifiers ("menu") and key=value pairs
/// ("mode=insert"), separated by spaces. A layer of the stack the focus path builds holds the
/// declarations of every node from the root to there, a deeper value replacing an outer one.
public partial class KeyContextLayer
{
}

// A context predicate: identifiers, `a == b`, `a != b`, `!p`, `p && q`, `p || q`, parentheses,
/// and `p > q` (lowest precedence, after GPUI's): q holds here, inside a context where p held
/// that q did not (a text input inside a menu: "menu > textinput").
public partial class ContextPredicate
{
    private enum Op : byte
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

    private partial class PNode
    {
    }
}

public enum KeymapMatch : byte
{
    /// No binding: the keystroke goes on (to navigation).
    None,
    /// The start of a chord: wait for the next keystroke.
    Pending,
    /// A command to run (or an unbinding: an empty command).
    Matched,
}

public partial class Keymap
{
    private partial class KeyBinding
    {
    }
}
