using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

namespace Diligent.Engine.Project.Tests;

/// A part for the status cases.
public sealed class StatusPart : PluginPart
{
    private readonly string m_id;

    public StatusPart(string id) => m_id = id;

    public override string PluginId => m_id;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
    }
}

/// The project's plugins list: appended, so a manifest without it opens with none; an entry kept as
/// written (its platforms and its settings, whether or not any plugin here reads them) through a
/// save, a reopen and the dist copy; and what became of each entry in a host.
public sealed class PluginsListTests
{
    private const string Scratch = "scratch_project_plugins";

    [Fact]
    public void ThePluginsListIsAppendedAndAnEntryNoPluginHereReadsIsKeptAsWritten()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        {
            NativeFileSystem fs = new NativeFileSystem(Scratch);
            ProjectSettings created = new ProjectSettings { Name = "P" };
            Assert.True(ProjectManifest.Save(fs, created).IsOk);
        }

        // Saved before the list: its key stripped from what the save wrote.
        {
            string older = System.IO.File.ReadAllText(path);
            int start = older.IndexOf("<array name=\"plugins\"", StringComparison.Ordinal);
            Assert.True(start >= 0, older);
            int close = older.IndexOf("/>", start, StringComparison.Ordinal);
            Assert.True(close > start);
            older = older.Remove(start, close + 2 - start);
            System.IO.File.WriteAllText(path, older);
        }

        const string Unknown =
            "<object name=\"mystery\"><i32 name=\"appId\">480</i32></object>";
        {
            NativeFileSystem fs = new NativeFileSystem(Scratch);
            ProjectSettings settings = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, settings).IsOk);
            Assert.Empty(settings.Plugins);

            EnabledPlugin steam = new EnabledPlugin { Id = "steam" };
            steam.Platforms.Add("Linux64");
            steam.Platforms.Add("Win64");
            steam.Settings.AddRange(Encoding.UTF8.GetBytes(Unknown));
            settings.Plugins.Add(steam);
            settings.Plugins.Add(new EnabledPlugin { Id = "game", Path = "Native" });
            Assert.True(ProjectManifest.Save(fs, settings).IsOk);
        }

        string saved = System.IO.File.ReadAllText(path);
        Assert.True(saved.Contains("<i32 name=\"appId\">480</i32>", StringComparison.Ordinal),
            saved);
        {
            NativeFileSystem fs = new NativeFileSystem(Scratch);
            ProjectSettings settings = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, settings).IsOk);
            Assert.Equal(2, settings.Plugins.Count);
            Assert.NotNull(settings.FindPlugin("steam"));
            Assert.Equal(2, settings.FindPlugin("steam")!.Platforms.Count);
            Assert.Equal("Native", settings.FindPlugin("game")!.Path);
            Assert.Null(settings.FindPlugin("absent"));
            Assert.True(ProjectManifest.Save(fs, settings).IsOk);
            Assert.True(System.IO.File.ReadAllText(path) == saved,
                "read and written back unchanged");

            ProjectSettings dist = new ProjectSettings();
            Assert.True(ProjectManifest.Copy(settings, dist).IsOk);
            Assert.NotNull(dist.FindPlugin("steam"));
            string copied = Encoding.UTF8.GetString(
                dist.FindPlugin("steam")!.Settings.ToArray());
            Assert.True(copied.Contains("\"appId\">480<", StringComparison.Ordinal), copied);
        }
    }

    [Fact]
    public void EachEntrysStatusLoadedNotEnabledRefusedOrMissingWithItsReason()
    {
        StatusPart here = new StatusPart("here");
        StatusPart webOnly = new StatusPart("web_only");
        StatusPart stale = new StatusPart("stale");
        StatusPart later = new StatusPart("later");

        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host =
            new PluginHost(subsystems, HostRole.Player, "0.1.0", "Linux64");
        Assert.True(host.AddLinked(Manifest("here", "Linux64"), new PluginPart[] { here }).IsOk);
        Assert.True(host.AddLinked(Manifest("web_only", "Web"),
            new PluginPart[] { webOnly }).IsOk);
        Assert.True(host.AddLinked(Manifest("stale", "Linux64", "0.0"),
            new PluginPart[] { stale }).IsOk);
        Assert.True(host.AddLinked(Manifest("later", "Linux64"),
            new PluginPart[] { later }).IsOk);

        List<EnabledPlugin> entries =
        [
            Entry("here", "Linux64", "Win64"),
            Entry("web_only"),
            Entry("stale"),
            Entry("absent"),
        ];
        host.Load(entries, new PluginLoadReport());

        PluginStatus loaded = new PluginStatus();
        PluginStatus.Of(entries[0], host, loaded);
        Assert.Equal(PluginState.Loaded, loaded.State);
        Assert.Empty(loaded.Reason);
        Assert.True((loaded.UnsupportedPlatforms.Count == 1)
            && (loaded.UnsupportedPlatforms[0] == "Win64"));

        PluginStatus notEnabled = new PluginStatus();
        PluginStatus.Of(entries[1], host, notEnabled);
        Assert.Equal(PluginState.NotEnabled, notEnabled.State);
        Assert.Contains("is not enabled on Linux64", notEnabled.Reason, StringComparison.Ordinal);

        PluginStatus refused = new PluginStatus();
        PluginStatus.Of(entries[2], host, refused);
        Assert.Equal(PluginState.Refused, refused.State);
        Assert.Contains("needs engine 0.0", refused.Reason, StringComparison.Ordinal);

        PluginStatus missing = new PluginStatus();
        PluginStatus.Of(entries[3], host, missing);
        Assert.Equal(PluginState.Missing, missing.State);
        Assert.Contains("is not in this build", missing.Reason, StringComparison.Ordinal);
        Assert.Equal("missing", PluginStateNames.NameOf(PluginState.Missing));

        // Linked here, and enabled after the host loaded the project's plugins.
        PluginStatus pending = new PluginStatus();
        PluginStatus.Of(Entry("later"), host, pending);
        Assert.Equal(PluginState.Pending, pending.State);
        Assert.Contains("loads when the project next opens", pending.Reason,
            StringComparison.Ordinal);
        Assert.Equal("pending", PluginStateNames.NameOf(PluginState.Pending));

        PluginStatus noHost = new PluginStatus();
        PluginStatus.Of(entries[0], null, noHost);
        Assert.Equal(PluginState.Missing, noHost.State);
        Assert.Contains("this host loads no plugins", noHost.Reason, StringComparison.Ordinal);
        host.Unload();
    }

    private static string Manifest(string id, string platform, string engineVersion = "0.1")
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Version = "0.1.0",
            EngineVersion = engineVersion,
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = platform });
        return manifest.Write().Value;
    }

    private static EnabledPlugin Entry(string id, params string[] platforms)
    {
        EnabledPlugin entry = new EnabledPlugin { Id = id };
        foreach (string platform in platforms)
        {
            entry.Platforms.Add(platform);
        }

        return entry;
    }
}
