using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.VG.Pipeline;

/// Imports an `.svg` file as a vector image.
///
/// The dropped file is STAGED into the project's sources tree and the asset LINKS it, as the UI's
/// files are; the cook reads it back through the mount.
public sealed class VectorImageFileImporter : IFileImporter
{
    private const string VectorImageType = "Diligent.VG.Pipeline.VectorImageAsset";

    public string Label => "Vector image";

    public bool Accepts(string extension) => extension == "svg";

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, VectorImageType, outPlan);

    public string AssetTypeName(string sourcePath) => VectorImageType;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, VectorImageType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        VectorImageAsset asset = new VectorImageAsset();
        asset.FileName.Set(fileName);
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
