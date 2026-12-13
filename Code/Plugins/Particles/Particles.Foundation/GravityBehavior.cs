using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// A constant acceleration. The multiplier scales Earth gravity, so one is what a falling
/// thing does and a fraction is what dust does.
[DisplayName("Gravity")]
[Serialized]
public sealed partial class GravityBehavior : ParticleBehavior
{
    public float Multiplier = 1.0f;
    public Float3 Direction = new Float3(0, -1, 0);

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

        Float3 delta = Direction * (9.81f * Multiplier * context.DeltaTime);
        for (int i = 0; i < streams.AliveCount; i++)
        {
            velocities[i] += delta;
        }
    }
}
