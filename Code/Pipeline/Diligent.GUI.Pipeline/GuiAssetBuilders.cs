using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.GUI.Resources;
using Diligent.Pipeline.Core;

namespace Diligent.GUI.Pipeline;

/// Cooks a linked GUI source after validating it: what cannot be read fails the cook, what was
/// dropped is a warning with its line, and the text goes through to the cooked record. What the
/// source names by guid is the product's runtime reference.
public abstract class GuiTextAssetBuilder : IAssetBuilder
{
    public abstract Type AssetType { get; }

    public abstract Type ProductType { get; }

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(outDeps);

        if (asset.FileName.Value.Length == 0)
        {
            return;
        }

        Result<string> text = AssetSource.ReadText(context, asset.FileName.Value);
        if (!text.IsOk)
        {
            return;
        }

        GuiPipeline.AddGuidReferences(asset.FileName.Value, text.Value, context,
            outDeps.References, false);
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (asset.FileName.Value.Length == 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"GUI: a GUI asset has no linked source file, cook failed");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        string file = asset.FileName.Value;
        Result<string> text = AssetSource.ReadText(context, file);
        if (!text.IsOk)
        {
            GlobalLogger.Log(LogLevel.Error, $"GUI: '{file}': source file missing, cook failed");
            return Result.Fail(text.Error);
        }

        List<GuiDiagnostic> said = [];
        bool readable = Validate(text.Value, said);
        GuiPipeline.LogDiagnostics(file, said);
        if (!readable)
        {
            GlobalLogger.Log(LogLevel.Error, $"GUI: '{file}' cannot be read, cook failed");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<Guid> references = [];
        GuiPipeline.AddGuidReferences(file, text.Value, context, references, true);
        return Write(text.Value, context);
    }

    /// Whether `text` can be read, what it dropped added to `said`.
    protected abstract bool Validate(string text, List<GuiDiagnostic> said);

    /// Writes the cooked record holding `text` to the context's output.
    protected abstract Result Write(string text, AssetBuildContext context);
}

/// A `.xml` document, cooked to a GuiDocumentSource.
public sealed class GuiDocumentAssetBuilder : GuiTextAssetBuilder
{
    public override Type AssetType => typeof(GuiDocumentAsset);

    public override Type ProductType => typeof(GuiDocumentSource);

    protected override bool Validate(string text, List<GuiDiagnostic> said) =>
        GuiPipeline.ValidateDocument(text, said);

    protected override Result Write(string text, AssetBuildContext context)
    {
        GuiDocumentSource cooked = new GuiDocumentSource
        {
            Markup = text,
        };
        return context.Output!.WriteObject(cooked);
    }
}

/// A `.css` style sheet, cooked to a GuiStyleSheetSource. A sheet always reads.
public sealed class GuiStyleSheetAssetBuilder : GuiTextAssetBuilder
{
    public override Type AssetType => typeof(GuiStyleSheetAsset);

    public override Type ProductType => typeof(GuiStyleSheetSource);

    protected override bool Validate(string text, List<GuiDiagnostic> said)
    {
        GuiPipeline.ValidateStyleSheet(text, said);
        return true;
    }

    protected override Result Write(string text, AssetBuildContext context)
    {
        GuiStyleSheetSource cooked = new GuiStyleSheetSource
        {
            Css = text,
        };
        return context.Output!.WriteObject(cooked);
    }
}
