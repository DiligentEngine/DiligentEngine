using Diligent.Core.Reflection;

namespace Diligent.Shell;

/// A gamepad axis. Sticks report -1 to 1; triggers report 0 to 1.
/// REFLECTED so an agent can name its cases: an input map stores the number, and
/// `type_info` over the generated catalog is where a tool reads which case that is.
[Reflect]
public enum GamepadAxis : uint
{
    LeftX,
    LeftY,
    RightX,
    RightY,
    LeftTrigger,
    RightTrigger,
    Count,
}
