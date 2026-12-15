using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;
using NativeSample.Notes;

namespace NativeSample;

/// NativeSample.Pipeline: the Pipeline part of the game's plugin package, loaded by the editor and
/// the command-line tools. Its load registers the note's types and, where the host offers its
/// pipeline registries (the editor's, a tool's), adds the note's builder and its creator, each
/// recorded and taken out again when the plugin unloads.
public sealed class NativeSamplePipelinePart : PluginPart
{
    /// The package's manifest, carried as this part's own resource.
    public const string ManifestResource = "NativeSample.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "nativesample";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        NoteTypes.RegisterAll();
        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if (pipeline == null)
        {
            return;
        }

        _ = pipeline.AddBuilder(new NoteBuilder());
        ProjectNotes.AddCreator(pipeline);
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NativeSamplePipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NativeSamplePipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
