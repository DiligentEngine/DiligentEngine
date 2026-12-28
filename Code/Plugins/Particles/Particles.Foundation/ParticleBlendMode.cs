using Diligent.Core.Reflection;

namespace Particles;

[Reflect]
public enum ParticleBlendMode : byte
{
    Alpha,
    Additive,
    Premultiplied,
    Multiply,

    /// Draws no colour: it moves the picture behind it, as the system's distortion settings
    /// say, faded by each particle's alpha.
    Distortion,
}
