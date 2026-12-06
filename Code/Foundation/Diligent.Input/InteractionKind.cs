namespace Diligent.Input;

/// The shape a BUTTON action's press takes.
///
/// A small state machine per action, so a game does not write the same press timing logic for
/// every ability it has.
///
/// The Beef's [Reflect(.StaticFields)] and [Scriptable] are gone: C# reflection is not opt in, so
/// the first has nothing to ask for (trimming is the descriptor generator's job), and the second
/// went with the no-scripting decision.
public enum InteractionKind : byte
{
    /// Plain press and release edges.
    None,

    /// The press fires only once it has been held long enough.
    Hold,

    /// A single frame pulse at RELEASE, and only if the press was short enough.
    Tap,

    /// A single frame pulse on the second press, if it lands soon enough after the first.
    DoubleTap,
}
