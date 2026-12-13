using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Dialogue;

/// Dialogue.Pipeline: the Pipeline part of the engine's official dialogue package, the part the
/// editor and the command-line tools load. Its load registers the dialogue's asset types and, where
/// the host offers its pipeline registries, adds the dialogue file's and the cast's builders, the
/// `.dialogue` importer and File > New's creators, each recorded and taken out again when the
/// plugin unloads. The builders read the plugin's settings, which the host holds while the plugin
/// is loaded.
public sealed class DialoguePipelinePart : PluginPart
{
    /// THE MANIFEST IS AN EMBEDDED RESOURCE, not a compile time read: the Beef baked the package's
    /// Plugin.xml in with `Compiler.ReadText`, and C# has no comptime to read a file in, so the
    /// part carries the same file as a resource and reads it on first use. One file still, the
    /// package's own, rather than a copy of its text in the code.
    public const string ManifestResource = "Dialogue.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "dialogue";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        DialoguePipelineTypes.RegisterAll();
        DialogueSettings? settings = context.Settings<DialogueSettings>();
        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if ((pipeline == null) || (settings == null))
        {
            return;
        }

        _ = pipeline.AddBuilder(new DialogueBuilder(settings));
        _ = pipeline.AddBuilder(new DialogueCastBuilder());
        _ = pipeline.AddImporter(new DialogueFileImporter());
        DialogueCreators.AddCreators(pipeline, settings);
    }

    /// THE PART REGISTERS AS ITS ASSEMBLY LOADS, where the Beef registered from a static
    /// constructor its [AlwaysInclude] guaranteed would run: a C# static constructor runs only when
    /// its type is first touched, which for a part nothing names is never.
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new DialoguePipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(DialoguePipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
