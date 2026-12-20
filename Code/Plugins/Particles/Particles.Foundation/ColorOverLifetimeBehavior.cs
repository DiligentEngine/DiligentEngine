using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Scales a particle's start colour by a gradient sampled at its normalised lifetime: a white
/// gradient keeps the colour it was born with, and its random start tint lasts its life.
[DisplayName("Color over Lifetime")]
[Serialized]
public sealed partial class ColorOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveColor Curve = new ParticleCurveColor();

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

        // An empty curve leaves the particle whatever colour it was initialised with, rather
        // than driving everything to the curve's nothing.
        if (!Curve.IsActive)
        {
            return;
        }

        CPUStream<Float4>? colors = streams.Colors;
        if (colors == null)
        {
            return;
        }

        // Multiplied into what the system set back to the start colour this step, so it does
        // not compound and an alpha curve beside it multiplies as well, in either order.
        for (int i = 0; i < streams.AliveCount; i++)
        {
            Float4 scale = Curve.Evaluate(streams.GetLifeRatio(i));
            Float4 color = colors[i];
            colors[i] = new Float4(color.X * scale.X, color.Y * scale.Y, color.Z * scale.Z,
                color.W * scale.W);
        }
    }
}
