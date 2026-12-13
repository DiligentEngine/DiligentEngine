using System;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Drives size from curves sampled at normalised lifetime: Size sets both axes, or, with
/// SeparateAxes, X while SizeY sets Y. An absolute size, not a multiplier.
[DisplayName("Size over Lifetime")]
[Serialized]
public sealed partial class SizeOverLifetimeBehavior : ParticleBehavior
{
    public ParticleCurveFloat Size = new ParticleCurveFloat();
    public bool SeparateAxes;

    /// Y's own curve, read only with SeparateAxes.
    public ParticleCurveFloat SizeY = new ParticleCurveFloat();

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Size, StreamElementType.Float2);

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        if (!Size.IsActive)
        {
            return;
        }

        CPUStream<Float2>? sizes = streams.Sizes;
        if (sizes == null)
        {
            return;
        }

        bool separate = SeparateAxes && SizeY.IsActive;
        for (int i = 0; i < streams.AliveCount; i++)
        {
            float t = streams.GetLifeRatio(i);
            float x = Size.Evaluate(t);
            sizes[i] = new Float2(x, separate ? SizeY.Evaluate(t) : x);
        }
    }
}
