using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Runtime;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Project.Tests;

/// A linked part carrying its plugin's manifest.
public sealed class DiscoveredPart : PluginPart
{
    private readonly string m_id;
    private readonly string m_manifest;

    public DiscoveredPart(string id, string manifest)
    {
        m_id = id;
        m_manifest = manifest;
    }

    public override string PluginId => m_id;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => m_manifest;

    public override void Load(PluginContext context)
    {
    }
}

/// What a project could enable: its packages no entry names, by folder, each with why it is not
/// offered when it is not, then the linked plugins no entry enables.
public sealed class PluginDiscoveryTests
{
    private const string Root = "scratch_plugin_discovery";

    [Fact]
    public void APackageNoEntryNamesAndALinkedPluginNoEntryEnablesAreAvailable()
    {
        using ProjectScratch scratch = new ProjectScratch(Root);
        Assert.True(CreateDirectory($"{Root}/Plugins"));
        Package("Fresh", Manifest("fresh"));
        Package("Broken", "<root>not a manifest");
        Package("Old", Manifest("old", "0.0"));
        string taken = Manifest("taken");
        Package("Taken", taken);
        Package("Named", Manifest("named"));
        Package("Linked", Manifest("linked"));
        Assert.True(CreateDirectory($"{Root}/Plugins/NoPackage"));

        ProjectSettings settings = new ProjectSettings();
        settings.Plugins.Add(new EnabledPlugin { Id = "taken" });
        settings.Plugins.Add(new EnabledPlugin { Id = "named", Path = "Plugins/Named" });

        List<PluginPart> parts =
        [
            new DiscoveredPart("offered", Manifest("offered")),
            new DiscoveredPart("linked", Manifest("linked")),
            new DiscoveredPart("taken", taken),
        ];

        List<AvailablePlugin> found = [];
        PluginDiscovery.Discover(Root, settings, parts.ToArray(), found);

        // Broken, Fresh, Linked, Old, Taken by folder; then the linked plugins no entry enables.
        Assert.True(found.Count == 7, $"{found.Count} found");
        Assert.True((found[0].Path == "Plugins/Broken")
            && found[0].Problem.Contains("does not read", StringComparison.Ordinal),
            found[0].Problem);
        Assert.True((found[1].Id == "fresh") && (found[1].Problem.Length == 0)
            && (found[1].Name == "The fresh") && (found[1].Version == "1.0.0"));
        Assert.True((found[1].Parts.Count == 1) && (found[1].Parts[0] == "Engine")
            && (found[1].Platforms[0] == "Linux64"));
        Assert.True(found[2].Problem.Contains("is linked into this build", StringComparison.Ordinal),
            found[2].Problem);
        Assert.True(found[3].Problem.Length != 0, "built for an older engine");
        Assert.True(
            found[4].Problem.Contains("already enabled, as the engine's", StringComparison.Ordinal),
            found[4].Problem);
        Assert.True((found[5].Id == "linked") && (found[5].Path.Length == 0)
            && (found[5].Problem.Length == 0));
        Assert.True((found[6].Id == "offered") && (found[6].Path.Length == 0));
    }

    private static string Manifest(string id, string engine = "0.1")
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Name = $"The {id}",
            Version = "1.0.0",
            EngineVersion = engine,
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = "Linux64" });
        return manifest.Write().Value;
    }

    private static void Package(string folder, string xml)
    {
        string dir = $"{Root}/Plugins/{folder}";
        Assert.True(CreateDirectory(dir));
        Assert.True(WriteFile(Diligent.Core.IO.Path.Join(dir, "Plugin.xml"),
            Encoding.UTF8.GetBytes(xml)).IsOk);
    }
}
