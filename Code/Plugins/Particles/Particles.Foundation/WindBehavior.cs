using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// A steady push with an optional per particle jitter, which is what keeps a wind from
/// moving every particle identically.
[DisplayName("Wind")]
[Serialized]
public sealed partial class WindBehavior : ParticleBehavior
{
    public Float3 Force = new Float3(1, 0, 0);
    public float Turbulence;

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        CPUStream<Float3>? velocities = streams.Velocities;
        if (velocities == null)
        {
            return;
        }

        for (int i = 0; i < streams.AliveCount; i++)
        {
            Float3 jitter = new Float3(context.Rng.NextFloat(-Turbulence, Turbulence),
                context.Rng.NextFloat(-Turbulence, Turbulence),
                context.Rng.NextFloat(-Turbulence, Turbulence));
            velocities[i] += (Force + jitter) * context.DeltaTime;
        }
    }
}
