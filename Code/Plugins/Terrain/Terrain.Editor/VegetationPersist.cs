using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;

namespace Terrain;

/// How a painted mask is written back to its source asset.
public static class VegetationPersist
{
    /// Saves the painted planes into the mask's own instance, and CLEARS the file name: an
    /// imported mask becomes embedded the moment it is painted, because the sidecar is now
    /// the truth and a re-cook from the image would throw the painting away.
    public static AssetEditPersist ForMask(VegetationMask mask, Guid id)
    {
        return db =>
        {
            ArgumentNullException.ThrowIfNull(db);

            Instance? inst = db.GetInstance(id);
            if ((inst == null) || (mask == null))
            {
                return Result.Fail(ErrorCode.NotFound);
            }

            if (inst.ReadObject() is not VegetationMaskAsset asset)
            {
                // Not a vegetation mask asset.
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            asset.FileName.Set(string.Empty);
            asset.Width = mask.Width;
            asset.Height = mask.Height;
            asset.PlaneCount = mask.PlaneCount;
            Result written = inst.WriteObject(asset);
            return written.IsError
                ? written
                : inst.WriteData(VegetationMaskSource.DensityStream,
                    VegetationMaskSource.DensityBlob(mask));
        };
    }
}
