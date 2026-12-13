using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Terrain;

/// Imports an image as a vegetation mask: one density plane per channel.
///
/// An eight bit image is the authoring format, so a mask painted in another tool comes in as
/// it is; the cook reads each channel into its own plane.
public sealed class VegetationMaskFileImporter : IFileImporter
{
    private const string AssetTypeConst = "Terrain.VegetationMaskAsset";

    public string Label => "Vegetation Mask";

    public bool Accepts(string extension) => (extension == "png") || (extension == "tga");

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, AssetTypeConst, outPlan);

    public string AssetTypeName(string sourcePath) => AssetTypeConst;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, AssetTypeConst, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        VegetationMaskAsset asset = new VegetationMaskAsset();
        asset.FileName.Set(fileName);

        // One plane per channel; the cook reads the image's own size.
        asset.PlaneCount = 4;
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
