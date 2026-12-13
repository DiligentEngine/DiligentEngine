using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Drives ONLY alpha from a curve, leaving the hue to whatever set it.
[DisplayName("Alpha over Lifetime")]
[Serialized]
public sealed partial class AlphaOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveFloat Curve = new ParticleCurveFloat();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Color, StreamElementType.Float4);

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

        // SET, not multiplied. This runs every frame, so scaling would compound: a curve
        // value below one would take alpha to nothing within a few frames, which is masked
        // whenever the curve holds at one early and shows up as an invisible system for any
        // curve that fades IN.
        for (int i = 0; i < streams.AliveCount; i++)
        {
            colors[i].W = Curve.Evaluate(streams.GetLifeRatio(i));
        }
    }
}
