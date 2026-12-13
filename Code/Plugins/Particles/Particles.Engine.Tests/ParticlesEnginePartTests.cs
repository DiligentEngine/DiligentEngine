using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Engine.Domain;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Particles.Tests;

/// The particles plugin's parts: what a project that enables it gets from the Engine part and
/// the Pipeline one, and what leaves with the plugin.
///
/// THE PIPELINE PART'S CASE LIVES HERE, not with the cook: a Cook host loads a plugin's Engine
/// part beside its Pipeline one (HostRole.Loads), so the load is refused unless the Engine part
/// is in the build, which means this assembly is where both can be checked at once.
public class ParticlesEnginePartTests
{
    private static ulong ManagerType =>
        TypeId.Of(typeof(ParticleEffectComponentManager).FullName!);

    /// Loaded, it adds the particle manager to scenes and the particles domain (the effect's
    /// factory); a host without a renderer gets no ParticleSubsystem. Unloaded, all of it goes.
    [Fact]
    public void ItsSceneManagerAndDomainArriveAndLeaveWithThePlugin()
    {
        SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices services = new EnginePluginServices();
        PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");
        Assert.True(services.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.False(SceneModuleContributions.Global.Contains(
            typeof(ParticleEffectComponentManager)), "the engine adds none of its own");
        Assert.False(HasModule("particles"));

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["particles"], report);
        Assert.Single(report.Loaded);
        Assert.True(SceneModuleContributions.Global.Contains(
            typeof(ParticleEffectComponentManager)));
        Assert.True(HasModule("particles"));
        Assert.False(subsystems.HasSubsystem<ParticleSubsystem>(), "no renderer to draw with");
        using Scene scene = new Scene("particles-plugin");
        SceneModuleContributions.Global.InstallAll(scene);
        Assert.True(scene.HasSystem<ParticleEffectComponentManager>());

        host.Unload();
        Assert.False(SceneModuleContributions.Global.Contains(
            typeof(ParticleEffectComponentManager)));
        Assert.False(HasModule("particles"));
    }

    /// Loaded by a cook (which takes the Engine part beside it), the host's registries gain the
    /// effect's builder and File > New's effect; unloaded, both go.
    [Fact]
    public void ItsBuilderAndCreatorArriveAndLeaveWithThePlugin()
    {
        BuilderRegistry builders = new BuilderRegistry();
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelinePluginServices pipeline =
            new PipelinePluginServices(new PipelineRegistries(builders, null, creators));
        SubsystemManager subsystems = new SubsystemManager();
        EnginePluginServices engine = new EnginePluginServices();
        PluginHost host = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
        Assert.True(pipeline.Attach(host));
        Assert.True(engine.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, creators.Count);

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["particles"], report);
        Assert.Single(report.Loaded);
        Assert.NotNull(builders.Find(typeof(ParticleEffectAsset)));
        Assert.NotNull(creators.FindByLabel("Particle Effect"));

        host.Unload();
        Assert.Null(builders.Find(typeof(ParticleEffectAsset)));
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
