using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Spins a billboard: a starting angle and a rate, both in radians.
[DisplayName("Rotation")]
[Serialized]
public sealed partial class RotationInitializer : ParticleInitializer
{
    /// A full turn by default, so a sheet of sprites does not all face the same way.
    public RangeFloat Rotation = new RangeFloat(0.0f, 6.2831853f);

    public RangeFloat RotationSpeed = new RangeFloat(-2.0f, 2.0f);

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams)
    {
        streams.EnsureStream(ParticleStreamId.Rotation, StreamElementType.Float);
        streams.EnsureStream(ParticleStreamId.RotationSpeed, StreamElementType.Float);
    }

    public override void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context)
    {
        streams.Rotations![index] = Rotation.Evaluate(context.Rng.NextFloat());
        streams.RotationSpeeds![index] = RotationSpeed.Evaluate(context.Rng.NextFloat());
    }
}
