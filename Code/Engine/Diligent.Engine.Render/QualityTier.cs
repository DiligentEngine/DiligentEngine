using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Engine.Render;

/// How much an effect may cost on a quality level. Off turns the effect off whatever a scene
/// asks; Low to High set its samples, steps or resolution. A tier never turns an effect on: a
/// scene without AO has none at High.
///
/// Its cases are reflected: the MCP tools name them for an agent.
[Reflect]
public enum QualityTier : uint
{
    Off = 0,
    Low = 1,
    Medium = 2,
    High = 3,
}
