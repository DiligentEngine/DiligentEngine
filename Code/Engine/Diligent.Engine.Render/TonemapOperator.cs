using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Engine.Render;

/// Which curve maps the scene's linear light onto the display.
///
/// Its cases are reflected: the MCP scene schema names them for an agent.
[Reflect]
public enum TonemapOperator : uint
{
    /// Clipped outright, which is the honest zero cost option.
    Clamp = 0,

    /// A filmic curve that keeps highlights from going flat as they saturate.
    AgX = 1,
}
