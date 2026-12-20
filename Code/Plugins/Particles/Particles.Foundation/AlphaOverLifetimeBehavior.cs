using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Scales ONLY alpha by a curve, leaving the hue to whatever set it: the start alpha a colour
/// initializer gave each particle times the curve.
[DisplayName("Alpha over Lifetime")]
[Serialized]
public sealed partial class AlphaOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveFloat Curve = new ParticleCurveFloat();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams)
    {
        streams.EnsureStream(ParticleStreamId.Color, StreamElementType.Float4);
        streams.EnsureStream(ParticleStreamId.StartColor, StreamElementType.Float4);
    }

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        if (!Curve.IsActive)
        {
            return;
        }

        CPUStream<Float4>? colors = streams.Colors;
        if (colors == null)
        {
            return;
        }

        // Multiplied into what the system set back to the start colour this step, which is
        // what keeps it from compounding frame on frame.
        for (int i = 0; i < streams.AliveCount; i++)
        {
            colors[i].W *= Curve.Evaluate(streams.GetLifeRatio(i));
        }
    }
}
