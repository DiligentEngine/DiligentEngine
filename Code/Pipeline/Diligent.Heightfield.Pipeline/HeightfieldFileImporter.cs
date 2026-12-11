using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Heightfield.Pipeline;

/// Imports a sixteen bit heightmap.
///
/// Claims the raw extension and also the common image one, which puts it in the chooser alongside
/// the image and texture importers: the same file is a legitimate heightmap or a legitimate picture,
/// and only the author knows which.
public sealed class HeightfieldFileImporter : IFileImporter
{
    private const string HeightfieldAssetType = "Diligent.Heightfield.Pipeline.HeightfieldAsset";

    public string Label => "Heightfield";

    public bool Accepts(string extension) => (extension == "png") || (extension == "r16");

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, HeightfieldAssetType, outPlan);

    public string AssetTypeName(string sourcePath) => HeightfieldAssetType;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, HeightfieldAssetType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        HeightfieldAsset asset = new HeightfieldAsset();
        asset.FileName.Set(fileName);
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
