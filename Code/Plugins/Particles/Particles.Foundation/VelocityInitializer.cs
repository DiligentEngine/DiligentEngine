using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Gives a particle its starting velocity, and records it: the start velocity is what a
/// speed-over-lifetime curve scales, so it has to survive whatever the forces do.
[DisplayName("Velocity")]
[Serialized]
public sealed partial class VelocityInitializer : ParticleInitializer
{
    public Float3 BaseVelocity = new Float3(0, 1, 0);

    /// Per axis half widths of a uniform jitter.
    public Float3 Randomness = new Float3(0, 0, 0);

    /// How fast the particle leaves along the shape's OWN outward direction, which is what
    /// makes a cone a cone rather than a disc of parallel particles.
    public float ShapeDirectionSpeed;

    /// How much of the emitter's velocity the particle carries away.
    [Range(0, 1, 0.01f)]
    public float VelocityInheritance;

    /// Sampled only for its direction. Usually a copy of the position initializer's shape.
    public EmissionShape Shape = EmissionShape.Point();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams)
    {
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.EnsureStream(ParticleStreamId.StartVelocity, StreamElementType.Float3);
    }

    public override void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context)
    {
        Shape.Sample(ref context.Rng, out _, out Float3 direction);

        Float3 jitter = new Float3(context.Rng.NextFloat(-Randomness.X, Randomness.X),
            context.Rng.NextFloat(-Randomness.Y, Randomness.Y),
            context.Rng.NextFloat(-Randomness.Z, Randomness.Z));

        // Authored in the emitter's frame; the emitter's own motion is already in the world's.
        Float3 velocity = RotateVector(context.EmitterRotation,
                BaseVelocity + jitter + (direction * ShapeDirectionSpeed))
            + (context.EmitterVelocity * VelocityInheritance);
        streams.Velocities![index] = velocity;
        streams.StartVelocities![index] = velocity;
    }
}
