using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Places a particle by sampling the emission shape.
[DisplayName("Position")]
[Serialized]
public sealed partial class PositionInitializer : ParticleInitializer
{
    public EmissionShape Shape = EmissionShape.Point();

    /// Local space leaves the sample where the shape put it, so the whole system moves with
    /// its emitter. World space offsets by the emitter once, at spawn, and the particle then
    /// stays where it was born.
    public bool LocalSpace;

    public override BehaviorSupport Support => BehaviorSupport.Both;

    // Position is a core stream, so there is nothing to ask for.
    public override void DeclareStreams(ParticleStreamContainer streams)
    {
    }

    public override void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context)
    {
        Shape.Sample(ref context.Rng, out Float3 position, out _);
        streams.Positions![index] = LocalSpace
            ? position
            : (context.EmitterPosition + RotateVector(context.EmitterRotation, position));
    }
}
