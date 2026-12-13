using Diligent.Core.Reflection;

namespace Particles;

/// How an emitter releases particles.
[Reflect]
public enum EmissionMode : byte
{
    Continuous,
    Burst,
    ContinuousAndBurst,
}
