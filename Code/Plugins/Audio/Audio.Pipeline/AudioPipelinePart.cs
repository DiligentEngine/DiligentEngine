using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Audio.Resource;
using Diligent.Core.Reflection;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Diligent.Audio.Pipeline;

/// Audio.Pipeline: the Pipeline part of the engine's official audio package, the part the editor
/// and the command-line tools load. Its load registers the audio assets' and the cooked records'
/// types and, where the host offers its pipeline registries, adds the clip, sound cue and bus
/// layout builders, the sound file importer and File > New's creators, each recorded and taken out
/// again when the plugin unloads.
public sealed class AudioPipelinePart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart for
    /// why a part embeds it rather than reading the file at compile time.
    public const string ManifestResource = "Audio.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "audio";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        AudioPipeline.RegisterAll();
        AudioResources.RegisterAll();

        // The audio import options, described where the pipeline's composition root described
        // them while audio was the engine's.
        AudioPipelineReflection.RegisterAll(GlobalTypeCatalog.Current);
        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if (pipeline != null)
        {
            AddTo(pipeline);
        }
    }

    /// What the part adds to a host's pipeline registries: the clip, sound cue and bus layout
    /// builders, the sound file importer and the creators. A test standing in for a host with the
    /// plugin enabled calls it with its own registries.
    public static void AddTo(PipelinePluginServices pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);

        _ = pipeline.AddBuilder(new AudioClipAssetBuilder());
        _ = pipeline.AddBuilder(new AudioBusLayoutAssetBuilder());
        _ = pipeline.AddBuilder(new SoundCueAssetBuilder());
        _ = pipeline.AddImporter(new AudioFileImporter());
        AudioCreators.AddCreators(pipeline);
    }

    public override void Unload(PluginContext context)
    {
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new AudioPipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(AudioPipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
