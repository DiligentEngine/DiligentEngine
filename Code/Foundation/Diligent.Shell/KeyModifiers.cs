using System;

namespace Diligent.Shell;

/// The modifier keys and locks held when an input event was produced.
///
/// Left and right are distinct bits, with Shift, Ctrl, Alt and Gui as the pairs, so a binding can
/// ask either "any shift" or "the right one specifically".
///
/// [Flags] is what gives C# the bitwise operators the Beef declared on the enum itself.
[Flags]
public enum KeyModifiers : uint
{
    None = 0,
    LeftShift = 1,
    RightShift = 2,
    LeftCtrl = 4,
    RightCtrl = 8,
    LeftAlt = 16,
    RightAlt = 32,
    LeftGui = 64,
    RightGui = 128,
    NumLock = 256,
    CapsLock = 512,
    ScrollLock = 1024,

    Shift = LeftShift | RightShift,
    Ctrl = LeftCtrl | RightCtrl,
    Alt = LeftAlt | RightAlt,
    Gui = LeftGui | RightGui,
}

/// Beef declares methods on an enum; C# cannot, so the one method KeyModifiers had is an
/// extension and every call site reads exactly as it did.
public static class KeyModifiersExtensions
{
    /// Whether ANY bit of flag is set.
    ///
    /// This, not the built in HasFlag, is what "is a shift held" actually asks: Shift is both
    /// shift bits, and HasFlag requires every bit of its argument, so it answers false for Shift
    /// while the left one alone is down.
    public static bool HasAny(this KeyModifiers modifiers, KeyModifiers flag) =>
        ((uint)modifiers & (uint)flag) != 0;
}
