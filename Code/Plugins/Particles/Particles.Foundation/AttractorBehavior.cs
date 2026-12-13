using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Pulls particles toward a point, or pushes them away when the strength is negative.
[DisplayName("Attractor")]
[Serialized]
public sealed partial class AttractorBehavior : ParticleBehavior
{
    public float Strength = 1.0f;
    public Float3 Position = new Float3(0, 0, 0);

    /// Beyond this the pull falls off with distance. Zero means no falloff at all.
    public float Radius;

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
            Float3 delta = Position - positions[i];
            float distance = Length(delta);

            // A particle sitting ON the attractor has no direction to be pulled in.
            if (distance < 1.0e-4f)
            {
                continue;
            }

            float strength = Strength;
            if ((Radius > 0.0f) && (distance > Radius))
            {
                strength *= Radius / distance;
            }

            velocities[i] += (delta / distance) * (strength * context.DeltaTime);
        }
    }
}
