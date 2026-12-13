using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Rescales speed to a curve MULTIPLE of the particle's starting speed, keeping whatever
/// direction the forces have left it pointing.
///
/// Measured against the start velocity rather than the current one, so this does not compound
/// with itself frame over frame the way scaling the live speed would.
[DisplayName("Speed over Lifetime")]
[Serialized]
public sealed partial class SpeedOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveFloat Curve = new ParticleCurveFloat();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams)
    {
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);
        streams.EnsureStream(ParticleStreamId.StartVelocity, StreamElementType.Float3);
    }

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        if (!Curve.IsActive)
        {
            return;
        }

        CPUStream<Float3>? velocities = streams.Velocities;
        CPUStream<Float3>? starts = streams.StartVelocities;
        if ((velocities == null) || (starts == null))
        {
            return;
        }

        for (int i = 0; i < streams.AliveCount; i++)
        {
            Float3 velocity = velocities[i];
            float length = Length(velocity);

            // A stopped particle has no direction to rescale along, and would divide by
            // nothing.
            if (length < 1.0e-6f)
            {
                continue;
            }

            float target = Length(starts[i]) * Curve.Evaluate(streams.GetLifeRatio(i));
            velocities[i] = (velocity / length) * target;
        }
    }
}
