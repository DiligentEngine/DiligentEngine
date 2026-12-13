using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Navigation.Tests;

/// The navigation plugin's parts: what a project that enables it gets from the Engine part and
/// the Pipeline one, and what leaves with the plugin.
///
/// THE PIPELINE PART'S LOAD CASE LIVES HERE, not with the cook: a Cook host loads a plugin's
/// Engine part beside its Pipeline one (HostRole.Loads), so the load is refused unless the
/// Engine part is in the build, which makes this assembly the one place both can be checked.
///
/// THE SCRIPT SURFACE CASE IS GONE with the scripting: the Beef also checked that the agent
/// component and the states it reports reached the process's script surfaces while the plugin
/// was enabled.
[Collection("navigation-plugin")]
public class NavigationEnginePartTests
{
    /// Loaded, it adds the zone, agent and navigation managers to scenes, its domain (the
    /// zone's factory), the cooked zone's type and the subsystem. Unloaded, all of it goes but
    /// the type, which a cooked file may still name.
    [Fact]
    public void ItsSceneManagersDomainAndSubsystemArriveAndLeaveWithThePlugin()
    {
        using SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices services = new EnginePluginServices();
        PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        Assert.True(services.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.False(
            SceneModuleContributions.Global.Contains(typeof(NavMeshZoneComponentManager)),
            "the engine adds none of its own");
        Assert.False(HasModule("navigation"));

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["navigation"], report);
        Assert.Single(report.Loaded);
        Assert.True(
            SceneModuleContributions.Global.Contains(typeof(NavMeshZoneComponentManager)));
        Assert.True(SceneModuleContributions.Global.Contains(typeof(NavAgentComponentManager)));
        Assert.True(SceneModuleContributions.Global.Contains(typeof(NavigationSceneSystem)));
        Assert.True(HasModule("navigation"));

        // A cook reads the zone.
        Assert.True(GlobalSerializableRegistry.Current.IsRegistered(NavigationZoneSource.StableTypeId));
        Assert.True(subsystems.HasSubsystem<NavigationSubsystem>());

        using Scene scene = new Scene("navigation-plugin");
        SceneModuleContributions.Global.InstallAll(scene);
        Assert.True(scene.HasSystem<NavMeshZoneComponentManager>());
        Assert.True(scene.HasSystem<NavAgentComponentManager>());
        Assert.True(scene.HasSystem<NavigationSceneSystem>());

        host.Unload();
        Assert.False(
            SceneModuleContributions.Global.Contains(typeof(NavMeshZoneComponentManager)));
        Assert.False(SceneModuleContributions.Global.Contains(typeof(NavAgentComponentManager)));
        Assert.False(SceneModuleContributions.Global.Contains(typeof(NavigationSceneSystem)));
        Assert.False(HasModule("navigation"));
        Assert.False(subsystems.HasSubsystem<NavigationSubsystem>());
    }

    /// Loaded by a cook (which takes the Engine part beside it), the host's registries gain the
    /// zone's builder and File > New's zone; unloaded, both go.
    [Fact]
    public void ItsBuilderAndCreatorArriveAndLeaveWithThePlugin()
    {
        BuilderRegistry builders = new BuilderRegistry();
        ImporterRegistry importers = new ImporterRegistry();
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelinePluginServices pipeline = new PipelinePluginServices(
            new PipelineRegistries(builders, importers, creators));
        using SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices engine = new EnginePluginServices();
        PluginHost host = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
        Assert.True(pipeline.Attach(host));
        Assert.True(engine.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, creators.Count);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["navigation"], report);
        Assert.Single(report.Loaded);

        // The zone cooks, and File > New offers a zone.
        Assert.NotNull(builders.Find(typeof(NavigationZoneAsset)));
        Assert.NotNull(creators.FindByLabel("Navigation Zone"));
        Assert.Equal(0, importers.Count);

        host.Unload();
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, creators.Count);
    }

    private static bool HasModule(string id)
    {
        foreach (DomainModule module in EngineComposition.Modules)
        {
            if (module.Id == id)
            {
                return true;
            }
        }

        return false;
    }
}
