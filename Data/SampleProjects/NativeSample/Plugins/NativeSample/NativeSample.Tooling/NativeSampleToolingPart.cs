using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Content;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Runtime;
using NativeSample.Notes;

namespace NativeSample;

/// NativeSample.Tooling: the Tooling part of the game's plugin package, loaded by the editor, the
/// exporter and the MCP host. Its load adds an MCP tool, nativesample_notes, that every MCP host
/// serves while the plugin is loaded: the open project's notes (the Pipeline part's asset type),
/// each with its text. It leaves every host with the plugin.
public sealed class NativeSampleToolingPart : PluginPart
{
    public const string NotesTool = "nativesample_notes";

    /// The package's manifest, carried as this part's own resource.
    public const string ManifestResource = "NativeSample.Tooling.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "nativesample";

    public override PluginPartKind Kind => PluginPartKind.Tooling;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        McpPluginServices? tools = context.Find<McpPluginServices>();
        if (tools == null)
        {
            return;
        }

        _ = tools.AddTools(target =>
        {
            ProjectSession session = target.Session;
            _ = target.RegisterTool(NotesTool,
                "The open project's notes (NativeSample's own asset type), each its name, guid "
                    + "and text.",
                new SchemaBuilder().Build(),
                ToolAnnotations.ReadOnly,
                (JsonValue arguments, JsonValue outResult, out string outError) =>
                    ListNotes(session, outResult, out outError));
        });
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NativeSampleToolingPart());

    private static ToolOutcome ListNotes(ProjectSession session, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        if (!session.IsOpen)
        {
            outError = McpTools.NoProject;
            return ToolOutcome.Failed;
        }

        List<Instance> found = [];
        Group? root = session.Project!.SourceDb.RootGroup;
        if (root != null)
        {
            ProjectNotes.Collect(root, found);
        }

        JsonValue notes = JsonValue.MakeArray();
        foreach (Instance instance in found)
        {
            JsonValue note = JsonValue.MakeObject();
            note.Set("name", JsonValue.MakeString(instance.Name));
            note.Set("guid", JsonValue.MakeString(instance.Id.ToString()));
            if (instance.ReadObject() is NoteAsset asset)
            {
                note.Set("text", JsonValue.MakeString(asset.Text));
            }

            notes.Add(note);
        }

        outResult.Set("count", JsonValue.MakeNumber(found.Count));
        outResult.Set("notes", notes);
        return ToolOutcome.Answered;
    }

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NativeSampleToolingPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
