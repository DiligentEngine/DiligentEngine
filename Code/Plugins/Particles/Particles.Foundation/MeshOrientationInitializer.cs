using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;

namespace Particles;

/// Picks the axis a mesh particle spins about.
[DisplayName("Mesh Orientation")]
[Serialized]
public sealed partial class MeshOrientationInitializer : ParticleInitializer
{
    public bool RandomAxis = true;
    public Float3 FixedAxis = new Float3(0, 1, 0);

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Axis, StreamElementType.Float3);

    public override void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context)
    {
        Float3 axis;
        if (RandomAxis)
        {
            // Uniform HEIGHT then angle, which is what spreads points evenly over a sphere;
            // two uniform angles would crowd the poles.
            float z = context.Rng.NextFloat(-1.0f, 1.0f);
            float phi = context.Rng.NextFloat(0.0f, 6.2831853f);
            float r = Sqrt(Max(1.0f - (z * z), 0.0f));
            axis = new Float3(r * Cos(phi), r * Sin(phi), z);
        }
        else
        {
            axis = RotateVector(context.EmitterRotation,
                (LengthSquared(FixedAxis) > 1.0e-6f) ? Normalized(FixedAxis) : Float3.UnitY);
        }

        streams.Axes![index] = axis;
    }
}
