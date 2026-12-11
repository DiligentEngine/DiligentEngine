using Diligent.Core.Reflection;

namespace Diligent.Engine.Project;

/// How the player's window presents its frames. Its cases are reflected: a settings editor offers
/// them by name.
[Reflect]
public enum WindowPresentMode : byte
{
    /// Waits for the display: a frame each refresh at most, no tearing.
    Vsync,

    /// Does not wait: the newest frame shows at the next refresh, no tearing.
    Mailbox,

    /// Does not wait: a frame shows at once, and may tear.
    Immediate,
}
