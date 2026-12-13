using System;
using Diligent.Core.Serialization;

namespace Terrain;

/// The cooked mask METADATA: the raster's dimensions and its plane count, nothing else.
///
/// The density planes ride ONE sidecar stream, plane major, the way the splat rasters do.
/// Version one.
[Serialized(1)]
public sealed partial class VegetationMaskSource
{
    /// The sidecar carrying every plane, plane major.
    public const string DensityStream = "densities";

    public int Width;
    public int Height;
    public uint PlaneCount = 1;

    public static void FromMask(VegetationMask mask, VegetationMaskSource outSource)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Width = mask.Width;
        outSource.Height = mask.Height;
        outSource.PlaneCount = mask.PlaneCount;
    }

    /// BORROWED from the mask, which has to outlive the write.
    public static Span<byte> DensityBlob(VegetationMask mask)
    {
        ArgumentNullException.ThrowIfNull(mask);
        return mask.Densities;
    }

    /// Builds the runtime mask from this metadata and the sidecar. Inconsistent data, meaning
    /// bad dimensions or a blob that does not match them, yields an EMPTY mask rather than a
    /// malformed one.
    public VegetationMask Build(ReadOnlySpan<byte> densityBlob)
    {
        if ((Width <= 0) || (Height <= 0))
        {
            return new VegetationMask();
        }

        uint planes = (PlaneCount == 0)
            ? 1
            : System.Math.Min(PlaneCount, VegetationMask.MaxPlanes);
        int expected = Width * Height * (int)planes;
        if (densityBlob.Length != expected)
        {
            return new VegetationMask();
        }

        VegetationMask mask = new VegetationMask(Width, Height, planes);
        densityBlob.CopyTo(mask.Densities);
        return mask;
    }
}
