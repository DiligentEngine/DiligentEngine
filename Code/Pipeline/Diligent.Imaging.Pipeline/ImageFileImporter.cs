using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Imaging.Pipeline;

/// Imports an image file as a RAW image plus a colour space intent, which is a different thing from
/// a cooked texture.
///
/// Claims the SAME extensions the texture importer does, deliberately: dropping one file that two
/// importers want is what the chooser exists for.
public sealed class ImageFileImporter : IFileImporter
{
    private const string ImageAssetType = "Diligent.Imaging.Pipeline.ImageAsset";

    public string Label => "Image";

    public bool Accepts(string extension) => extension switch
    {
        "png" or "jpg" or "jpeg" or "tga" or "bmp" or "hdr" => true,
        _ => false,
    };

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, ImageAssetType, outPlan);

    public string AssetTypeName(string sourcePath) => ImageAssetType;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, ImageAssetType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        ImageAsset asset = new ImageAsset();
        asset.FileName.Set(fileName);

        // A radiance file is LINEAR; every other format here is sRGB colour by default.
        asset.ColorSpace = ImportPaths.ExtensionLower(sourcePath) == "hdr"
            ? ImageColorSpace.Linear
            : ImageColorSpace.Srgb;

        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
