using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// A plugin's Pipeline part: an importer and a creator through the service, and a builder the host
/// has no registry for.
public sealed class ImportingPart : PluginPart
{
    private static bool s_builderRefused;

    public static bool BuilderRefused
    {
        get => s_builderRefused;
        private set => s_builderRefused = value;
    }

    public override string PluginId => "importing";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override void Load(PluginContext context)
    {
        PipelinePluginServices? services = context?.Find<PipelinePluginServices>();
        if (services == null)
        {
            return;
        }

        _ = services.AddImporter(new FakeImporter("Plugin"));
        _ = services.AddCreator(new AssetCreator("Plugin Thing", string.Empty,
            typeof(FakeImporter), at => null));
        BuilderRefused = !services.AddBuilder(null!);
    }
}

/// The registries give a key to each entry and take that entry back out by it; and what a plugin's
/// Pipeline part adds through PipelinePluginServices leaves when the plugin unloads, the host's own
/// entries staying.
public sealed class PipelinePluginServicesTests
{
    private static readonly string[] Entries = ["importing"];

    [Fact]
    public void EachRegistryRemovesByTheKeyItGave()
    {
        ImporterRegistry importers = new ImporterRegistry();
        Assert.Equal(0u, importers.Register(null));
        ulong first = importers.Register(new FakeImporter("First"));
        ulong second = importers.Register(new FakeImporter("Second"));
        Assert.True((first != 0) && (second != 0) && (first != second));
        Assert.True(importers.Unregister(first));
        Assert.False(importers.Unregister(first), "removed already");
        Assert.Equal(1, importers.Count);
        Assert.Equal("Second", importers.FindFor("fak")!.Label);

        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        ulong key = creators.Register(new AssetCreator("Thing", string.Empty,
            typeof(FakeImporter), at => null));
        Assert.NotEqual(0u, key);
        Assert.True(creators.Unregister(key));
        Assert.Equal(0, creators.Count);

        BuilderRegistry builders = new BuilderRegistry();
        Assert.Equal(0u, builders.Register(null));
        Assert.False(builders.Unregister(1));
    }

    [Fact]
    public void APipelinePartsAdditionsLeaveWithThePluginTheHostsStay()
    {
        ImporterRegistry importers = new ImporterRegistry();
        _ = importers.Register(new FakeImporter("Host"));
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        PipelinePluginServices services =
            new PipelinePluginServices(new PipelineRegistries(null, importers, creators));
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Mcp, "0.1.0");
        Assert.True(services.Attach(host));

        PluginManifest manifest = new PluginManifest
        {
            Id = "importing",
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Pipeline" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        ImportingPart importing = new ImportingPart();
        Assert.True(host.AddLinked(manifest.Write().Value,
            new PluginPart[] { importing }).IsOk);
        PluginLoadReport report = new PluginLoadReport();
        host.Load(Entries, report);
        Assert.Single(report.Loaded);
        Assert.Equal(2, importers.Count);
        Assert.NotNull(creators.FindByLabel("Plugin Thing"));
        Assert.True(ImportingPart.BuilderRefused, "no builder registry: nothing added");

        host.Unload();
        Assert.Equal(1, importers.Count);
        Assert.Equal("Host", importers.FindFor("fak")!.Label);
        Assert.Equal(0, creators.Count);
    }
}
