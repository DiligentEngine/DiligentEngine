namespace Diligent.Shaders.Pipeline;

using global::System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

/// Imports a dropped .hlsl: the file is STAGED into the project's sources tree and a shader asset,
/// named after its stem (the name materials find it by), LINKS it, as a script and a UI document do.
/// The entry points stay VSMain and PSMain; the shader page edits them.
public sealed class ShaderFileImporter : IFileImporter
{
    public string Label => "Shader";

    public bool Accepts(string extension) => extension == "hlsl";

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, typeof(ShaderAsset).FullName!,
            outPlan);

    public string AssetTypeName(string sourcePath) => "Diligent.Shaders.Pipeline.ShaderAsset";

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, typeof(ShaderAsset).FullName!, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        ShaderAsset asset = new ShaderAsset
        {
            // Materials find it by this name.
            Name = instance.Name,
        };
        asset.FileName.Set(fileName);
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}
