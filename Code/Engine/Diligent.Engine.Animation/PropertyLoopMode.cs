using Diligent.Core.Reflection;

namespace Diligent.Engine.Animation;

/// What a property animator does when its clip reaches an end.
[Reflect]
public enum PropertyLoopMode : byte
{
    /// Play through once, then stop.
    Once,

    /// Wrap to the start.
    Loop,

    /// Bounce between the ends.
    PingPong,
}
