using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Terrain;

/// A painted vegetation mask over a terrain's footprint.
///
/// A file name means an image, one plane per channel, resampled to nothing: the image's own
/// size is the mask's. WITHOUT one the mask is authored in place, and the density sidecar is
/// the truth, which is what a Paint Vegetation stroke saves.
[Category("Terrain")]
[DisplayName("Vegetation Mask")]
[Serialized]
public sealed partial class VegetationMaskAsset : Asset
{
    /// The raster's width in texels.
    public int Width = 512;

    /// The raster's height in texels.
    public int Height = 512;

    /// How many density planes it carries, one per layer that paints against it.
    [DisplayName("Plane Count")]
    public uint PlaneCount = 1;
}
