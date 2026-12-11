using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// The authored skeleton, whose source IS the cooked wire. The file name is a note about which
/// model it came from rather than something the build reads.
[DisplayName("Skeleton")]
[Serialized]
public sealed partial class SkeletonAsset : Asset
{
    public SkeletonSource Source = new SkeletonSource();
}
