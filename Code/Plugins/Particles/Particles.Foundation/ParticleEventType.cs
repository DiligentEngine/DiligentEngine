using Diligent.Core.Reflection;

namespace Particles;

/// When a sub emitter fires.
[Reflect]
public enum ParticleEventType : byte
{
    OnBirth,
    OnDeath,

    /// Every so many seconds of each particle's life (SubEmitterLink.Every).
    Interval,

    /// Every so far each particle travels (SubEmitterLink.Every), for sparks shed along a path.
    Distance,
}
