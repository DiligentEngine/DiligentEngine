using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Heightfield.Pipeline;
using Diligent.Heightfield.Resource;

namespace Terrain;

/// The closures a terrain brush registers against the source database: a painted product
/// written back over its SOURCE asset, which converts an imported one to embedded (the file
/// name cleared, the sidecars becoming the truth) and syncs the envelope's dimensions.
///
/// The product is BORROWED by the closure: it is the live cooked object the brush edited,
/// and the save that drains these runs before the recook it requests.
public static class TerrainPersist
{
    /// Persists `grid` over the HeightfieldAsset `id`.
    public static AssetEditPersist ForHeightfield(Diligent.Heightfield.Heightfield grid, Guid id)
    {
        return db =>
        {
            ArgumentNullException.ThrowIfNull(db);

            Instance? inst = db.GetInstance(id);
            if ((inst == null) || (grid == null))
            {
                // The heightfield source vanished.
                return Result.Fail(ErrorCode.NotFound);
            }

            if (inst.ReadObject() is not HeightfieldAsset asset)
            {
                // Not a heightfield asset.
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            asset.FileName.Set(string.Empty);
            asset.Size = grid.Size;
            asset.WorldSize = grid.WorldSize;
            asset.MinY = grid.MinY;
            asset.MaxY = grid.MaxY;
            Result written = inst.WriteObject(asset);
            if (written.IsError)
            {
                return written;
            }

            // BOTH sidecars. The heights because clearing the file name makes them the
            // truth, so an IMPORTED heightfield would otherwise lose its image born
            // heights; the holes because they are half the grid's shape and the cook
            // reads them beside it.
            Result heights = inst.WriteData(HeightfieldSource.HeightStream,
                HeightfieldSource.HeightBlob(grid));
            return heights.IsError
                ? heights
                : inst.WriteData(HeightfieldSource.HoleStream,
                    HeightfieldSource.HoleBlob(grid));
        };
    }

    /// Persists `weights` over the SplatmapAsset `id`, both rasters.
    public static AssetEditPersist ForSplat(SplatWeights weights, Guid id)
    {
        return db =>
        {
            ArgumentNullException.ThrowIfNull(db);

            Instance? inst = db.GetInstance(id);
            if ((inst == null) || (weights == null))
            {
                return Result.Fail(ErrorCode.NotFound);
            }

            if (inst.ReadObject() is not SplatmapAsset asset)
            {
                // Not a splatmap asset.
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            asset.FileName.Set(string.Empty);
            asset.Width = weights.Width;
            asset.Height = weights.Height;
            Result written = inst.WriteObject(asset);
            if (written.IsError)
            {
                return written;
            }

            Result weightData = inst.WriteData(SplatWeightsSource.WeightStream,
                SplatWeightsSource.WeightBlob(weights));
            return weightData.IsError
                ? weightData
                : inst.WriteData(SplatWeightsSource.IndexStream,
                    SplatWeightsSource.IndexBlob(weights));
        };
    }
}
