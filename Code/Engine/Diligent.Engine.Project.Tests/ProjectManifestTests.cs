namespace Diligent.Engine.Project.Tests;

using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using Diligent.Core;
using Diligent.VFS;
using Xunit;

/// The manifest a project and a distribution are both described by.
///
/// The [Serialized] generator walks the declaration, so what is on the wire follows from the field
/// ORDER and NAMES. These pin both, because a rename or a reorder would change the document
/// silently.
///
/// The Beef's `ZzCleanup` case, named to sort last so the scratch directory did not survive the
/// run, does NOT come: each case holds a ProjectScratch and disposes it, so there is nothing left
/// to clean up afterwards.
public sealed class ProjectManifestTests
{
    private const string Scratch = "scratch_engine_project";

    /// A version 9 manifest, which carried the old UI's theme and loading document, still opens:
    /// the two are passed by, every other setting reads (its MSAA count into the count the editor's
    /// upgrade takes), and it saves as the current version without them.
    [Fact]
    public void AVersion9ManifestStillReadsItsOldUiSettingsDropped()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        string version9 = $$"""
            <root>
            	<array name="dataVersions" count="1">
            		<u64 name="type">{{ProjectSettings.StableTypeId}}</u64>
            		<u32 name="version">9</u32>
            	</array>
            	<object>
            		<string name="name">Old</string>
            		<string name="engineVersion">0.1.0</string>
            		<string name="defaultSceneId">abf41c6a-3a62-4a4f-830f-47fb88f610ff</string>
            		<string name="defaultScene">Scenes/Start</string>
            		<string name="startupScript"/>
            		<string name="nativeModule"/>
            		<string name="defaultInputMapId">00000000-0000-0000-0000-000000000000</string>
            		<string name="defaultBusLayoutId">00000000-0000-0000-0000-000000000000</string>
            		<string name="defaultUiThemeId">11111111-1111-1111-1111-111111111111</string>
            		<string name="startupScriptId">00000000-0000-0000-0000-000000000000</string>
            		<string name="defaultUiFontId">23da25e1-47fe-2044-a727-d7fbcde40a8f</string>
            		<string name="loadingDocumentId">22222222-2222-2222-2222-222222222222</string>
            		<u32 name="renderMsaaSamples">4</u32>
            	</object>
            </root>
            """;
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(version9)).IsOk);
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, settings, "Project.xml").IsOk);
        Assert.Equal("Old", settings.Name);
        Assert.Equal(Guid.Parse("abf41c6a-3a62-4a4f-830f-47fb88f610ff"), settings.DefaultSceneId);
        Assert.True(settings.DefaultUiFontId == Guid.Parse("23da25e1-47fe-2044-a727-d7fbcde40a8f"),
            "after the dropped theme");
        Assert.True(settings.MsaaSamplesBeforeLevels == 4, "after the dropped loading document");
        Assert.True(settings.GuiLoadingDocumentId == Guid.Empty,
            "the old UI's document is not the GUI's");

        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);
        string saved = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        Assert.Contains("<u32 name=\"version\">19</u32>", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("defaultUiThemeId", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"loadingDocumentId\"", saved, StringComparison.Ordinal);
        Assert.True(!saved.Contains("renderMsaaSamples", StringComparison.Ordinal),
            "the count is a quality level's now");
    }

    /// A version 10 manifest naming a native module (a library path, before a game's native code
    /// was a package) still opens: the path is passed by and lost, every setting after it reads, no
    /// plugin entry stands in for it, and a save writes the manifest without it.
    [Fact]
    public void AVersion10ManifestsNativeModuleIsPassedByAndDropped()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        string version10 = $$"""
            <root>
            	<array name="dataVersions" count="1">
            		<u64 name="type">{{ProjectSettings.StableTypeId}}</u64>
            		<u32 name="version">10</u32>
            	</array>
            	<object>
            		<string name="name">Old</string>
            		<string name="engineVersion">0.1.0</string>
            		<string name="defaultSceneId">abf41c6a-3a62-4a4f-830f-47fb88f610ff</string>
            		<string name="defaultScene">Scenes/Start</string>
            		<string name="startupScript"/>
            		<string name="nativeModule">Native/libOldGame.so</string>
            		<string name="defaultInputMapId">7c0d2a51-0f6e-4b8e-9a3d-5e2f1c4b6a70</string>
            		<string name="defaultBusLayoutId">00000000-0000-0000-0000-000000000000</string>
            		<string name="startupScriptId">00000000-0000-0000-0000-000000000000</string>
            		<string name="defaultUiFontId">00000000-0000-0000-0000-000000000000</string>
            		<u32 name="renderMsaaSamples">2</u32>
            	</object>
            </root>
            """;
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(version10)).IsOk);
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, settings, "Project.xml").IsOk);
        Assert.Equal("Old", settings.Name);
        Assert.True(settings.DefaultInputMapId == Guid.Parse("7c0d2a51-0f6e-4b8e-9a3d-5e2f1c4b6a70"),
            "after the dropped path");
        Assert.Equal(2u, settings.MsaaSamplesBeforeLevels);

        // The path is lost, not migrated into a plugin entry; particles, terrain, navigation,
        // physics with its Jolt backend and audio with miniaudio, built in at version 10, are the
        // plugins it enables.
        Assert.True((settings.Plugins.Count == 7) && (settings.Plugins[0].Id == "particles")
            && (settings.Plugins[0].Path.Length == 0), "the path is lost, not migrated");
        Assert.True((settings.Plugins[1].Id == "terrain")
            && (settings.Plugins[1].Path.Length == 0));
        Assert.True((settings.Plugins[2].Id == "navigation")
            && (settings.Plugins[2].Path.Length == 0));
        Assert.True((settings.Plugins[3].Id == "physics_jolt")
            && (settings.Plugins[4].Id == "physics"));
        Assert.True((settings.Plugins[5].Id == "audio_miniaudio")
            && (settings.Plugins[6].Id == "audio"));

        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);
        string saved = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        Assert.Contains("<u32 name=\"version\">19</u32>", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("nativeModule", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("renderMsaaSamples", saved, StringComparison.Ordinal);
    }

    /// A manifest of version 11 or before names the run behavior's class asset startupScriptId: it
    /// still opens with the id read for the editor's migration, and a save writes none of it.
    [Fact]
    public void AVersion11ManifestsStartupScriptIsItsRunBehavior()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        string version11 = $$"""
            <root>
            	<array name="dataVersions" count="1">
            		<u64 name="type">{{ProjectSettings.StableTypeId}}</u64>
            		<u32 name="version">11</u32>
            	</array>
            	<object>
            		<string name="name">Old</string>
            		<string name="engineVersion">0.1.0</string>
            		<string name="defaultSceneId">abf41c6a-3a62-4a4f-830f-47fb88f610ff</string>
            		<string name="defaultScene">Scenes/Start</string>
            		<string name="startupScript">Scripts/Game</string>
            		<string name="defaultInputMapId">7c0d2a51-0f6e-4b8e-9a3d-5e2f1c4b6a70</string>
            		<string name="defaultBusLayoutId">00000000-0000-0000-0000-000000000000</string>
            		<string name="startupScriptId">5d3e1a2b-8c4f-4e6a-9b7d-0f1e2d3c4b5a</string>
            		<string name="defaultUiFontId">23da25e1-47fe-2044-a727-d7fbcde40a8f</string>
            	</object>
            </root>
            """;
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(version11)).IsOk);
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, settings, "Project.xml").IsOk);
        Assert.Equal(Guid.Parse("5d3e1a2b-8c4f-4e6a-9b7d-0f1e2d3c4b5a"),
            settings.RunBehaviorIdBeforeClassNames);
        Assert.True(settings.DefaultUiFontId == Guid.Parse("23da25e1-47fe-2044-a727-d7fbcde40a8f"),
            "after it");

        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);
        string saved = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        Assert.Contains("<u32 name=\"version\">19</u32>", saved, StringComparison.Ordinal);
        Assert.True(!saved.Contains("startupScript", StringComparison.Ordinal)
            && !saved.Contains("name=\"runBehavior\"", StringComparison.Ordinal)
            && !saved.Contains("name=\"runBehaviorId\"", StringComparison.Ordinal),
            "the old keys are not written");
    }

    /// A manifest of version 18 names the run behavior's class asset runBehaviorId, which reads for
    /// the editor's migration; one of version 19 names its class.
    [Fact]
    public void AVersion18ManifestsRunBehaviorIdIsReadForTheMigration()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        // A current manifest as version 18 wrote it: the class asset's id and path where the
        // class's name goes.
        Assert.True(ProjectManifest.Save(fs, new ProjectSettings { Name = "Old" }, "Project.xml")
            .IsOk);
        string current = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        const string Named = "<string name=\"runBehaviorClass\"/>";
        Assert.Contains(Named, current, StringComparison.Ordinal);
        const string Scene = "<string name=\"defaultScene\"/>";
        Assert.Contains(Scene, current, StringComparison.Ordinal);
        string version18 = AtVersion(current, 18)
            .Replace(Scene, Scene + "<string name=\"runBehavior\">Behaviors/Game</string>",
                StringComparison.Ordinal)
            .Replace(Named,
                "<string name=\"runBehaviorId\">5d3e1a2b-8c4f-4e6a-9b7d-0f1e2d3c4b5a</string>",
                StringComparison.Ordinal);
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(version18)).IsOk);
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, settings, "Project.xml").IsOk);
        Assert.Equal(Guid.Parse("5d3e1a2b-8c4f-4e6a-9b7d-0f1e2d3c4b5a"),
            settings.RunBehaviorIdBeforeClassNames);
        Assert.Empty(settings.RunBehaviorClass);

        settings.RunBehaviorClass = "Game.Director";
        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);
        ProjectSettings reread = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, reread, "Project.xml").IsOk);
        Assert.Equal("Game.Director", reread.RunBehaviorClass);
        Assert.Equal(Guid.Empty, reread.RunBehaviorIdBeforeClassNames);
    }

    /// Systems left the engine for official plugins: particles at version 13, terrain (its
    /// vegetation with it) at 14, navigation at 15. A manifest written before one left had it built
    /// in and reads with its plugin enabled, once; one written since without it keeps it off, as
    /// its author chose. A plugin turned off keeps its entry, settings and platforms, saved with
    /// the manifest, and turning it on again brings them back; turning off one the project does not
    /// enable is refused, and turning one off twice keeps one entry.
    [Fact]
    public void APluginTurnedOffKeepsItsSettingsThroughASaveAndBack()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        ProjectSettings settings = new ProjectSettings();
        Runtime.EnabledPlugin entry = settings.EnablePlugin("dialogue");
        entry.Platforms.Add("Linux64");
        const string Configured = "<b name=\"strict\">true</b>";
        entry.Settings.AddRange(Encoding.UTF8.GetBytes(Configured));
        Assert.True(settings.EnablePlugin("dialogue") == entry,
            "enabled already: the same entry");
        Assert.False(settings.DisablePlugin("absent"));
        Assert.True(settings.DisablePlugin("dialogue"));
        Assert.Null(settings.FindPlugin("dialogue"));
        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);

        ProjectSettings reread = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, reread, "Project.xml").IsOk);
        Assert.True(reread.FindPlugin("dialogue") == null, "nothing loads it");
        Runtime.EnabledPlugin? kept = reread.FindDisabledPlugin("dialogue");
        Assert.True((kept != null) && (kept.Platforms.Count == 1)
            && (kept.Platforms[0] == "Linux64"));
        Assert.Equal(Configured, Encoding.UTF8.GetString(kept!.Settings.ToArray()));

        Runtime.EnabledPlugin back = reread.EnablePlugin("dialogue");
        Assert.True(back == kept, "the kept entry, settings and all");
        Assert.Null(reread.FindDisabledPlugin("dialogue"));
        Assert.True(reread.DisablePlugin("dialogue"));
        _ = reread.EnablePlugin("dialogue");
        Assert.True(reread.DisablePlugin("dialogue"));
        Assert.True(reread.DisabledPlugins.Count == 1, "turned off twice: one entry kept");

        Runtime.EnabledPlugin fresh = reread.EnablePlugin("terrain");
        Assert.True((fresh.Settings.Count == 0) && (reread.FindPlugin("terrain") == fresh),
            "never on before: defaults");
    }

    [Fact]
    public void AManifestFromBeforeASystemLeftTheEngineEnablesItsPlugin()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);

        // A manifest as version 12 wrote it: versions 13 to 18 changed no field it writes, so the
        // current one with its version set back.
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        {
            ProjectSettings fresh = new ProjectSettings { Name = "Old" };
            Assert.True(ProjectManifest.Save(fs, fresh, "Project.xml").IsOk);
        }

        string current = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        Assert.Contains("<u32 name=\"version\">19</u32>", current, StringComparison.Ordinal);
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(AtVersion(current, 12))).IsOk);
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, settings, "Project.xml").IsOk);
        Assert.True(settings.FindPlugin("particles") != null, "enabled: it had them built in");
        Assert.True(settings.FindPlugin("terrain") != null, "and terrain");
        Assert.True(settings.FindPlugin("navigation") != null, "and navigation");
        Assert.True((settings.FindPlugin("physics") != null)
            && (settings.FindPlugin("physics_jolt") != null), "and physics with its backend");
        Assert.True((settings.FindPlugin("audio") != null)
            && (settings.FindPlugin("audio_miniaudio") != null), "and audio with its backend");
        Assert.Equal(7, settings.Plugins.Count);

        // Saved at the current version, and read again: still once each.
        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);
        ProjectSettings reread = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, reread, "Project.xml").IsOk);
        Assert.Equal(7, reread.Plugins.Count);

        // A version 12 manifest that already lists them (written by a build that had the plugins)
        // keeps the one entry each.
        string listedText = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        Assert.Contains("<u32 name=\"version\">19</u32>", listedText, StringComparison.Ordinal);
        Assert.Contains("particles", listedText, StringComparison.Ordinal);
        Assert.True(fs.Save("Project.xml",
            Encoding.UTF8.GetBytes(AtVersion(listedText, 12))).IsOk);
        ProjectSettings listed = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, listed, "Project.xml").IsOk);
        Assert.True(listed.Plugins.Count == 7, "listed already: not added twice");

        // Version 13, written after particles left and before terrain did: terrain, navigation,
        // physics and audio.
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(AtVersion(current, 13))).IsOk);
        ProjectSettings between = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, between, "Project.xml").IsOk);
        Assert.True((between.Plugins.Count == 6) && (between.FindPlugin("terrain") != null)
            && (between.FindPlugin("navigation") != null), "particles were a plugin by then");

        // Version 14, written after terrain left and before navigation did: navigation, physics and
        // audio.
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(AtVersion(current, 14))).IsOk);
        ProjectSettings later = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, later, "Project.xml").IsOk);
        Assert.True((later.Plugins.Count == 5) && (later.FindPlugin("navigation") != null),
            "terrain was a plugin by then");

        // A language is not enabled by the read. The Beef's one language plugin was AngelScript,
        // which left at 16 and which this engine does not have; the read only records its version
        // either way.
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(AtVersion(current, 15))).IsOk);
        ProjectSettings fifteen = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, fifteen, "Project.xml").IsOk);
        Assert.True((fifteen.Plugins.Count == 4)
            && (fifteen.FindPlugin("angelscript") == null), "physics and audio, still built in then");
        Assert.True((fifteen.ReadDataVersion == 15) && fifteen.ReadBefore(16)
            && !fifteen.ReadBefore(15));
        Assert.Equal(14u, later.ReadDataVersion);

        // Version 16, written after AngelScript left and before physics did: physics and its Jolt
        // backend, which left at 17, and audio with miniaudio.
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(AtVersion(current, 16))).IsOk);
        ProjectSettings sixteen = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, sixteen, "Project.xml").IsOk);
        Assert.True((sixteen.Plugins.Count == 4) && (sixteen.FindPlugin("physics_jolt") != null)
            && (sixteen.FindPlugin("physics") != null));

        // Version 17, written after physics left and before audio did: audio and its miniaudio
        // backend, which left at 18.
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(AtVersion(current, 17))).IsOk);
        ProjectSettings seventeen = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, seventeen, "Project.xml").IsOk);
        Assert.True((seventeen.Plugins.Count == 2)
            && (seventeen.FindPlugin("audio_miniaudio") != null)
            && (seventeen.FindPlugin("audio") != null));
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(current)).IsOk);
        ProjectSettings currentRead = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, currentRead, "Project.xml").IsOk);
        Assert.True((currentRead.ReadDataVersion == 19) && !currentRead.ReadBefore(19),
            "a current manifest enables no language");
        Assert.True(currentRead.Plugins.Count == 0, "nor physics, nor audio");

        // Turned off at the current version: they stay off.
        reread.Plugins.Clear();
        Assert.True(ProjectManifest.Save(fs, reread, "Project.xml").IsOk);
        ProjectSettings off = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, off, "Project.xml").IsOk);
        Assert.True(off.Plugins.Count == 0, "a project written since keeps them off");
    }

    /// The plugin settings a test reads the moved bus layout into, shaped as the audio plugin's.
    internal sealed class BusLayoutProbe : Diligent.Core.Serialization.ISerializable
    {
        public Guid DefaultBusLayoutId;

        public void Serialize(Diligent.Core.Serialization.ISerializer ar) =>
            Diligent.Core.Serialization.Serializing.SerializeValue(ar, "defaultBusLayoutId",
                ref DefaultBusLayoutId);
    }

    /// A project written before audio was a plugin kept its bus layout in the manifest: it reads
    /// into the audio plugin's settings, and is not written back. An audio entry with settings of
    /// its own keeps them.
    [Fact]
    public void AnOlderManifestsBusLayoutMovesIntoTheAudioPluginsSettings()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        {
            ProjectSettings fresh = new ProjectSettings { Name = "Mixed" };
            Assert.True(ProjectManifest.Save(fs, fresh, "Project.xml").IsOk);
        }

        string current = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        const string Layout = "6b1e9c3d-2f4a-4c5b-8d7e-1a2b3c4d5e6f";
        string text = AtVersion(current, 17);
        const string InputKey = "<string name=\"defaultInputMapId\">";
        int inputAt = text.IndexOf(InputKey, StringComparison.Ordinal);
        Assert.True(inputAt >= 0, text);
        int after = text.IndexOf("</string>", inputAt, StringComparison.Ordinal)
            + "</string>".Length;
        text = text.Insert(after, $"\n\t\t<string name=\"defaultBusLayoutId\">{Layout}</string>");
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(text)).IsOk);

        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, settings, "Project.xml").IsOk);
        Diligent.Runtime.EnabledPlugin? audio = settings.FindPlugin("audio");
        Assert.True(audio != null, "enabled: it had audio built in");
        BusLayoutProbe probe = new BusLayoutProbe();
        Assert.True(Diligent.Runtime.EnabledPlugin.ReadSettings(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(audio.Settings), probe).IsOk);
        Assert.True(probe.DefaultBusLayoutId == Guid.Parse(Layout),
            "the layout is the plugin's setting");

        // Saved: in the plugin's entry, and gone from the manifest's own settings.
        Assert.True(ProjectManifest.Save(fs, settings, "Project.xml").IsOk);
        string saved = System.IO.File.ReadAllText(scratch.PathOf("Project.xml"));
        Assert.Contains("<u32 name=\"version\">19</u32>", saved, StringComparison.Ordinal);
        ProjectSettings reread = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, reread, "Project.xml").IsOk);
        Assert.True(reread.BusLayoutBeforeAudioPlugin == Guid.Empty, "not written back");
        BusLayoutProbe kept = new BusLayoutProbe();
        Assert.True(Diligent.Runtime.EnabledPlugin.ReadSettings(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                reread.FindPlugin("audio")!.Settings), kept).IsOk);
        Assert.Equal(Guid.Parse(Layout), kept.DefaultBusLayoutId);

        // An audio entry already holding settings (written by a build with the plugin) keeps them.
        const string Own =
            "<string name=\"defaultBusLayoutId\">00000000-0000-0000-0000-0000000000aa</string>";
        const string NoPlugins = "<array name=\"plugins\" count=\"0\"/>";
        int pluginsAt = text.IndexOf(NoPlugins, StringComparison.Ordinal);
        Assert.True(pluginsAt >= 0, text);
        string listed = text.Remove(pluginsAt, NoPlugins.Length).Insert(pluginsAt,
            "<array name=\"plugins\" count=\"1\"><object><string name=\"id\">audio</string>"
            + "<string name=\"path\"></string><array name=\"platforms\" count=\"0\"/>"
            + $"<object name=\"settings\">{Own}</object></object></array>");
        Assert.True(fs.Save("Project.xml", Encoding.UTF8.GetBytes(listed)).IsOk);
        ProjectSettings withOwn = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, withOwn, "Project.xml").IsOk);
        BusLayoutProbe ownProbe = new BusLayoutProbe();
        Assert.True(Diligent.Runtime.EnabledPlugin.ReadSettings(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                withOwn.FindPlugin("audio")!.Settings), ownProbe).IsOk);
        Assert.True(ownProbe.DefaultBusLayoutId == Guid.Parse("00000000-0000-0000-0000-0000000000aa"),
            "its own, not the manifest's");
    }

    /// A copy goes through the settings' own serialization, so it carries every field, the ones
    /// added after it was written too: the two manifests are the same document. An older manifest's
    /// MSAA count is never written, so a copy carries none.
    [Fact]
    public void ACopyCarriesEverySetting()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);

        ProjectSettings from = new ProjectSettings
        {
            Name = "Demo",
            DefaultSceneId = new Guid(0x11223344, 0x5566, 0x7788, 0x99, 0xAA, 0xBB, 0xCC, 0xDD,
                0xEE, 0xFF, 0x00),
            DefaultScene = "Scenes/Main",
            GuiLoadingDocumentId = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11),
            MsaaSamplesBeforeLevels = 4,
            RenderWidth = 1280,
            RenderHeight = 800,
            RenderFit = FitMode.Crop,
            WindowMode = WindowMode.Fullscreen,
            WindowResizable = false,
            Orientation = ScreenOrientation.Landscape,
            PresentMode = WindowPresentMode.Immediate,
        };
        from.UiFontIds.Add(new Guid(9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9));

        ProjectSettings to = new ProjectSettings();
        Assert.True(ProjectManifest.Copy(from, to).IsOk);
        Assert.True((to.GuiLoadingDocumentId == from.GuiLoadingDocumentId)
            && (to.MsaaSamplesBeforeLevels == 0));
        Assert.True((to.UiFontIds.Count == 1) && (to.RenderFit == FitMode.Crop)
            && (to.WindowMode == WindowMode.Fullscreen) && !to.WindowResizable);
        Assert.Equal(ScreenOrientation.Landscape, to.Orientation);
        Assert.Equal(WindowPresentMode.Immediate, to.PresentMode);

        // Field by field, whatever fields there are: both saved, the documents the same.
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(ProjectManifest.Save(fs, from, "from.xml").IsOk);
        Assert.True(ProjectManifest.Save(fs, to, "to.xml").IsOk);
        string fromText = System.IO.File.ReadAllText(scratch.PathOf("from.xml"));
        string toText = System.IO.File.ReadAllText(scratch.PathOf("to.xml"));
        Assert.True((fromText.Length != 0) && (fromText == toText),
            "the copy is the same document");
    }

    [Fact]
    public void AManifestRoundTripsThroughTheDefaultFileName()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);

        ProjectSettings written = new ProjectSettings
        {
            Name = "Demo",
            DefaultSceneId = new Guid(0x11223344, 0x5566, 0x7788, 0x99, 0xAA, 0xBB, 0xCC, 0xDD,
                0xEE, 0xFF, 0x00),
            DefaultScene = "Scenes/Main",
            RunBehaviorClass = "Game.Director",
            RenderWidth = 640,
        };

        {
            NativeFileSystem writing = new NativeFileSystem(Scratch);
            Assert.True(ProjectManifest.Save(writing, written).IsOk);
        }

        ProjectSettings read = new ProjectSettings();
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(ProjectManifest.Load(fs, read).IsOk);

        Assert.Equal("Demo", read.Name);
        Assert.Equal(written.DefaultSceneId, read.DefaultSceneId);
        Assert.Equal("Scenes/Main", read.DefaultScene);
        Assert.Equal("Game.Director", read.RunBehaviorClass);
        Assert.Equal(640u, read.RenderWidth);
    }

    /// The other UI fonts round trip, and a manifest saved before they existed (no uiFontIds key)
    /// still loads, with none: every project saved until now is one.
    [Fact]
    public void TheUiFontsRoundTripAndAnOlderManifestStillLoads()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        ProjectSettings written = new ProjectSettings { Name = "Fonts" };
        Guid title = Guid.NewGuid();
        Guid mono = Guid.NewGuid();
        written.UiFontIds.Add(title);
        written.UiFontIds.Add(mono);
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.True((read.UiFontIds.Count == 2) && (read.UiFontIds[0] == title)
                && (read.UiFontIds[1] == mono));
        }

        // The same manifest as an older engine wrote it: no uiFontIds element at all.
        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = System.IO.File.ReadAllText(path);
        text = Cut(text, "<array name=\"uiFontIds\"", "</array>");
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Fonts") && (read.UiFontIds.Count == 0));
        }
    }

    /// A project names the folders outside it that its MCP tools work in (a game's sources beside
    /// it). Set, they round trip; a manifest saved before them (no mcpFolders element) reads none.
    [Fact]
    public void TheMcpFoldersRoundTripAndAnOlderManifestReadsNone()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        ProjectSettings written = new ProjectSettings { Name = "Folders" };
        written.McpFolders.Add("../Game");
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.True((read.McpFolders.Count == 1) && (read.McpFolders[0] == "../Game"));
        }

        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = System.IO.File.ReadAllText(path);
        text = Cut(text, "<array name=\"mcpFolders\"", "</array>");
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Folders") && (read.McpFolders.Count == 0));
        }
    }

    /// The engine GUI's sheets round trip in their order (the game's over the shared) with its
    /// loading screen, and a manifest saved before either existed still loads, with none.
    [Fact]
    public void TheGuiSheetsKeepTheirOrderWithTheGuiLoadingScreenAndAnOlderManifestStillLoads()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        ProjectSettings written = new ProjectSettings { Name = "Sheets" };
        Guid shared = Guid.NewGuid();
        Guid game = Guid.NewGuid();
        Guid splash = Guid.NewGuid();
        written.GuiStyleSheetIds.Add(shared);
        written.GuiStyleSheetIds.Add(game);
        written.GuiLoadingDocumentId = splash;
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.True((read.GuiStyleSheetIds.Count == 2)
                && (read.GuiStyleSheetIds[0] == shared) && (read.GuiStyleSheetIds[1] == game));
            Assert.Equal(splash, read.GuiLoadingDocumentId);
        }

        // The same manifest as an older engine wrote it: neither element.
        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = System.IO.File.ReadAllText(path);
        text = Cut(text, "<array name=\"guiStyleSheetIds\"", "</array>");
        text = Cut(text, "<string name=\"guiLoadingDocumentId\"", "</string>");
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Sheets") && (read.GuiStyleSheetIds.Count == 0)
                && (read.GuiLoadingDocumentId == Guid.Empty));
        }
    }

    /// The screen GUI's reference resolution round trips, and a manifest saved before it reads as
    /// none: screens in the window's own pixels.
    [Fact]
    public void TheScreenReferenceRoundTripsAndAnOlderManifestReadsNone()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        ProjectSettings written = new ProjectSettings
        {
            Name = "Reference",
            GuiReferenceWidth = 1920,
            GuiReferenceHeight = 1080,
        };
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.Equal(1920u, read.GuiReferenceWidth);
            Assert.Equal(1080u, read.GuiReferenceHeight);
        }

        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = System.IO.File.ReadAllText(path);
        text = Cut(text, "<u32 name=\"guiReferenceWidth\"", "</u32>");
        text = Cut(text, "<u32 name=\"guiReferenceHeight\"", "</u32>");
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Reference") && (read.GuiReferenceWidth == 0)
                && (read.GuiReferenceHeight == 0));
        }
    }

    /// The quality levels and the default among them are appended: a manifest saved before them
    /// reads none (the engine's own level). Once set they keep their order, the dist copy carries
    /// them, and only a listed level is one the game may start at.
    [Fact]
    public void TheQualityLevelsKeepTheirOrderWithTheDefaultAndAnOlderManifestStillLoads()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);

        ProjectSettings written = new ProjectSettings { Name = "Quality" };
        Guid low = Guid.NewGuid();
        Guid high = Guid.NewGuid();
        written.QualityLevelIds.Add(low);
        written.QualityLevelIds.Add(high);
        written.DefaultQualityId = high;
        Assert.True(written.IsQualityLevel(low) && written.IsQualityLevel(high));
        Assert.False(written.IsQualityLevel(Guid.NewGuid()));
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.True((read.QualityLevelIds.Count == 2) && (read.QualityLevelIds[0] == low)
                && (read.QualityLevelIds[1] == high), "an options menu's order");
            Assert.Equal(high, read.DefaultQualityId);

            ProjectSettings dist = new ProjectSettings();
            Assert.True(ProjectManifest.Copy(read, dist).IsOk);
            Assert.True((dist.QualityLevelIds.Count == 2) && (dist.DefaultQualityId == high),
                "the dist copy carries them");
        }

        // The same manifest as an older engine wrote it: neither element.
        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = System.IO.File.ReadAllText(path);
        text = Cut(text, "<array name=\"qualityLevelIds\"", "</array>");
        text = Cut(text, "<string name=\"defaultQualityId\"", "</string>");
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Quality") && (read.QualityLevelIds.Count == 0)
                && (read.DefaultQualityId == Guid.Empty));
        }
    }

    /// The orientation is appended: a manifest an older engine wrote, without it, reads Any (the
    /// game takes the window's shape, as before), and one that says Landscape keeps it.
    [Fact]
    public void AnOlderManifestReadsAnyOrientation()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        ProjectSettings written = new ProjectSettings
        {
            Name = "Turned",
            Orientation = ScreenOrientation.Landscape,
        };
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.Equal(ScreenOrientation.Landscape, read.Orientation);
        }

        // The same manifest without its orientation element.
        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = CutElement(System.IO.File.ReadAllText(path), "orientation");
        Assert.DoesNotContain("orientation", text, StringComparison.Ordinal);
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Turned") && (read.Orientation == ScreenOrientation.Any));
        }
    }

    /// A manifest saved before the present mode reads vsync, and one that says otherwise keeps it.
    [Fact]
    public void AnOlderManifestReadsVsync()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);
        NativeFileSystem fs = new NativeFileSystem(Scratch);
        ProjectSettings written = new ProjectSettings();
        Assert.True(written.PresentMode == WindowPresentMode.Vsync, "the default");
        written.Name = "Uncapped";
        written.PresentMode = WindowPresentMode.Mailbox;
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk);
            Assert.Equal(WindowPresentMode.Mailbox, read.PresentMode);
        }

        // The same manifest without its present mode element.
        string path = scratch.PathOf(ProjectLayout.ManifestFile);
        string text = CutElement(System.IO.File.ReadAllText(path), "presentMode");
        Assert.DoesNotContain("presentMode", text, StringComparison.Ordinal);
        System.IO.File.WriteAllText(path, text);
        {
            ProjectSettings read = new ProjectSettings();
            Assert.True(ProjectManifest.Load(fs, read).IsOk, "an older manifest loads");
            Assert.True((read.Name == "Uncapped")
                && (read.PresentMode == WindowPresentMode.Vsync));
        }
    }

    /// Every save re-stamps the engine that wrote it, so a launcher can route on it.
    [Fact]
    public void SavingStampsTheEngineVersion()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);

        ProjectSettings written = new ProjectSettings { EngineVersion = "0.0.0-stale" };

        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(ProjectManifest.Save(fs, written).IsOk);
        Assert.True(written.EngineVersion == Project.EngineVersion.Version,
            "re-stamped in place");

        ProjectSettings read = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, read).IsOk);
        Assert.Equal(Project.EngineVersion.Version, read.EngineVersion);
    }

    /// This engine's release downloads come from its own version's release, tagged with the version
    /// and its label.
    [Fact]
    public void ThisEnginesReleaseDownloadsComeFromItsOwnVersionsRelease()
    {
        // owner/name
        Assert.Contains('/', Project.EngineVersion.ReleaseRepository);
        string url = Project.EngineVersion.ReleaseDownloadUrl("samples.json");
        string expected = string.Create(CultureInfo.InvariantCulture,
            $"https://github.com/{Project.EngineVersion.ReleaseRepository}/releases/download/v{Project.EngineVersion.Display}/samples.json");
        Assert.Equal(expected, url);
        Assert.StartsWith("https://github.com/", url, StringComparison.Ordinal);
    }

    /// The engine's version is written twice, as these constants and as the packages' version
    /// (VersionPrefix in Code/Directory.Build.props, which every assembly is stamped with), and a
    /// package of one version holding an engine that says another would be a project restoring
    /// what it did not ask for. The assembly's informational version is the packages' one.
    [Fact]
    public void ThePackagesVersionIsTheEnginesVersion()
    {
        string? informational = typeof(Project.EngineVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Assert.NotNull(informational);
        string number = informational.Split('-', '+')[0];
        Assert.Equal(Project.EngineVersion.Version, number);
    }

    /// The version a person reads is the compared one with the release's label, if any; the compared
    /// one stays numbers (its parts the three constants); a build names itself by it, its build
    /// number or as a local build, and its stamp.
    [Fact]
    public void TheDisplayVersionCarriesTheLabelAndABuildsIdentityItsNumberOrLocal()
    {
        string display = (Project.EngineVersion.Label.Length == 0)
            ? Project.EngineVersion.Version
            : $"{Project.EngineVersion.Version}-{Project.EngineVersion.Label}";
        Assert.True(Project.EngineVersion.Display == display, Project.EngineVersion.Display);
        Assert.Equal(Project.EngineVersion.Version,
            string.Create(CultureInfo.InvariantCulture,
                $"{Project.EngineVersion.Major}.{Project.EngineVersion.Minor}.{Project.EngineVersion.Patch}"));
        foreach (char c in Project.EngineVersion.Version)
        {
            Assert.True(char.IsDigit(c) || (c == '.'),
                "the compared version is numbers alone");
        }

        Assert.Equal($"{display} (build 3, 2026-11-05T15:03:00Z)",
            Project.EngineVersion.BuildIdentity("2026-11-05T15:03:00Z", 3));
        Assert.Equal($"{display} (local build, 2026-11-05T15:03:00Z)",
            Project.EngineVersion.BuildIdentity("2026-11-05T15:03:00Z", 0));

        // This build's: its number's form, and the stamp compiled into it, the commit (this
        // checkout has git) and when it was built.
        string stamp = Project.EngineVersion.BuildStamp();
        Assert.Matches(@"^[0-9a-f]{7,}(-dirty\.[0-9a-f]{8})? @ \d{4}-\d{2}-\d{2} \d{2}:\d{2}$", stamp);
        string identity = Project.EngineVersion.BuildIdentity();
        Assert.StartsWith($"{display} (", identity, StringComparison.Ordinal);
        Assert.EndsWith($", {stamp})", identity, StringComparison.Ordinal);
        Assert.Contains((Project.EngineVersion.BuildNumber == 0) ? "(local build, " : "(build ",
            identity, StringComparison.Ordinal);
    }

    /// A distribution manifest is the same payload under another name, which is the whole reason
    /// the file name is a parameter.
    [Fact]
    public void TheDistributionManifestIsTheSamePayload()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);

        ProjectSettings written = new ProjectSettings { Name = "Shipped", RenderHeight = 360 };

        NativeFileSystem fs = new NativeFileSystem(Scratch);
        Assert.True(ProjectManifest.Save(fs, written, ProjectLayout.DistManifestFile).IsOk);
        Assert.True(fs.Exists(ProjectLayout.DistManifestFile));
        Assert.True(!fs.Exists(ProjectLayout.ManifestFile), "the default name was not used");

        ProjectSettings read = new ProjectSettings();
        Assert.True(ProjectManifest.Load(fs, read, ProjectLayout.DistManifestFile).IsOk);
        Assert.Equal("Shipped", read.Name);
        Assert.Equal(360u, read.RenderHeight);
    }

    /// An absent manifest is NotFound rather than a blank one, so a caller can tell the difference
    /// between a project with defaults and no project at all.
    [Fact]
    public void AMissingManifestIsNotFound()
    {
        using ProjectScratch scratch = new ProjectScratch(Scratch);

        NativeFileSystem fs = new NativeFileSystem(Scratch);
        ProjectSettings read = new ProjectSettings();
        Result loaded = ProjectManifest.Load(fs, read);
        Assert.True(loaded.IsError);
        Assert.Equal(ErrorCode.NotFound, loaded.Error);
    }

    /// The same document with its data version set to `version`.
    private static string AtVersion(string manifest, uint version) =>
        manifest.Replace("<u32 name=\"version\">19</u32>",
            $"<u32 name=\"version\">{version}</u32>", StringComparison.Ordinal);

    /// `text` without the element from `open` to the first `close` after it.
    private static string Cut(string text, string open, string close)
    {
        int start = text.IndexOf(open, StringComparison.Ordinal);
        Assert.True(start >= 0, text);
        int end = text.IndexOf(close, start, StringComparison.Ordinal) + close.Length;
        return text.Remove(start, end - start);
    }

    /// `text` without the one element named `name`, whatever its tag.
    private static string CutElement(string text, string name)
    {
        int at = text.IndexOf($"name=\"{name}\"", StringComparison.Ordinal);
        Assert.True(at >= 0, text);
        int open = text.LastIndexOf('<', at);
        int end = text.IndexOf('>', text.IndexOf("</", at, StringComparison.Ordinal)) + 1;
        return text.Remove(open, end - open);
    }
}
