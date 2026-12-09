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

public enum KeymapMatch : byte
{
    /// No binding: the keystroke goes on (to navigation).
    None,
    /// The start of a chord: wait for the next keystroke.
    Pending,
    /// A command to run (or an unbinding: an empty command).
    Matched,
}

public partial class ContextPredicate
{
    public enum Op : byte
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
}
