using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Gives a particle its starting colour.
[DisplayName("Color")]
[Serialized]
public sealed partial class ColorInitializer : ParticleInitializer
{
    public RangeColor Color = RangeColor.Constant(new Float4(1, 1, 1, 1));

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Color, StreamElementType.Float4);

    public override void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context) =>
        streams.Colors![index] = Color.Evaluate(context.Rng.NextFloat());
}
