using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Swings particles around an axis. The push falls off with distance, so the core spins fast
/// and the fringe drifts.
[DisplayName("Vortex")]
[Serialized]
public sealed partial class VortexBehavior : ParticleBehavior
{
    public float Strength = 1.0f;
    public Float3 Center = new Float3(0, 0, 0);
    public Float3 Axis = new Float3(0, 1, 0);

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

        Float3 axis = (LengthSquared(Axis) > 1.0e-6f) ? Normalized(Axis) : Float3.UnitY;
        for (int i = 0; i < streams.AliveCount; i++)
        {
            Float3 radial = positions[i] - Center;
            Float3 tangent = Cross(axis, radial);

            // FLOORED, so a particle at the axis does not divide by nothing and fly off.
            float distance = Max(Length(radial), 0.1f);
            velocities[i] += tangent * (Strength * context.DeltaTime / distance);
        }
    }
}
