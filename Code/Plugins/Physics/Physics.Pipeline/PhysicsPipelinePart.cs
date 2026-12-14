using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Core.Reflection;
using Diligent.Physics.Resource;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Diligent.Physics.Pipeline;

/// Physics.Pipeline: the Pipeline part of the engine's official physics package, the part the
/// editor and the command-line tools load. Its load registers the collision shape's and the
/// physical material's asset and product types and physics' part of a model import (its collision
/// shapes and their colliders) and, where the host offers its pipeline registries, adds their
/// builders and File > New's creators, each recorded and taken out again when the plugin unloads;
/// Unload takes the model import's contributors back, which the recording does not hold. The
/// collision cook asks the active physics backend, which a backend plugin registers.
public sealed class PhysicsPipelinePart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart for
    /// why a part embeds it rather than reading the file at compile time.
    public const string ManifestResource = "Physics.Pipeline.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "physics";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        PhysicsPipeline.RegisterAll();
        PhysicsResources.RegisterAll();
        PhysicsModelContributors.Register();

        // The collision settings a model import shows, described where the pipeline's composition
        // root described them while physics was the engine's; the loader takes them back.
        PhysicsPipelineReflection.RegisterAll(GlobalTypeCatalog.Current);
        PipelinePluginServices? pipeline = context.Find<PipelinePluginServices>();
        if (pipeline == null)
        {
            return;
        }

        _ = pipeline.AddBuilder(new CollisionShapeAssetBuilder());
        _ = pipeline.AddBuilder(new PhysicalMaterialAssetBuilder());
        PhysicsCreators.AddCreators(pipeline);
    }

    public override void Unload(PluginContext context) => PhysicsModelContributors.Unregister();

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new PhysicsPipelinePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(PhysicsPipelinePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
