using Diligent.Core.Reflection;

namespace Diligent.Engine.Project;

/// How the player's window takes the screen. Its cases are reflected: a settings editor offers them
/// by name.
[Reflect]
public enum WindowMode : byte
{
    /// A normal window of the configured size.
    Windowed,

    /// Exclusive fullscreen at the configured size.
    Fullscreen,

    /// A borderless window covering the whole display, at the display's own size.
    Borderless,
}
