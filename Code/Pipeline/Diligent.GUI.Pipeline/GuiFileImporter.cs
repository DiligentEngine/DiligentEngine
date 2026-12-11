using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.GUI.Pipeline;

/// Imports a dropped `.xml` or `.css`: STAGED into the sources tree and LINKED, as a document or a
/// sheet by its extension.
public sealed class GuiFileImporter : IFileImporter
{
    private const string DocumentType = "Diligent.GUI.Pipeline.GuiDocumentAsset";
    private const string StyleSheetType = "Diligent.GUI.Pipeline.GuiStyleSheetAsset";

    public string Label => "GUI document or style sheet";

    public bool Accepts(string extension) => (extension == "xml") || (extension == "css");

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath,
            IsSheet(sourcePath) ? StyleSheetType : DocumentType, outPlan);

    public string AssetTypeName(string sourcePath) =>
        IsSheet(sourcePath) ? StyleSheetType : DocumentType;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        bool sheet = IsSheet(sourcePath);

        // The name claimed by the clash rule, the file copied in beside any other's.
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options,
            sourcePath, sheet ? StyleSheetType : DocumentType, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        Result written;
        if (sheet)
        {
            GuiStyleSheetAsset asset = new GuiStyleSheetAsset();
            asset.FileName.Set(fileName);
            written = instance.WriteObject(asset);
        }
        else
        {
            GuiDocumentAsset asset = new GuiDocumentAsset();
            asset.FileName.Set(fileName);
            written = instance.WriteObject(asset);
        }

        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }

    private static bool IsSheet(string path) => ImportPaths.ExtensionLower(path) == "css";
}
