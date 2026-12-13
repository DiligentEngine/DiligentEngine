namespace Particles;

/// The space a system simulates in.
public enum ParticleSpace : byte
{
    /// Particles are independent of the emitter once spawned, so moving it leaves a trail
    /// behind: smoke, sparks, anything that stays where it was made.
    World,

    /// Particles follow the emitter, so the whole effect moves with it: a torch flame.
    Local,
}
