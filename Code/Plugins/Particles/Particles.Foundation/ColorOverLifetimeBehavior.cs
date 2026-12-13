using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Drives colour from a gradient sampled at normalised lifetime.
[DisplayName("Color over Lifetime")]
[Serialized]
public sealed partial class ColorOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveColor Curve = new ParticleCurveColor();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Color, StreamElementType.Float4);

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

        for (int i = 0; i < streams.AliveCount; i++)
        {
            colors[i] = Curve.Evaluate(streams.GetLifeRatio(i));
        }
    }
}
