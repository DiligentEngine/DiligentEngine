using Diligent.Core.Reflection;

namespace Diligent.Input;

/// Which mouse axis a binding reads.
///
/// The Beef's [Reflect(.StaticFields)] is gone for the reason given on StickCode. An input map
/// stores the numbers, so the values are the Beef's.
/// REFLECTED so an agent can name its cases: an input map stores the number, and
/// `type_info` over the generated catalog is where a tool reads which case that is.
[Reflect]
public enum MouseAxisCode : uint
{
    DeltaX = 0,
    DeltaY = 1,
    Wheel = 2,
}
