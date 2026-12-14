using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Engine.Physics;
using Diligent.Physics.Pipeline;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;
using Diligent.Scenes;
using PhysicsJolt;
using Xunit;

namespace Terrain.Tests;

/// The terrain plugin's parts: what a project that enables it gets from the Engine part and the
/// Pipeline one, and what leaves with the plugin.
///
/// THE PIPELINE PART'S CASE LIVES HERE, not with the cook: a Cook host loads a plugin's Engine
/// part beside its Pipeline one (HostRole.Loads), so the load is refused unless the Engine part
/// is in the build, which makes this assembly the one place both can be checked.
///
/// THE SCRIPT SURFACE CASE IS GONE with the scripting: the Beef also checked that the terrain
/// component reached the process's script surfaces while the plugin was enabled.
public class TerrainEnginePartTests
{
    /// Loaded, it adds the terrain and vegetation managers to scenes and their domains (the
    /// factories); a host without a renderer gets neither subsystem. Unloaded, all of it goes. It
    /// depends on physics, which needs a backend: all three are enabled.
    [Fact]
    public void ItsSceneManagersAndDomainsArriveAndLeaveWithThePlugin()
    {
        LinkPhysics();
        SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices services = new EnginePluginServices();
        PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        Assert.True(services.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.False(SceneModuleContributions.Global.Contains(typeof(TerrainComponentManager)),
            "the engine adds none of its own");
        Assert.False(HasModule("terrain"));
        Assert.False(HasModule("vegetation"));

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["terrain", "physics", "physics_jolt"], report);
        Assert.Equal(3, report.Loaded.Count);

        // Physics first.
        Assert.Equal("physics_jolt", report.Loaded[0]);
        Assert.Equal("physics", report.Loaded[1]);
        Assert.Equal("terrain", report.Loaded[2]);
        Assert.True(SceneModuleContributions.Global.Contains(typeof(TerrainComponentManager)));
        Assert.True(SceneModuleContributions.Global.Contains(
            typeof(TerrainVegetationComponentManager)));
        Assert.True(HasModule("terrain"));
        Assert.True(HasModule("vegetation"));
        Assert.False(subsystems.HasSubsystem<TerrainSubsystem>(), "no renderer to draw with");
        Assert.False(subsystems.HasSubsystem<VegetationSubsystem>());

        using Scene scene = new Scene("terrain-plugin");
        SceneModuleContributions.Global.InstallAll(scene);
        Assert.True(scene.HasSystem<TerrainComponentManager>());
        Assert.True(scene.HasSystem<TerrainVegetationComponentManager>());

        host.Unload();
        Assert.False(SceneModuleContributions.Global.Contains(typeof(TerrainComponentManager)));
        Assert.False(SceneModuleContributions.Global.Contains(
            typeof(TerrainVegetationComponentManager)));
        Assert.False(HasModule("terrain"));
        Assert.False(HasModule("vegetation"));
    }

    /// Loaded by a cook (which takes the Engine part beside it), the host's registries gain the
    /// terrain's, splatmap's and mask's builders, the splatmap and mask importers and File >
    /// New's three; unloaded, all of them go.
    [Fact]
    public void ItsBuildersImportersAndCreatorsArriveAndLeaveWithThePlugin()
    {
        LinkPhysics();
        BuilderRegistry builders = new BuilderRegistry();
        ImporterRegistry importers = new ImporterRegistry();
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelinePluginServices pipeline = new PipelinePluginServices(
            new PipelineRegistries(builders, importers, creators));
        SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices engine = new EnginePluginServices();
        PluginHost host = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
        Assert.True(pipeline.Attach(host));
        Assert.True(engine.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, importers.Count);
        Assert.Equal(0, creators.Count);

        PluginLoadReport report = new PluginLoadReport();

        // Terrain depends on physics.
        host.Load(["terrain", "physics", "physics_jolt"], report);
        Assert.Equal(3, report.Loaded.Count);
        Assert.NotNull(builders.Find(typeof(TerrainAsset)));
        Assert.NotNull(builders.Find(typeof(SplatmapAsset)));
        Assert.NotNull(builders.Find(typeof(VegetationMaskAsset)));
        Assert.Equal(2, importers.Count);
        Assert.NotNull(creators.FindByLabel("Terrain"));
        Assert.NotNull(creators.FindByLabel("Splatmap"));
        Assert.NotNull(creators.FindByLabel("Vegetation Mask"));

        host.Unload();
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, importers.Count);
        Assert.Equal(0, creators.Count);
    }

    /// The physics plugins' parts, which terrain depends on, registered: nothing here touches their
    /// assemblies before the host is made (see PluginRegistry).
    private static void LinkPhysics()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsEnginePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsPipelinePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsJoltEnginePart).Module.ModuleHandle);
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
