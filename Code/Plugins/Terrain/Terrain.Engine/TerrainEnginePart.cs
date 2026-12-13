using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Engine.Render;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Terrain;

/// Terrain.Engine: the Engine part of the engine's official terrain package, its vegetation with
/// it, loaded by every host whose project enables it. Its load registers the cooked terrain's,
/// splatmap's and vegetation mask's types in every host (a cook reads them as a player does) and,
/// where the engine offers its service, adds the terrain and vegetation managers to every scene,
/// live ones included, and their domains (the factories). A host that renders gets
/// TerrainSubsystem and VegetationSubsystem, which register the terrain renderer and each scene's
/// providers. What it adds through the service is recorded and taken out when the plugin unloads;
/// Unload takes the subsystems back, which the recording does not hold. The part registers itself
/// as its assembly loads, so linking it is all a host does; the project's entry enables it. The
/// heightfield a terrain stands on stays the engine's.
///
/// THE SCRIPT SURFACE IS GONE with the scripting: the Beef also published the terrain component
/// to the process's script surfaces while the plugin was enabled.
public sealed class TerrainEnginePart : PluginPart
{
    public const string PluginIdentifier = "terrain";

    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Terrain.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        TerrainResources.RegisterAll();
        VegetationResources.RegisterAll();

        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine != null)
        {
            // Both scene managers go in STATICALLY, which the composition's own row records:
            // the contributions are global, so the service a part found is what says the host
            // offers one at all.
            EnginePluginServices.AddSceneManager(new SceneModuleContribution
            {
                Id = "terrain",
                Install = TerrainScene.AddTerrainSceneManagers,
                SystemType = typeof(TerrainComponentManager),
            });

            EnginePluginServices.AddSceneManager(new SceneModuleContribution
            {
                Id = "vegetation",
                Install = VegetationScene.AddVegetationSceneManagers,
                SystemType = typeof(TerrainVegetationComponentManager),
            });

            _ = engine.AddDomain(TerrainDomain.Module);
            _ = engine.AddDomain(VegetationDomain.Module);
        }

        if ((context.Subsystems != null)
            && (context.Subsystems.GetSubsystem<RenderSubsystem>() != null))
        {
            _ = context.Subsystems.AddSubsystem<TerrainSubsystem>();

            // Vegetation scatters onto that terrain and emits instanced sets through the mesh
            // renderer, so it follows terrain.
            _ = context.Subsystems.AddSubsystem<VegetationSubsystem>();
        }
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Subsystems != null)
        {
            context.Subsystems.RemoveSubsystem<VegetationSubsystem>();
            context.Subsystems.RemoveSubsystem<TerrainSubsystem>();
        }
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new TerrainEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(TerrainEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
