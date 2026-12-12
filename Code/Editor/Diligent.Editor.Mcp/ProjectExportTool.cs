using System;
using System.Globalization;
using System.Text;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Mcp;

/// project_export: preset resolution and the result shape here, the work through the host's
/// operations (inline on the stdio host, the editor's export job otherwise), which reach the ONE
/// export entry point, the same call the editor's Export menu and the CLI make, so an MCP export
/// produces an identical dist. The presets come from the project's export_presets.xml, else the
/// synthesized host preset.
public static class ProjectExportTool
{
    /// How many tools Register registers (part of EngineTools.EngineToolCount).
    public const int ToolCount = 1;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry.")]
    public static void Register(McpServer server, ProjectSession session,
        IProjectOperations operations)
    {
        ArgumentNullException.ThrowIfNull(server);
        McpPathPolicy paths = server.Paths;
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("preset", "preset name (default: the project's first preset)");
        _ = schema.Str("out",
            "output root directory (default: <project>/Dist; elsewhere, in the temp or user-data folder or a folder the user allowed)");
        _ = schema.Boolean("rebuild", "force a full re-cook first (default incremental)");
        server.RegisterTool("project_export",
            "Export the open project into a shippable dist: cook everything, stage the scenes, pack the content, cook the shader pack, and stage the preset's player template - the same single entry point the editor's Export menu and the export CLI use, so the result is identical. Long-running (a full cook may run). Presets come from the project's export_presets.xml (default: the first; no file = a synthesized host-platform preset). Returns the output directory and the cook/stage/pack counts; run project_health first to catch breakage before a long export.",
            schema.Build(), ToolAnnotations.Rebuilds.OpenWorld,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                Export(session, operations, paths, call, arguments, outResult, out outError));
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry.")]
    private static ToolOutcome Export(ProjectSession session, IProjectOperations operations,
        McpPathPolicy paths, ToolCall call, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        EditorProject project = session.Project!;
        ExportPresetSet presets = new ExportPresetSet();
        {
            NativeFileSystem projectFs = new NativeFileSystem(project.Directory);
            if (ExportPresetsFile.Load(projectFs, presets).IsError)
            {
                ExportPresetsFile.Defaults(presets);
            }
        }

        string presetName = McpTools.ArgString(arguments, "preset");
        ExportPreset? preset = (presetName.Length == 0)
            ? ((presets.Presets.Count == 0) ? null : presets.Presets[0])
            : presets.Find(presetName);
        if (preset == null)
        {
            StringBuilder refusal = new StringBuilder();
            _ = refusal.Append(CultureInfo.InvariantCulture,
                $"no preset named '{presetName}' (available: ");
            for (int i = 0; i < presets.Presets.Count; i++)
            {
                _ = refusal.Append(CultureInfo.InvariantCulture,
                    $"{((i > 0) ? ", " : string.Empty)}{presets.Presets[i].Name}");
            }

            _ = refusal.Append(')');
            outError = refusal.ToString();
            return ToolOutcome.Failed;
        }

        // A root given only where the tools may write; none is the project's Dist.
        if (!paths.CheckArgument(arguments, "out", out string outRoot, out outError))
        {
            return ToolOutcome.Failed;
        }

        if (outRoot.Length == 0)
        {
            outRoot = CorePath.Join(project.Directory, ProjectLayout.DistDir);
        }

        ExportRequest request = new ExportRequest
        {
            Preset = preset,
            OutRoot = outRoot,
            Rebuild = McpTools.ArgBool(arguments, "rebuild"),
        };
        ExportResult result = new ExportResult();
        StringBuilder error = new StringBuilder();
        switch (operations.Export(call, request, result, error))
        {
            case OperationStep.Failed:
                outError = error.ToString();
                return ToolOutcome.Failed;

            // The host's export is still running.
            case OperationStep.NotYet:
                return ToolOutcome.NotFinished;

            default:
                break;
        }

        outResult.Set("exported", JsonValue.MakeBool(true));
        outResult.Set("preset", JsonValue.MakeString(preset.Name));
        outResult.Set("outputDir", JsonValue.MakeString(result.OutputDirectory));
        outResult.Set("cooked", JsonValue.MakeNumber(result.Content.Cooked));
        outResult.Set("cookFailed", JsonValue.MakeNumber(result.Content.CookFailed));
        outResult.Set("scenesStaged", JsonValue.MakeNumber(result.Content.ScenesStaged));
        outResult.Set("filesPacked", JsonValue.MakeNumber(result.Content.FilesPacked));
        outResult.Set("filesStaged", JsonValue.MakeNumber(result.FilesStaged));
        outResult.Set("player", JsonValue.MakeString(result.PlayerReason));
        if (result.EngineVersionWarning.Length > 0)
        {
            outResult.Set("warning", JsonValue.MakeString(result.EngineVersionWarning));
        }

        if (result.Pruning.Pruned)
        {
            JsonValue pruning = JsonValue.MakeObject();
            pruning.Set("kept", JsonValue.MakeNumber(result.Pruning.KeptCount));
            pruning.Set("dropped", JsonValue.MakeNumber(result.Pruning.Dropped.Count));
            outResult.Set("pruning", pruning);
        }

        return ToolOutcome.Answered;
    }
}
