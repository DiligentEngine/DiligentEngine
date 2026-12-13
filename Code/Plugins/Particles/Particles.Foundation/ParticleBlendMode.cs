using Diligent.Core.Reflection;

namespace Particles;

[Reflect]
public enum ParticleBlendMode : byte
{
    Alpha,
    Additive,
    Premultiplied,
    Multiply,
}
