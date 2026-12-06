using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using MemoryStream = Diligent.Core.IO.MemoryStream;

namespace Diligent.Runtime.Tests;

/// A plugin's settings type: what its part reads from the project's entry.
[Serialized(1)]
internal sealed partial class ProbeConfig
{
    public int Volume = 3;
    public string Name = "default";
}

/// Another type's settings, whose payload a ProbeConfig does not read.
[Serialized(1)]
internal sealed partial class OtherConfig
{
    public bool Flag;
}

/// The configured plugin's part: reads its settings when it loads.
internal sealed class ConfiguredPart : PluginPart
{
    public static int VolumeAtLoad { get; set; }

    public static bool OtherTypeRefused { get; set; }

    public override string PluginId => "configured";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ProbeConfig? config = context.Settings<ProbeConfig>();
        VolumeAtLoad = config is not null ? config.Volume : -1;
        OtherTypeRefused = context.Settings<OtherConfig>() is null;
    }
}

/// A part for the platform cases.
internal sealed class PlatformPart : PluginPart
{
    private readonly string m_id;

    public PlatformPart(string id) => m_id = id;

    public override string PluginId => m_id;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
    }
}

/// A document holding entries, as the project's manifest does.
[Serialized]
internal sealed partial class EntryList
{
    public List<EnabledPlugin> Plugins = [];
}

/// A project's plugin entries: where each is enabled (absent elsewhere, refused where its plugin
/// cannot run), its settings read by its part and written back by an editor, and kept verbatim
/// through XML and binary copies by whoever does not read them.
[Collection("Runtime")]
public class EnabledPluginTests
{
    [Fact]
    public void AnEntryLoadsWhereItIsEnabledIsAbsentElsewhereAndIsRefusedWhereItsPluginCannotRun()
    {
        // Naming no platforms is every platform the manifest supports.
        {
            PluginLoadReport web = new PluginLoadReport();
            LoadOn("Web", web, Entry("anywhere"), Entry("desktop"));
            Assert.Equal(["anywhere"], web.Loaded);
            Assert.Equal(["desktop"], web.NotEnabled);
            Assert.Empty(web.Refused);

            PluginLoadReport linux = new PluginLoadReport();
            LoadOn("Linux64", linux, Entry("anywhere"), Entry("desktop"));
            Assert.Equal(["anywhere", "desktop"], linux.Loaded);
        }

        // Naming platforms enables it on those alone.
        {
            PluginLoadReport web = new PluginLoadReport();
            LoadOn("Web", web, Entry("anywhere", "Win64", "Web"));
            Assert.Equal(["anywhere"], web.Loaded);

            PluginLoadReport linux = new PluginLoadReport();
            LoadOn("Linux64", linux, Entry("anywhere", "Win64", "Web"));
            Assert.Empty(linux.Loaded);
            Assert.Equal(["anywhere"], linux.NotEnabled);
        }

        // Naming a platform the manifest does not support is refused there, and reported.
        {
            PluginLoadReport web = new PluginLoadReport();
            LoadOn("Web", web, Entry("desktop", "Linux64", "Web"));
            PluginRefusal? refusal = web.FindRefusal("desktop");
            Assert.NotNull(refusal);
            Assert.Contains("enabled on Web, which it does not support", refusal.Reason,
                StringComparison.Ordinal);

            PluginLoadReport linux = new PluginLoadReport();
            LoadOn("Linux64", linux, Entry("desktop", "Linux64", "Web"));
            Assert.Equal(["desktop"], linux.Loaded);

            PluginManifest manifest = new PluginManifest();
            manifest.Platforms.Add(new PluginPlatform { Platform = "Linux64" });

            EnabledPlugin entry = Entry("desktop", "Linux64", "Web");
            Assert.Equal(PluginEnablement.Enabled, entry.EnablementOn(manifest, "Linux64"));
            Assert.Equal(PluginEnablement.Unsupported, entry.EnablementOn(manifest, "Web"));
            Assert.Equal(PluginEnablement.NotEnabled, entry.EnablementOn(manifest, "Win64"));

            List<string> unsupported = [];
            entry.UnsupportedPlatforms(manifest, unsupported);
            Assert.Equal(["Web"], unsupported);
        }
    }

    [Fact]
    public void APartReadsItsSettingsFromTheProjectsEntryAndAnEditorWritesThemBack()
    {
        EnabledPlugin entry = Entry("configured");
        ConfigXml(7, "seven", entry.Settings);

        using ConfiguredBed bed = new ConfiguredBed(entry);
        PluginHost host = bed.Host;

        Assert.Equal(7, ConfiguredPart.VolumeAtLoad);
        Assert.True(ConfiguredPart.OtherTypeRefused); // one settings type per plugin
        Assert.Single(host.Report.Loaded); // kept for whoever reports the project's plugins
        Assert.NotNull(host.Manifest("configured"));
        Assert.Equal("configured", host.Manifest("configured")!.Id);
        Assert.Null(host.Manifest("absent"));
        Assert.True(host.SettingsRead("configured"));

        // The editor's path: change the live object, write it into the entry, and it reads back.
        ProbeConfig? live = host.Settings("configured") as ProbeConfig;
        Assert.NotNull(live);
        Assert.Equal("seven", live.Name);
        live.Volume = 9;
        Assert.True(EnabledPlugin.WriteSettings(live, entry.Settings).IsOk);

        ProbeConfig reread = new ProbeConfig();
        Assert.True(EnabledPlugin.ReadSettings(entry.Settings.ToArray(), reread).IsOk);
        Assert.Equal(9, reread.Volume);
        Assert.Equal("seven", reread.Name);

        host.Unload();
        Assert.Empty(host.Report.Loaded);
        Assert.Null(host.Settings("configured"));
    }

    [Fact]
    public void AnEntryWithNoSettingsGivesTheDefaults()
    {
        ConfiguredPart.VolumeAtLoad = 0;

        using ConfiguredBed bed = new ConfiguredBed(Entry("configured"));
        Assert.Equal(3, ConfiguredPart.VolumeAtLoad);
        Assert.True(bed.Host.SettingsRead("configured"));
        bed.Host.Unload();
    }

    [Fact]
    public void SettingsThatDoNotReadAsTheTypeGiveTheDefaultsMarkedUnread()
    {
        EnabledPlugin entry = Entry("configured");
        OtherConfig other = new OtherConfig { Flag = true };
        Assert.True(EnabledPlugin.WriteSettings(other, entry.Settings).IsOk);

        using ConfiguredBed bed = new ConfiguredBed(entry);
        Assert.Equal(3, ConfiguredPart.VolumeAtLoad);
        Assert.False(bed.Host.SettingsRead("configured"));

        ProbeConfig? defaults = bed.Host.Settings("configured") as ProbeConfig;
        Assert.NotNull(defaults);

        // The defaults, not what the reader left.
        Assert.Equal("default", defaults.Name);

        bed.Host.Unload();

        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost none = new PluginHost(subsystems, HostRole.Player, "0.1.0");

        // A plugin not enabled has no settings object.
        Assert.Null(none.Settings("configured"));
    }

    [Fact]
    public void AnEntrysSettingsAreKeptVerbatimReadByNobodyThroughXmlAndBinaryCopies()
    {
        EntryList list = new EntryList();

        EnabledPlugin steam = Entry("steam", "Linux64", "Win64");
        const string Unknown = "<object name=\"mystery\"><i32 name=\"appId\">480</i32></object>";
        steam.Settings.AddRange(Encoding.UTF8.GetBytes(Unknown));
        list.Plugins.Add(steam);

        EnabledPlugin local = Entry("paperkid");
        local.Path = "Native";
        list.Plugins.Add(local);

        string first = WriteXml(list);
        Assert.Contains("480", first, StringComparison.Ordinal);

        EntryList read = new EntryList();
        ReadXml(first, read);
        Assert.Equal(2, read.Plugins.Count);
        Assert.Equal("steam", read.Plugins[0].Id);
        Assert.Equal(2, read.Plugins[0].Platforms.Count);
        Assert.Equal("Native", read.Plugins[1].Path);
        Assert.Empty(read.Plugins[1].Settings);
        Assert.Equal(first, WriteXml(read));

        // Through the binary serializer, as a copy of the manifest goes.
        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            ((ISerializable)read).Serialize(writer);
            Assert.True(writer.Status.IsOk);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        EntryList copied = new EntryList();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ((ISerializable)copied).Serialize(reader);
        Assert.True(reader.Status.IsOk);
        Assert.Equal(first, WriteXml(copied));
    }

    private static string Manifest(string id, params string[] platforms)
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Name = id,
            Version = "0.1.0",
            EngineVersion = "0.1",
        };

        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });

        foreach (string platform in platforms)
        {
            manifest.Platforms.Add(new PluginPlatform { Platform = platform });
        }

        return manifest.Write().Value;
    }

    private static EnabledPlugin Entry(string id, params string[] platforms)
    {
        EnabledPlugin entry = new EnabledPlugin { Id = id };
        entry.Platforms.AddRange(platforms);
        return entry;
    }

    /// What a player on <paramref name="platform"/> enables of the entries, over anywhere (every
    /// platform) and desktop (Linux64 and Win64).
    private static void LoadOn(string platform, PluginLoadReport outReport,
        params EnabledPlugin[] entries)
    {
        PlatformPart anywhere = new PlatformPart("anywhere");
        PlatformPart desktop = new PlatformPart("desktop");

        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0", platform);

        Assert.Equal(platform, host.Platform);
        Assert.True(host.AddLinked(Manifest("anywhere", "Linux64", "Win64", "Web"),
            new PluginPart[] { anywhere }).IsOk);
        Assert.True(host.AddLinked(Manifest("desktop", "Linux64", "Win64"),
            new PluginPart[] { desktop }).IsOk);

        host.Load(entries, outReport);
        host.Unload();
    }

    private static void ConfigXml(int volume, string name, List<byte> outSettings)
    {
        ProbeConfig config = new ProbeConfig { Volume = volume, Name = name };
        Assert.True(EnabledPlugin.WriteSettings(config, outSettings).IsOk);
    }

    private static string WriteXml(EntryList list)
    {
        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        SerializerContext context = factory(buffer, SerializeMode.Write);
        ((ISerializable)list).Serialize(context.Serializer);
        Assert.True(context.Serializer.Status.IsOk);
        context.Flush(buffer);
        return Encoding.UTF8.GetString(buffer.Bytes);
    }

    private static void ReadXml(string xml, EntryList list)
    {
        MemoryStream buffer = new MemoryStream();
        _ = buffer.Write(Encoding.UTF8.GetBytes(xml));
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SerializerFactory factory = XmlSerializerFactory();
        SerializerContext context = factory(buffer, SerializeMode.Read);
        ((ISerializable)list).Serialize(context.Serializer);
        Assert.True(context.Serializer.Status.IsOk);
    }

    /// The configured plugin, compiled in, enabled by an entry on a player.
    private sealed class ConfiguredBed : IDisposable
    {
        public ConfiguredBed(EnabledPlugin entry)
        {
            Entry = entry;
            Subsystems = new SubsystemManager();
            Part = new ConfiguredPart();
            Host = new PluginHost(Subsystems, HostRole.Player, "0.1.0", "Linux64");

            Assert.True(Host.AddLinked(Manifest("configured", "Linux64"),
                new PluginPart[] { Part }).IsOk);

            PluginLoadReport report = new PluginLoadReport();
            Host.Load(new[] { Entry }, report);
            Assert.Single(report.Loaded);
        }

        public SubsystemManager Subsystems { get; }

        public ConfiguredPart Part { get; }

        public PluginHost Host { get; }

        public EnabledPlugin Entry { get; }

        public void Dispose()
        {
            Host.Dispose();
            Subsystems.Dispose();
        }
    }
}
