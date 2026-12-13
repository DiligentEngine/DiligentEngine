using Diligent.Core;
using Diligent.Core.Serialization;

namespace Particles;

/// Gives a particle its starting size, in world units across.
[DisplayName("Size")]
[Serialized]
public sealed partial class SizeInitializer : ParticleInitializer
{
    public RangeFloat2 Size = RangeFloat2.Constant(new Float2(0.1f, 0.1f));

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Size, StreamElementType.Float2);

    public override void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context) =>
        streams.Sizes![index] = Size.Evaluate(context.Rng.NextFloat());
}
