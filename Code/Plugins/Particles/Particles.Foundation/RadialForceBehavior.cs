using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Pushes particles straight out from the emitter, which is what an explosion does.
[DisplayName("Radial Force")]
[Serialized]
public sealed partial class RadialForceBehavior : ParticleBehavior
{
    public float Strength = 1.0f;

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        CPUStream<Float3>? velocities = streams.Velocities;
        CPUStream<Float3>? positions = streams.Positions;
        if ((velocities == null) || (positions == null))
        {
            return;
        }

        for (int i = 0; i < streams.AliveCount; i++)
        {
            Float3 delta = positions[i] - context.EmitterPosition;

            // A particle exactly at the emitter has no outward to push along.
            if (LengthSquared(delta) < 1.0e-8f)
            {
                continue;
            }

            velocities[i] += Normalized(delta) * (Strength * context.DeltaTime);
        }
    }
}
