using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Terrain;

/// The painted layer weights for a terrain.
///
/// TWO modes, told apart by the file name. Empty means the asset is EDITABLE: its two sidecars
/// are the truth, which is what painting saves. Set means it was IMPORTED from an image, and
/// re-importing deliberately resets whatever was painted.
[Category("Terrain")]
[DisplayName("Splatmap")]
[Serialized]
public sealed partial class SplatmapAsset : Asset
{
    /// The raster's resolution, which is an authoring choice independent of the heightfield's.
    [DisplayName("Width")]
    public int Width = 1024;

    [DisplayName("Height")]
    public int Height = 1024;
}
