using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Particles;

/// Particles.Pipeline: the Pipeline part of the engine's official particles package, the part the
/// editor and the command-line tools load. Its load registers the particle effect's asset type
/// and, where the host offers its pipeline registries, adds the effect's builder and File > New's
/// creator, each recorded and taken out again when the plugin unloads.
public sealed class ParticlesPipelinePart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart for
    /// why a part embeds it rather than reading the file at compile time.
    public const string ManifestResource = "Particles.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "particles";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ParticlesPipeline.RegisterAll();
        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if (pipeline == null)
        {
            return;
        }

        _ = pipeline.AddBuilder(new ParticleEffectAssetBuilder());
        ParticleCreators.AddCreators(pipeline);
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new ParticlesPipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(ParticlesPipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
