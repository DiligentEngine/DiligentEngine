using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Navigation;

/// Navigation.Pipeline: the Pipeline part of the engine's official navigation package, the part
/// the editor and the command-line tools load. Its load registers the navigation zone's asset
/// type and, where the host offers its pipeline registries, adds its builder and File > New's
/// creator, each recorded and taken out again when the plugin unloads.
public sealed class NavigationPipelinePart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see TerrainPipelinePart.
    public const string ManifestResource = "Navigation.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "navigation";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        NavigationPipeline.RegisterAll();

        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if (pipeline == null)
        {
            return;
        }

        _ = pipeline.AddBuilder(new NavigationZoneAssetBuilder());
        NavigationCreators.AddCreators(pipeline);
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NavigationPipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NavigationPipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
