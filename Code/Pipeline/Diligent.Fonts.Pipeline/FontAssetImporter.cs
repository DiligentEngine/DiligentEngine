using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Fonts.Pipeline;

/// Imports a dropped font file.
public sealed class FontAssetImporter : IFileImporter
{
    private const string FontAssetType = "Diligent.Fonts.Pipeline.FontAsset";

    public string Label => "Font";

    public bool Accepts(string extension) =>
        (extension == "ttf") || (extension == "otf") || (extension == "ttc");

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, FontAssetType, outPlan);

    public string AssetTypeName(string sourcePath) => FontAssetType;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, FontAssetType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        string stem = ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString();

        FontAsset asset = new FontAsset
        {
            // A sensible default; the cook falls back to the file's own family when this is empty,
            // and the author can replace it with either.
            Family = stem,

            // One bake sharp at every size: a raster ramp stops at its largest size, and a game's
            // title is often past it.
            Mode = FontBakeMode.DistanceField,
        };
        asset.FileName.Set(fileName);

        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
