using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Engine.Render;

/// The anti aliasing path, as ONE enum because the two are exclusive: a frame is smoothed
/// spatially or temporally, never both.
///
/// Its cases are reflected: the MCP scene schema names them for an agent.
[Reflect]
public enum AaMode : uint
{
    Off = 0,

    /// Spatial, and cheap.
    FXAA = 1,

    /// Temporal, which needs motion vectors and a history buffer.
    TAA = 2,
}
