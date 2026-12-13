using Diligent.Core.Reflection;

namespace Particles;

/// How a system's particles are drawn.
///
/// A TAG the render extractor branches on rather than a polymorphic module, because the
/// branch happens once per system and a virtual call would happen once per particle.
[Reflect]
public enum ParticleRenderMode : byte
{
    Billboard,

    /// Stretched along its own velocity, which is what makes a spark look fast.
    StretchedBillboard,

    HorizontalBillboard,
    VerticalBillboard,
    Mesh,
    Trail,

    /// Contributes a point light per particle to the clustered light list, and draws the glow
    /// as well.
    Light,
}
