using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Terrain;

/// Terrain.Pipeline: the Pipeline part of the engine's official terrain package, the part the
/// editor and the command-line tools load. Its load registers the terrain's, splatmap's and
/// vegetation mask's asset types and, where the host offers its pipeline registries, adds their
/// builders, the splatmap and mask importers and File > New's creators, each recorded and taken
/// out again when the plugin unloads.
public sealed class TerrainPipelinePart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart for
    /// why a part embeds it rather than reading the file at compile time.
    public const string ManifestResource = "Terrain.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "terrain";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        TerrainPipeline.RegisterAll();
        VegetationPipeline.RegisterAll();
        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if (pipeline == null)
        {
            return;
        }

        _ = pipeline.AddBuilder(new TerrainAssetBuilder());
        _ = pipeline.AddBuilder(new SplatmapAssetBuilder());
        _ = pipeline.AddBuilder(new VegetationMaskAssetBuilder());
        _ = pipeline.AddImporter(new SplatmapFileImporter());
        _ = pipeline.AddImporter(new VegetationMaskFileImporter());
        TerrainCreators.AddCreators(pipeline);
        VegetationCreators.AddCreators(pipeline);
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new TerrainPipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(TerrainPipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
