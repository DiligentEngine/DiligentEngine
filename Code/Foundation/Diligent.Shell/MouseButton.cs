using Diligent.Core.Reflection;

namespace Diligent.Shell;

/// REFLECTED so an agent can name its cases: an input map stores the number, and
/// `type_info` over the generated catalog is where a tool reads which case that is.
[Reflect]
public enum MouseButton : uint
{
    Left,
    Middle,
    Right,
    X1,
    X2,

    /// Sizes a backend's button array.
    Count,
}
