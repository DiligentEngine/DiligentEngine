using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Runtime;
using Diligent.Settings;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// The fixture plugin's settings, labelled as the project's settings are.
[Serialized(1)]
public sealed partial class MeterSettings
{
    [Setting("Volume")]
    [Range(0, 10, 1)]
    public uint Volume = 3;

    [Setting("Loud")]
    public bool Loud;

    [Setting("Greeting")]
    public string Greeting = "hello";
}

/// The meter plugin's part: it asks for its settings, and the suite reads them through it.
public sealed class MeterPart : PluginPart
{
    public static MeterSettings? Settings { get; set; }

    public override string PluginId => "meter";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context) =>
        Settings = context.Settings<MeterSettings>();

    public override void Unload(PluginContext context) => Settings = null;
}

/// The project's plugins through the tools. A plugin compiled into this suite, with a settings
/// type labelled as the project's settings are, is enabled from the project's entries by a plugin
/// host; plugin_list reports every entry against it and plugin_settings_set changes the enabled
/// plugin's settings, while an entry whose plugin is missing keeps its settings exactly as
/// written; and plugin_enable and plugin_disable change the list.
///
/// A COLLECTION of its own: `MeterPart.Settings` is a static the cases read through, as the
/// Beef's was, and two classes loading the meter at once would share it.
[Collection("MeterPlugin")]
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class PluginToolsTests
{
    [Fact]
    public void AnAgentListsTheProjectsPluginsAndSetsAnEnabledPluginsSettings()
    {
        string dir = Scratch("mcp_plugins");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            PluginTools.Register(server, session);
            int changed = 0;
            session.OnSettingsChanged = () => changed++;

            // No script language, so the list holds only what this case enables.
            JsonValue create = With(With(Obj(), "directory", dir), "name", "Plugins");
            create.Set("languages", JsonValue.MakeArray());
            _ = CallOk(server, "project_create", create);
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            // Nor physics, which a new project enables: the list holds the test's plugins alone.
            session.Project!.Settings.Plugins.Clear();
            Assert.True(session.Project.SaveSettings().IsOk);

            // The project enables the meter (here and on the web, which its manifest lacks) and a
            // plugin this build does not have, whose settings nothing here can read.
            ProjectSettings settings = session.Project!.Settings;
            EnabledPlugin meter = new EnabledPlugin { Id = "meter" };
            meter.Platforms.Add(PluginHost.HostPlatform);
            meter.Platforms.Add("Web");
            settings.Plugins.Add(meter);
            EnabledPlugin steam = new EnabledPlugin { Id = "steam" };
            const string Unknown = "<object name=\"mystery\"><i32 name=\"appId\">480</i32></object>";
            steam.Settings.AddRange(Encoding.UTF8.GetBytes(Unknown));
            settings.Plugins.Add(steam);
            Assert.True(session.Project.SaveSettings().IsOk);

            // The host's own plugins (project_open enabled the ones it links, none here): every
            // entry is missing, and nothing can be set.
            Assert.NotNull(session.Plugins);
            {
                JsonValue listed = CallOk(server, "plugin_list", Obj());
                Assert.Equal("missing",
                    listed.Get("plugins")!.At(0)!.Get("state")!.AsString());
                Assert.Contains("not in this build; its settings are kept as written",
                    CallErr(server, "plugin_settings_set", SettingsArgs("meter", Obj())));
            }

            // With no plugin host at all, the same, said so.
            session.Plugins = null;
            Assert.Contains("this host loads no plugins; its settings are kept as written",
                CallErr(server, "plugin_settings_set", SettingsArgs("meter", Obj())));

            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, HostRole.Mcp,
                EngineVersion.Version);
            MeterPart part = new MeterPart();
            Assert.True(host.AddLinked(MeterManifest(), [part]).IsOk);
            host.Load(settings.Plugins, new PluginLoadReport());
            Assert.NotNull(MeterPart.Settings);
            session.Plugins = host;

            {
                JsonValue listed = CallOk(server, "plugin_list", Obj());
                Assert.Equal(PluginHost.HostPlatform, listed.Get("platform")!.AsString());
                JsonValue plugins = listed.Get("plugins")!;
                Assert.Equal(2, plugins.Count);
                JsonValue first = plugins.At(0)!;
                Assert.Equal("meter", first.Get("id")!.AsString());
                Assert.Equal("loaded", first.Get("state")!.AsString());
                Assert.Equal("Meter", first.Get("name")!.AsString());
                Assert.Equal("1.2.0", first.Get("version")!.AsString());
                Assert.True((first.Get("unsupportedPlatforms")!.Count == 1)
                    && (first.Get("unsupportedPlatforms")!.At(0)!.AsString() == "Web"));
                Assert.Equal(3.0, first.Get("settings")!.Get("volume")!.AsNumber());
                Assert.Equal("hello", first.Get("settings")!.Get("greeting")!.AsString());
                Assert.True(first.Get("settingsEditable")!.AsBool());
                JsonValue second = plugins.At(1)!;
                Assert.Equal("missing", second.Get("state")!.AsString());
                Assert.Contains("not in this build", second.Get("reason")!.AsString());
                Assert.True(second.Get("settings")!.IsNull);
                Assert.False(second.Get("settingsEditable")!.AsBool());
            }

            // Refusals change nothing: a setting it does not have, a value out of range, a
            // missing plugin, an id the project does not enable.
            {
                Assert.Contains(
                    "has no setting 'volumme' (its settings: volume, loud, greeting)",
                    CallErr(server, "plugin_settings_set",
                        SettingsArgs("meter", With(Obj(), "volumme", 5))));
                _ = CallErr(server, "plugin_settings_set", SettingsArgs("meter",
                    With(With(Obj(), "volume", 11), "greeting", "never")));
                Assert.Equal("hello", MeterPart.Settings!.Greeting);
                Assert.Contains("not in this build; its settings are kept as written",
                    CallErr(server, "plugin_settings_set", SettingsArgs("steam", Obj())));
                _ = CallErr(server, "plugin_settings_set", SettingsArgs("absent", Obj()));
                Assert.Equal(0, changed);
            }

            // A change reaches the plugin at once, the project's entry and the saved manifest.
            {
                JsonValue change = With(Obj(), "volume", 7);
                change.Set("loud", JsonValue.MakeBool(true));
                JsonValue set = CallOk(server, "plugin_settings_set",
                    SettingsArgs("meter", change));
                Assert.Equal(1, changed);
                Assert.Equal(7.0, set.Get("settings")!.Get("volume")!.AsNumber());
                Assert.Equal(7u, MeterPart.Settings!.Volume);
                Assert.True(MeterPart.Settings.Loud);
                Assert.Equal("hello", MeterPart.Settings.Greeting);
            }

            host.Unload();
            owner.Close(session);

            using EditorProject reopened = EditorProject.Open(dir)!;
            Assert.NotNull(reopened);
            EnabledPlugin? saved = reopened.Settings.FindPlugin("meter");
            Assert.NotNull(saved);
            MeterSettings reread = new MeterSettings();
            Assert.True(EnabledPlugin.ReadSettings(saved!.Settings.ToArray(), reread).IsOk);
            Assert.Equal(7u, reread.Volume);
            Assert.True(reread.Loud);
            EnabledPlugin? kept = reopened.Settings.FindPlugin("steam");
            Assert.NotNull(kept);
            Assert.Contains("<i32 name=\"appId\">480</i32>", SettingsText(kept!));
        }
        finally
        {
            MeterPart.Settings = null;
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void AnAgentEnablesAndDisablesPluginsInTheProject()
    {
        string dir = Scratch("mcp_plugins_enable");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            PluginTools.Register(server, session);

            // No script language, so the list holds only what this case enables.
            JsonValue create = With(With(Obj(), "directory", dir), "name", "Enable");
            create.Set("languages", JsonValue.MakeArray());
            _ = CallOk(server, "project_create", create);
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            // Nor physics, which a new project enables: the list holds the test's plugins alone.
            session.Project!.Settings.Plugins.Clear();
            Assert.True(session.Project.SaveSettings().IsOk);

            // The host knows the meter (this platform only), so its platforms are checked against
            // it.
            using SubsystemManager subsystems = new SubsystemManager();
            using PluginHost host = new PluginHost(subsystems, HostRole.Mcp,
                EngineVersion.Version);
            Assert.True(host.AddLinked(MeterManifest(), [new MeterPart()]).IsOk);
            session.Plugins = host;

            // Refusals leave the list as it was.
            string elsewhere = (PluginHost.HostPlatform == "Web") ? "Linux64" : "Web";
            Assert.Contains($"plugin 'meter' does not support {elsewhere} (it supports: ",
                CallErr(server, "plugin_enable", EnableArgs("meter", elsewhere)));
            _ = CallErr(server, "plugin_enable", EnableArgs("Steam!"));
            Assert.Contains("'Nowhere' holds no plugin manifest", CallErr(server,
                "plugin_enable", With(With(Obj(), "id", "game"), "path", "Nowhere")));
            Assert.Empty(session.Project!.Settings.Plugins);

            // The meter here, and a plugin this build does not know, which only the project can
            // hold.
            {
                JsonValue enabled = CallOk(server, "plugin_enable",
                    EnableArgs("meter", PluginHost.HostPlatform));
                Assert.Equal(1, enabled.Get("plugins")!.Count);
                Assert.Equal(PluginHost.HostPlatform,
                    enabled.Get("plugins")!.At(0)!.Get("platforms")!.At(0)!.AsString());

                // This host offers it but loaded the project's plugins before it was enabled: it
                // is pending, loaded when the project next opens, not missing from the build.
                Assert.Equal("pending", enabled.Get("plugins")!.At(0)!.Get("state")!.AsString());
                Assert.Contains("loads when the project next opens",
                    enabled.Get("plugins")!.At(0)!.Get("reason")!.AsString());
            }

            Assert.Equal("missing", CallOk(server, "plugin_enable",
                EnableArgs("steam", "Linux64", "Win64")).Get("plugins")!.At(1)!.Get("state")!
                .AsString());

            // Enabling again changes its platforms and keeps its settings.
            EnabledPlugin? entry = session.Project.Settings.FindPlugin("steam");
            Assert.NotNull(entry);
            const string Kept = "<i32 name=\"appId\">480</i32>";
            entry!.Settings.AddRange(Encoding.UTF8.GetBytes(Kept));
            _ = CallOk(server, "plugin_enable", EnableArgs("steam"));
            entry = session.Project.Settings.FindPlugin("steam");
            Assert.NotNull(entry);
            Assert.Empty(entry!.Platforms);
            Assert.Equal(Kept, SettingsText(entry));

            // Disabling removes the entry and keeps its settings, which enabling it again brings
            // back; one the project does not enable is refused.
            Assert.Equal(1, CallOk(server, "plugin_disable", With(Obj(), "id", "steam"))
                .Get("plugins")!.Count);
            _ = CallErr(server, "plugin_disable", With(Obj(), "id", "steam"));
            _ = CallOk(server, "plugin_enable", EnableArgs("steam", "Linux64"));
            entry = session.Project.Settings.FindPlugin("steam");
            Assert.True((entry != null) && (SettingsText(entry!) == Kept), "its settings back");
            _ = CallOk(server, "plugin_disable", With(Obj(), "id", "steam"));

            owner.Close(session);

            using EditorProject reopened = EditorProject.Open(dir)!;
            Assert.NotNull(reopened);
            Assert.Single(reopened.Settings.Plugins);
            Assert.Equal("meter", reopened.Settings.Plugins[0].Id);
            EnabledPlugin? off = reopened.Settings.FindDisabledPlugin("steam");
            Assert.True(off != null, "saved with the project");
            Assert.Equal(Kept, SettingsText(off!));
            Assert.True((off!.Platforms.Count == 1) && (off.Platforms[0] == "Linux64"));
        }
        finally
        {
            MeterPart.Settings = null;
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// plugin_list offers what the project could enable: a package extracted into its Plugins
    /// folder, until plugin_enable names it, and a plugin this host links that no entry enables.
    [Fact]
    public void PluginListOffersAnExtractedPackageAndALinkedPluginNoEntryEnables()
    {
        string dir = Scratch("mcp_plugin_available");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            List<PluginPart> parts = [new ListedPart(MeterManifest())];
            owner.PluginParts = parts;
            ProjectOpenTools.Register(server, session, owner);
            PluginTools.Register(server, session);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Offers"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            {
                PluginManifest lantern = new PluginManifest
                {
                    Id = "lantern",
                    Name = "Lantern",
                    Version = "0.3.0",
                    EngineVersion = EngineVersion.Version,
                };

                lantern.Parts.Add(new PluginManifestPart { Kind = "Engine" });
                lantern.Platforms.Add(new PluginPlatform
                {
                    Platform = PluginHost.HostPlatform,
                });
                string packageDir = Diligent.Core.IO.Path.Join(dir, "Plugins/Lantern");
                _ = CreateDirectory(Diligent.Core.IO.Path.Join(dir, "Plugins"));
                _ = CreateDirectory(packageDir);
                Assert.True(lantern.Write().TryGetValue(out string? xml));
                Assert.True(WriteFile(Diligent.Core.IO.Path.Join(packageDir, "Plugin.xml"),
                    Encoding.UTF8.GetBytes(xml!)).IsOk);
            }

            Assert.True(Offered(server, "lantern"), "the extracted package");
            Assert.True(Offered(server, "meter"), "the linked plugin no entry enables");
            _ = CallOk(server, "plugin_enable",
                With(With(Obj(), "id", "lantern"), "path", "Plugins/Lantern"));
            Assert.False(Offered(server, "lantern"), "an entry now");

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// plugin_scaffold makes the game's package (Engine by default) and enables it, adds the parts
    /// asked for that it lacks in load order, and refuses parts all there or a name that is no
    /// part, touching nothing.
    [Fact]
    public void AnAgentScaffoldsTheGamesPackageAndAddsPartsToIt()
    {
        string dir = Scratch("mcp_plugin_scaffold");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            PluginTools.Register(server, session);
            int changed = 0;
            session.OnSettingsChanged = () => changed++;
            Assert.Contains(McpTools.NoProject, CallErr(server, "plugin_scaffold", Obj()));
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Spin Game"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            {
                JsonValue made = CallOk(server, "plugin_scaffold", Obj());
                Assert.True((made.Get("id")!.AsString() == "spingame")
                    && (made.Get("path")!.AsString() == "Plugins/SpinGame"));
                Assert.True((made.Get("parts")!.Count == 1)
                    && (made.Get("parts")!.At(0)!.AsString() == "Engine"));
            }

            Assert.Equal(1, changed);
            Assert.NotNull(session.Project!.Settings.FindPlugin("spingame"));
            {
                JsonValue parts = JsonValue.MakeArray();
                parts.Add(JsonValue.MakeString("Editor"));
                parts.Add(JsonValue.MakeString("Engine"));
                parts.Add(JsonValue.MakeString("Tooling"));
                JsonValue arguments = Obj();
                arguments.Set("parts", parts);
                JsonValue added = CallOk(server, "plugin_scaffold", arguments);
                JsonValue kinds = added.Get("parts")!;
                Assert.True((kinds.Count == 3) && (kinds.At(0)!.AsString() == "Engine")
                    && (kinds.At(1)!.AsString() == "Tooling")
                    && (kinds.At(2)!.AsString() == "Editor"));
            }

            // A C# PART, where the Beef's scaffold wrote a BeefProj.toml and a .bf: the package is
            // the project's own code either way.
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir,
                "Plugins/SpinGame/SpinGame.Tooling/SpinGameToolingPart.cs")));

            Assert.StartsWith("every part asked for is there already",
                CallErr(server, "plugin_scaffold", Obj()));
            JsonValue bad = Obj();
            JsonValue badParts = JsonValue.MakeArray();
            badParts.Add(JsonValue.MakeString("Renderer"));
            bad.Set("parts", badParts);
            Assert.Contains("takes part kinds", CallErr(server, "plugin_scaffold", bad));
            Assert.Equal(2, changed);

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// The meter's manifest: supported on this platform alone.
    private static string MeterManifest()
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = "meter",
            Name = "Meter",
            Version = "1.2.0",
            EngineVersion = EngineVersion.Version,
        };

        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        return xml!;
    }

    /// Whether plugin_list offers `id` under `available`.
    private static bool Offered(McpServer server, string id)
    {
        JsonValue listed = CallOk(server, "plugin_list", Obj());
        JsonValue available = listed.Get("available")!;
        for (int i = 0; i < available.Count; i++)
        {
            if (available.At(i)!.Get("id")!.AsString() == id)
            {
                return available.At(i)!.Get("offered")!.AsBool();
            }
        }

        return false;
    }

    private static JsonValue SettingsArgs(string id, JsonValue settings)
    {
        JsonValue arguments = With(Obj(), "id", id);
        arguments.Set("settings", settings);
        return arguments;
    }

    private static JsonValue EnableArgs(string id, params string[] platforms)
    {
        JsonValue arguments = With(Obj(), "id", id);
        JsonValue list = JsonValue.MakeArray();
        foreach (string platform in platforms)
        {
            list.Add(JsonValue.MakeString(platform));
        }

        arguments.Set("platforms", list);
        return arguments;
    }

    private static string SettingsText(EnabledPlugin entry) =>
        Encoding.UTF8.GetString(entry.Settings.ToArray());

    /// A linked part carrying its plugin's manifest, as a registered part does.
    private sealed class ListedPart : PluginPart
    {
        private readonly string m_manifest;

        public ListedPart(string manifest) => m_manifest = manifest;

        public override string PluginId => "meter";

        public override PluginPartKind Kind => PluginPartKind.Engine;

        public override string ManifestXml => m_manifest;

        public override void Load(PluginContext context)
        {
        }
    }
}
