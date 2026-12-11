using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Geometry.Pipeline;

/// An authored skinned mesh. Sidecar only, exactly as the static one is.
[DisplayName("Skinned Mesh")]
[Serialized]
public sealed partial class SkinnedMeshAsset : Asset
{
    [NotSerialized]
    public SkinnedMeshSource Source = new SkinnedMeshSource();
}
