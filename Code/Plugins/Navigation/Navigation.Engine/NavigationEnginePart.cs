using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Navigation;

/// Navigation.Engine: the Engine part of the engine's official navigation package, loaded by
/// every host whose project enables it. Its load registers the cooked navigation zone's type in
/// every host (a cook reads it as a player does) and, where the engine offers its service, adds
/// the zone, agent and navigation managers to every scene, live ones included, and the navigation
/// domain (the zone's factory, and the catalog describing its types). Every host with a run gets
/// the NavigationSubsystem. What it adds through the service is recorded and taken out when the
/// plugin unloads; Unload takes the subsystem back, which the recording does not hold.
///
/// THE SCRIPT SURFACE IS GONE with the scripting: the Beef also published the agent component
/// and the states it reports to the process's script surfaces while the plugin was enabled.
public sealed class NavigationEnginePart : PluginPart
{
    public const string PluginIdentifier = "navigation";

    /// The package's manifest, carried as this part's own resource: see TerrainEnginePart.
    public const string ManifestResource = "Navigation.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        NavigationResources.RegisterAll();

        EnginePluginServices? engine = context.Find<EnginePluginServices>();
        if (engine != null)
        {
            // The managers NavigationScene.AddNavigationSceneManagers installs, one
            // contribution each and in its order, so each is taken out of the scenes by its
            // own type.
            EnginePluginServices.AddSceneManager(new SceneModuleContribution
            {
                Id = "navigation.zones",
                Install = scene => scene.AddSystem<NavMeshZoneComponentManager>(),
                SystemType = typeof(NavMeshZoneComponentManager),
            });

            EnginePluginServices.AddSceneManager(new SceneModuleContribution
            {
                Id = "navigation.agents",
                Install = scene => scene.AddSystem<NavAgentComponentManager>(),
                SystemType = typeof(NavAgentComponentManager),
            });

            EnginePluginServices.AddSceneManager(new SceneModuleContribution
            {
                Id = "navigation.scene",
                Install = scene => scene.AddSystem<NavigationSceneSystem>(),
                SystemType = typeof(NavigationSceneSystem),
            });

            _ = engine.AddDomain(NavigationDomain.Module);
        }

        _ = context.Subsystems?.AddSubsystem<NavigationSubsystem>();
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Subsystems?.RemoveSubsystem<NavigationSubsystem>();
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NavigationEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NavigationEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
