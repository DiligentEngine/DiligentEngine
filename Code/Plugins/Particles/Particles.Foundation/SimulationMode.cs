using Diligent.Core.Reflection;

namespace Particles;

/// Where a system's update runs.
[Reflect]
public enum SimulationMode : byte
{
    CPU,

    /// A stub for now.
    GPU,

    /// Resolves to the GPU only when every behaviour supports it AND the system is large
    /// enough to be worth the trip.
    Auto,
}
