using Diligent.Core.Reflection;

namespace Particles;

/// When a sub emitter fires.
[Reflect]
public enum ParticleEventType : byte
{
    OnBirth,
    OnDeath,
}
