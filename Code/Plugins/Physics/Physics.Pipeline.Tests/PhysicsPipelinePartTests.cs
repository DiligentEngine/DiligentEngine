using System.Runtime.CompilerServices;
using Diligent.Engine.Composition;
using Diligent.Engine.Physics;
using Diligent.ModelImporter;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;
using PhysicsJolt;
using Xunit;

namespace Diligent.Physics.Pipeline.Tests;

/// The physics plugin's Pipeline part: what a tool that loads it can cook and create, and what
/// leaves with it.
///
/// THE PARTS ARE REGISTERED BY NAME, and the Engine parts are offered the engine's service: a C#
/// part registers as its assembly loads (PluginRegistry), and a Cook host loads a plugin's Engine
/// part beside its Pipeline one (HostRole.Loads), as TerrainEnginePartTests says.
[Collection("PhysicsPipeline")]
public sealed class PhysicsPipelinePartTests
{
    /// Loaded by a cook (which takes the Engine parts beside it, the Jolt backend's first), the
    /// host's registries gain the collision shape's and the physical material's builders and File >
    /// New's two creators, and a model's import gains physics' part; unloaded, all of them go.
    [Fact]
    public void ItsBuildersCreatorsAndModelImportPartArriveAndLeaveWithThePlugin()
    {
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsEnginePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsPipelinePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsJoltEnginePart).Module.ModuleHandle);
        BuilderRegistry builders = new BuilderRegistry();
        ImporterRegistry importers = new ImporterRegistry();
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelinePluginServices services = new PipelinePluginServices(
            new PipelineRegistries(builders, importers, creators));
        EnginePluginServices engine = new EnginePluginServices();
        SubsystemManager subsystems = new SubsystemManager();
        PluginHost host = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
        Assert.True(services.Attach(host));
        Assert.True(engine.Attach(host));
        Assert.True(host.AddRegistered().IsOk);
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, creators.Count);
        Assert.Null(ModelImportContributors.Find(PhysicsModelContributors.Id));

        PluginLoadReport report = new PluginLoadReport();
        host.Load(["physics", "physics_jolt"], report);
        Assert.Equal(2, report.Loaded.Count);

        // The collision shape cooks.
        Assert.NotNull(builders.Find(typeof(CollisionShapeAsset)));
        Assert.NotNull(builders.Find(typeof(PhysicalMaterialAsset)));
        Assert.Equal(2, builders.Count);

        // Physics imports no file of its own.
        Assert.Equal(0, importers.Count);

        // File > New offers a collision shape.
        Assert.NotNull(creators.FindByLabel("Collision Shape"));
        Assert.NotNull(creators.FindByLabel("Physical Material"));

        // A model's collision.
        Assert.NotNull(ModelImportContributors.Find(PhysicsModelContributors.Id));

        host.Unload();
        Assert.Equal(0, builders.Count);
        Assert.Equal(0, creators.Count);
        Assert.Null(ModelImportContributors.Find(PhysicsModelContributors.Id));

        // The cook tests here stand in for a host with the backend.
        JoltPhysics.Register();
    }
}
