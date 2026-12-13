using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Integrates the rotation stream, with the curve SCALING the per particle rate rather than
/// setting the angle.
///
/// So an inactive curve still spins: the behaviour is what advances rotation at all, and a
/// system with a rotation initializer and no curve should turn at its authored speed.
[DisplayName("Rotation over Lifetime")]
[Serialized]
public sealed partial class RotationOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveFloat Curve = new ParticleCurveFloat();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams)
    {
        streams.EnsureStream(ParticleStreamId.Rotation, StreamElementType.Float);
        streams.EnsureStream(ParticleStreamId.RotationSpeed, StreamElementType.Float);
    }

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        CPUStream<float>? rotations = streams.Rotations;
        CPUStream<float>? speeds = streams.RotationSpeeds;
        if ((rotations == null) || (speeds == null))
        {
            return;
        }

        bool active = Curve.IsActive;
        for (int i = 0; i < streams.AliveCount; i++)
        {
            float scale = active ? Curve.Evaluate(streams.GetLifeRatio(i)) : 1.0f;
            rotations[i] += speeds[i] * scale * context.DeltaTime;
        }
    }
}
