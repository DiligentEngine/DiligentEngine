using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Terrain;

/// Imports an image as splat weights.
///
/// The builder reads it as a fixed layer raster, red being the base's share and the rest the
/// first three palette layers, which is how a flat image enters the top weights model.
public sealed class SplatmapFileImporter : IFileImporter
{
    private const string AssetTypeConst = "Terrain.SplatmapAsset";

    public string Label => "Splatmap";

    public bool Accepts(string extension) => extension == "png";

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
        SplatmapAsset asset = new SplatmapAsset();
        asset.FileName.Set(fileName);
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
