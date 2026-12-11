using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Heightfield.Pipeline;

/// A square heightfield over an XZ footprint, its samples mapped onto a world height range.
///
/// A file name means a sixteen bit heightmap resampled onto the grid. WITHOUT one the grid is
/// authored in place: the heights sidecar is then the truth, which is what a sculpt save writes.
[Category("Terrain")]
[DisplayName("Heightfield")]
[Serialized]
public sealed partial class HeightfieldAsset : Asset
{
    /// The grid's side, which has to be a multiple of sixty four plus one.
    [DisplayName("Grid Size (64k+1)")]
    public int Size = 257;

    /// The XZ footprint, in metres.
    [DisplayName("World Size (XZ)")]
    public Float2 WorldSize = new Float2(256.0f, 256.0f);

    /// The world height at sample nought.
    [DisplayName("Min Height")]
    public float MinY;

    /// The world height at the largest sample.
    [DisplayName("Max Height")]
    public float MaxY = 64.0f;
}
