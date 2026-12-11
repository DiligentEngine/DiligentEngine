using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Engine.Render;

/// A quality tier with no Off: the resolution of the environment's prefiltered maps (the sky's
/// lighting, the reflection probes).
[Reflect]
public enum ResolutionTier : uint
{
    Low = 0,
    Medium = 1,
    High = 2,
}
