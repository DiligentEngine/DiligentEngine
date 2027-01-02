namespace Particles;

using Diligent.Core.Reflection;

/// How an emitter releases particles.
[Reflect]
public enum EmissionMode : byte
{
    Continuous,
    Burst,
    ContinuousAndBurst,
}
