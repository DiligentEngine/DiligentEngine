using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Bleeds speed away. Linear rather than quadratic, and FLOORED at zero so a large drag over
/// a large step slows a particle to a stop rather than reversing it.
[DisplayName("Drag")]
[Serialized]
public sealed partial class DragBehavior : ParticleBehavior
{
    public float Drag = 1.0f;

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

        float factor = Max(1.0f - (Drag * context.DeltaTime), 0.0f);
        for (int i = 0; i < streams.AliveCount; i++)
        {
            velocities[i] *= factor;
        }
    }
}
