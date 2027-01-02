namespace Diligent.Editor.App.Tests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Content;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Runtime;
using Diligent.Settings;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using PropertyInfo = Diligent.GUI.PropertyInfo;

/// A plugin's settings type, labelled as the project's settings are.
[Serialized(1)]
public sealed partial class MeterSettings
{
    [Setting("Volume")]
    [Range(0, 10, 1)]
    public uint Volume = 3;

    [Setting("Greeting")]
    public string Greeting = "hello";
}

/// The meter plugin's part: it asks for its settings.
public sealed class MeterPart : PluginPart
{
    public override string PluginId => "meter";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context) => _ = context.Settings<MeterSettings>();
}

/// Project Settings over its markup (Data/Editor/ProjectSettings.xml): the manifest's labelled
/// settings as the grid's rows, in their categories; an asset setting a reference to the source
/// type it names (its slot), a list setting a list of them, an enum its choices by name, the
/// project's engine version read only; Save writing the rows back (a list's empty and repeated
/// entries dropped) and persisting, Cancel leaving the manifest as it was. Then the sections in
/// the order the settings first name them, each row by its label in the reflected order; a number
/// in its range, a check box, a text; the version the project's own stamp, its row refusing an
/// edit; a list's elements slots of the type it names; the context's table taking a scene
/// reference's type itself; Save keeping the path mirrors and telling the editor once, its button
/// saving; Cancel's button and the window's close leaving the manifest, nothing told.
public class ProjectSettingsTests
{
    [Fact]
    public void TheLabelledSettingsAsRowsInTheirCategoriesAssetsAsReferencesChoicesByName()
    {
        using Bed bed = new Bed();
        PropertyBag bag = bed.Bag;

        PropertyInfo? name = bag.FindInfo("name");
        Assert.NotNull(name);
        Assert.Equal("Name", name.DisplayName);
        Assert.Equal("General", name.Category);
        Assert.True(bed.TextIs("name", "Settings"));

        PropertyInfo? scene = bag.FindInfo("defaultSceneId");
        Assert.NotNull(scene);
        Assert.Equal(PropertyKind.Reference, scene.Kind);
        Assert.Equal(typeof(Diligent.Scene.Resource.SceneDocument), scene.ReferenceType);
        Assert.Equal("Startup", scene.Category);
        Assert.True(bed.TextIs("defaultSceneId", bed.Scene.ToString()));
        Assert.True(bed.IsSlot(scene), "its slot");

        PropertyInfo? fonts = bag.FindInfo("uiFontIds");
        Assert.NotNull(fonts);
        Assert.Equal(PropertyKind.List, fonts.Kind);
        Assert.Equal(1, bag.ElementCount("uiFontIds", 0));
        Assert.True(bed.TextIs("uiFontIds.0", Bed.Font.ToString()));

        // The quality levels, a list of Render Quality assets, and the default among them.
        PropertyInfo? levels = bag.FindInfo("qualityLevelIds");
        Assert.NotNull(levels);
        Assert.Equal(PropertyKind.List, levels.Kind);
        Assert.Equal(0, bag.ElementCount("qualityLevelIds", 0));

        PropertyInfo? startsAt = bag.FindInfo("defaultQualityId");
        Assert.NotNull(startsAt);
        Assert.Equal(PropertyKind.Reference, startsAt.Kind);
        Assert.Null(bag.FindInfo("renderMsaaSamples"));

        PropertyInfo? mode = bag.FindInfo("windowMode");
        Assert.NotNull(mode);
        Assert.Equal(PropertyKind.Enum, mode.Kind);
        Assert.Equal("Windowed", mode.Choices[0].Name);

        PropertyInfo? width = bag.FindInfo("windowWidth");
        Assert.NotNull(width);
        Assert.True(width.HasRange);
        Assert.Equal(1.0, width.Min);

        PropertyInfo? version = bag.FindInfo(ProjectSettingsDialog.EngineVersionRow);
        Assert.NotNull(version);
        Assert.True(version.ReadOnly);
    }

    [Fact]
    public void SaveWritesTheRowsBackAndPersistsCancelLeavesIt()
    {
        using Bed bed = new Bed();
        bed.Edit("name", new Variant("Renamed"));

        // Cancel first: the manifest is as it was.
        bed.Dialog.Close();
        Assert.Equal("Settings", bed.Project.Settings.Name);
        Assert.Equal(bed.Scene, bed.Project.Settings.DefaultSceneId);

        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.True(bed.TextIs("name", "Settings"), "the rows again, from the manifest");
        bed.Edit("name", new Variant("Renamed"));
        bed.Edit("defaultSceneId", new Variant(string.Empty));
        bed.Edit("windowResizable", new Variant(false));
        bed.Bag.ResizeList("uiFontIds", 0, 3);
        bed.Bag.SetValue("uiFontIds.1", 0, new Variant(Bed.Font.ToString()));

        // A text list: its entries in order, an empty one dropped.
        bed.Bag.ResizeList("mcpFolders", 0, 2);
        bed.Bag.SetValue("mcpFolders.0", 0, new Variant("../Game"));
        Assert.True(bed.Dialog.Save());
        Assert.False(bed.Dialog.IsOpen);

        ProjectSettings saved = bed.Project.Settings;
        Assert.Equal("Renamed", saved.Name);
        Assert.Equal(Guid.Empty, saved.DefaultSceneId);
        Assert.False(saved.WindowResizable);
        Assert.Single(saved.UiFontIds);
        Assert.Equal(Bed.Font, saved.UiFontIds[0]);
        Assert.Single(saved.McpFolders);
        Assert.Equal("../Game", saved.McpFolders[0]);

        // Persisted: a project opened again reads it.
        using EditorProject? again = EditorProject.Open(Bed.Dir);
        Assert.NotNull(again);
        Assert.Equal("Renamed", again.Settings.Name);
        Assert.False(again.Settings.WindowResizable);
        Assert.Single(again.Settings.UiFontIds);
        Assert.Equal(Bed.Font, again.Settings.UiFontIds[0]);
        Assert.Single(again.Settings.McpFolders);
        Assert.Equal("../Game", again.Settings.McpFolders[0]);
    }

    /// A section per category the settings name, in the order they first name them (General, the
    /// engine version's, among them); each setting a row by its label in its category, the rows in
    /// the reflected order, the engine version after them.
    [Fact]
    public void ASectionPerCategoryInTheOrderTheSettingsFirstNameThemEachRowByItsLabel()
    {
        using Bed bed = new Bed();
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);

        List<string> categories = [];
        foreach (FieldAccessor field in fields)
        {
            string category = SettingFields.Category(field);
            if (!categories.Contains(category))
            {
                categories.Add(category);
            }
        }

        Assert.True(categories.Count > 1);
        Assert.Equal(SettingFields.DefaultCategory, categories[0]);

        // The grid's section headers, in their order.
        PropertyGrid grid = bed.Dialog.Grid!;
        List<string> headers = [];
        for (int i = 0; i < grid.RowCount; i++)
        {
            PropertyRow? row = grid.GetRow(i);
            if ((row != null) && row.Category)
            {
                headers.Add(row.Info.Name);
            }
        }

        Assert.Equal(categories, headers);

        // The rows in the reflected order, each by its label in its category.
        List<PropertyInfo> infos = [];
        bed.Bag.GetProperties(default, infos);
        Assert.Equal(fields.Count + 1, infos.Count);
        for (int i = 0; i < fields.Count; i++)
        {
            string key = SettingFields.Key(fields[i]);
            Assert.Equal(key, infos[i].Name);
            Assert.Equal(SettingFields.Setting(fields[i])!.Label, infos[i].DisplayName);
            Assert.Equal(SettingFields.Category(fields[i]), infos[i].Category);
        }

        Assert.Equal(ProjectSettingsDialog.EngineVersionRow, infos[^1].Name);
        Assert.Equal(SettingFields.DefaultCategory, infos[^1].Category);
    }

    /// Each kind of row: a text, a number within its range, a check box, an enum by its cases'
    /// names and values, the engine version as the project's own stamp, read only, refusing an
    /// edit.
    [Fact]
    public void EachKindOfRowTheEngineVersionTheProjectsStampReadOnly()
    {
        using Bed bed = new Bed();
        PropertyBag bag = bed.Bag;

        PropertyInfo? name = bag.FindInfo("name");
        Assert.NotNull(name);
        Assert.Equal(PropertyKind.String, name.Kind);
        Assert.Equal("General", name.Category);

        PropertyInfo? height = bag.FindInfo("windowHeight");
        Assert.NotNull(height);
        Assert.Equal(PropertyKind.Integer, height.Kind);
        Assert.True(height.HasRange);
        Assert.Equal(1.0, height.Min);
        Assert.Equal(16384.0, height.Max);
        Assert.Equal(1.0, height.Step);
        Assert.Equal(720, bed.IntAt("windowHeight"));

        PropertyInfo? render = bag.FindInfo("renderWidth");
        Assert.NotNull(render);
        Assert.True(render.HasRange);
        Assert.Equal(0.0, render.Min);

        PropertyInfo? resizable = bag.FindInfo("windowResizable");
        Assert.NotNull(resizable);
        Assert.Equal(PropertyKind.Bool, resizable.Kind);
        Assert.True(bag.GetValue("windowResizable", 0).AsBool);

        PropertyInfo? fit = bag.FindInfo("renderFit");
        Assert.NotNull(fit);
        Assert.Equal(PropertyKind.Enum, fit.Kind);
        Assert.Equal(Enum.GetNames<FitMode>().Length, fit.Choices.Count);

        bool named = false;
        foreach (PropertyChoice choice in fit.Choices)
        {
            named = named
                || ((choice.Name == FitMode.Letterbox.ToString())
                    && (choice.Value == (long)FitMode.Letterbox));
        }

        Assert.True(named, "a case by its name and value");
        Assert.Equal((long)FitMode.Letterbox, bed.IntAt("renderFit"));

        // The project's own stamp, not the running engine's; an edit of it is refused.
        PropertyInfo? version = bag.FindInfo(ProjectSettingsDialog.EngineVersionRow);
        Assert.NotNull(version);
        Assert.Equal(PropertyKind.String, version.Kind);
        Assert.Equal("Engine version", version.DisplayName);
        Assert.True(bed.TextIs(ProjectSettingsDialog.EngineVersionRow, Bed.OldStamp));
        bed.Edit(ProjectSettingsDialog.EngineVersionRow, new Variant("9.9.9"));
        Assert.True(bed.TextIs(ProjectSettingsDialog.EngineVersionRow, Bed.OldStamp));
    }

    /// An asset setting's row and each element of an asset list's are the inspector's slot, a
    /// reference to the source type the setting names; the context's table takes that type itself,
    /// as no builder makes it.
    [Fact]
    public void AssetRowsAndAListsElementsAreSlotsOfTheTypeTheSettingNames()
    {
        using Bed bed = new Bed();
        PropertyBag bag = bed.Bag;

        List<PropertyInfo> elements = [];
        bag.GetProperties("uiFontIds", elements);
        Assert.Single(elements);
        Assert.Equal(PropertyKind.Reference, elements[0].Kind);
        Assert.Equal(typeof(Fonts.Pipeline.FontAsset), elements[0].ReferenceType);
        Assert.True(bed.IsSlot(elements[0]), "a list's element is a slot");

        PropertyInfo? sheets = bag.FindInfo("guiStyleSheetIds");
        Assert.NotNull(sheets);
        Assert.Equal(PropertyKind.List, sheets.Kind);

        // Every single asset setting a slot of its own.
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);

        int assets = 0;
        foreach (FieldAccessor field in fields)
        {
            if (!SettingFields.KindOf(field, out SettingKind kind)
                || (kind != SettingKind.Asset))
            {
                continue;
            }

            string key = SettingFields.Key(field);
            PropertyInfo? info = bag.FindInfo(key);
            Assert.True(info != null, key);
            Assert.Equal(PropertyKind.Reference, info.Kind);
            Assert.True(bed.IsSlot(info), key);
            assets++;
        }

        Assert.True(assets > 1);

        // The context's table: the scene's type, which no builder makes, taken itself.
        EditorIcons icons = new EditorIcons(path => false);
        ResourceRefServices services = ResourceRefServices.From(bed.Context, icons, null);

        List<string> types = [];
        services.AcceptedTypes!(bag.FindInfo("defaultSceneId")!.ReferenceType, types);
        Assert.Single(types);
        Assert.Equal("SceneDocument", types[0]);
    }

    [Fact]
    public void ACountBeyondItsRangeIsHeldWithinItOnSave()
    {
        using Bed bed = new Bed();

        // The bag keeps whatever it is given: Save holds a count within the setting's range.
        bed.Edit("windowHeight", new Variant(100000L));
        Assert.True(bed.Dialog.Save());
        Assert.Equal(16384u, bed.Project.Settings.WindowHeight);
    }

    /// A group per plugin entry, its state, and a loaded plugin's settings, which Save writes into
    /// its entry; an entry whose plugin is missing keeps its settings as written.
    [Fact]
    public void AGroupPerPluginEntryItsStateAndALoadedPluginsSettingsWhichSaveWritesIntoItsEntry()
    {
        using Bed bed = new Bed();
        bed.Dialog.Close();

        ProjectSettings settings = bed.Project.Settings;
        settings.Plugins.Add(new EnabledPlugin { Id = "meter" });

        const string Unknown = "<i32 name=\"appId\">480</i32>";
        EnabledPlugin steam = new EnabledPlugin { Id = "steam" };
        steam.Settings.AddRange(Encoding.UTF8.GetBytes(Unknown));
        settings.Plugins.Add(steam);

        PluginManifest manifest = new PluginManifest
        {
            Id = "meter",
            Name = "Meter",
            Version = "1.0",
            EngineVersion = EngineVersion.Version,
        };

        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });

        Result<string> xml = manifest.Write();
        Assert.True(xml.IsOk);

        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Editor,
            EngineVersion.Version);
        Assert.True(host.AddLinked(xml.Value, [new MeterPart()]).IsOk);
        host.Load(settings.Plugins, new PluginLoadReport());
        bed.Context.Plugins = host;
        Assert.True(bed.Dialog.Open(bed.Root));

        PropertyBag bag = bed.Bag;
        PropertyInfo? group = bag.FindInfo("plugins.meter");
        Assert.NotNull(group);
        Assert.Equal(PropertyKind.Group, group.Kind);
        Assert.Equal("Meter", group.DisplayName);
        Assert.Equal(ProjectSettingsDialog.PluginsCategory, group.Category);
        Assert.True(bed.TextIs("plugins.meter.state", "loaded"));
        Assert.NotNull(bag.FindInfo("plugins.meter.volume"));
        Assert.Equal("Volume", bag.FindInfo("plugins.meter.volume")!.DisplayName);
        Assert.Equal(3, bag.GetValue("plugins.meter.volume", 0).AsInt);
        Assert.StartsWith("missing: plugin 'steam' is not in this build",
            bag.GetValue("plugins.steam.state", 0).AsString, StringComparison.Ordinal);
        Assert.Null(bag.FindInfo("plugins.steam.appId"));

        bed.Edit("plugins.meter.volume", new Variant(8L));
        bed.Edit("plugins.meter.greeting", new Variant("hi"));
        Assert.True(bed.Dialog.Save());

        MeterSettings? live = host.Settings("meter") as MeterSettings;
        Assert.NotNull(live);
        Assert.Equal(8u, live.Volume);

        MeterSettings read = new MeterSettings();
        EnabledPlugin? entry = settings.FindPlugin("meter");
        Assert.NotNull(entry);
        Assert.True(EnabledPlugin.ReadSettings([.. entry.Settings], read).IsOk);
        Assert.Equal(8u, read.Volume);
        Assert.Equal("hi", read.Greeting);
        Assert.Equal(Unknown,
            Encoding.UTF8.GetString([.. settings.FindPlugin("steam")!.Settings]));

        bed.Context.Plugins = null;
        host.Unload();
    }

    /// The plugins section: the entries under "In this project", each with an Enabled box; what
    /// the project could enable under "Available", unchecked. Save turns off an entry left
    /// unchecked, the project keeping its settings, and adds a plugin checked, saying the plugins
    /// changed; checking a package turned off brings its settings back.
    [Fact]
    public void ThePluginsSectionShowsEntriesAndWhatCouldBeEnabledAndSaveAddsAndRemoves()
    {
        using Bed bed = new Bed();
        bed.Dialog.Close();

        ProjectSettings settings = bed.Project.Settings;
        const string Configured = "<i32 name=\"appId\">480</i32>";
        EnabledPlugin steam = new EnabledPlugin { Id = "steam" };
        steam.Settings.AddRange(Encoding.UTF8.GetBytes(Configured));
        settings.Plugins.Add(steam);

        PluginManifest lantern = new PluginManifest
        {
            Id = "lantern",
            Name = "Lantern",
            Version = "0.3.0",
            EngineVersion = EngineVersion.Version,
        };

        lantern.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        lantern.Platforms.Add(new PluginPlatform { Platform = "Linux64" });

        string packageDir = CorePath.Join(bed.Project.Directory, "Plugins/Lantern");
        _ = FileSystem.CreateDirectory(CorePath.Join(bed.Project.Directory, "Plugins"));
        _ = FileSystem.CreateDirectory(packageDir);

        Result<string> xml = lantern.Write();
        Assert.True(xml.IsOk);
        Assert.True(FileSystem.WriteFile(CorePath.Join(packageDir, "Plugin.xml"),
            Encoding.UTF8.GetBytes(xml.Value)).IsOk);

        string said = string.Empty;
        bed.Context.OnStatus = text => said = text;
        Assert.True(bed.Dialog.Open(bed.Root));

        PropertyBag bag = bed.Bag;
        PropertyInfo? entries = bag.FindInfo("plugins");
        Assert.NotNull(entries);
        Assert.Equal(PropertyKind.Group, entries.Kind);
        Assert.Equal("In this project", entries.DisplayName);
        Assert.True(bed.Dialog.Grid!.IsOpen("plugins"));
        Assert.True(bed.Dialog.Grid.IsOpen("plugins.steam"));
        Assert.True(bag.GetValue("plugins.steam.enabled", 0).AsBool);

        PropertyInfo? available = bag.FindInfo("available");
        Assert.NotNull(available);
        Assert.Equal("Available", available.DisplayName);

        PropertyInfo? lanternHeader = bag.FindInfo("available.0");
        Assert.NotNull(lanternHeader);
        Assert.Equal("Lantern 0.3.0 (Plugins/Lantern)", lanternHeader.DisplayName);
        Assert.True(bed.TextIs("available.0.state", "available: Engine part on Linux64"));
        Assert.False(bag.GetValue("available.0.enabled", 0).AsBool);

        bed.Edit("plugins.steam.enabled", new Variant(false));
        bed.Edit("available.0.enabled", new Variant(true));
        Assert.True(bed.Dialog.Save());
        Assert.Null(settings.FindPlugin("steam"));

        EnabledPlugin? off = settings.FindDisabledPlugin("steam");
        Assert.NotNull(off);
        Assert.Equal(Configured, Encoding.UTF8.GetString([.. off.Settings]));

        EnabledPlugin? added = settings.FindPlugin("lantern");
        Assert.NotNull(added);
        Assert.Equal("Plugins/Lantern", added.Path);
        Assert.Empty(added.Platforms);
        Assert.True(FileSystem.DirectoryExists(packageDir), "a package's folder stays");
        Assert.Contains("The plugins changed", said, StringComparison.Ordinal);

        // The package configured, turned off, then checked again: its settings come back.
        const string Wick = "<i32 name=\"wick\">7</i32>";
        added.Settings.AddRange(Encoding.UTF8.GetBytes(Wick));
        bed.Dialog.Close();
        Assert.True(bed.Dialog.Open(bed.Root));
        bed.Edit("plugins.lantern.enabled", new Variant(false));
        Assert.True(bed.Dialog.Save());
        Assert.Null(settings.FindPlugin("lantern"));
        Assert.NotNull(settings.FindDisabledPlugin("lantern"));

        bed.Dialog.Close();
        Assert.True(bed.Dialog.Open(bed.Root));
        Assert.NotNull(bed.Bag.FindInfo("available.0"));
        bed.Edit("available.0.enabled", new Variant(true));
        Assert.True(bed.Dialog.Save());

        EnabledPlugin? back = settings.FindPlugin("lantern");
        Assert.NotNull(back);
        Assert.Equal("Plugins/Lantern", back.Path);
        Assert.Equal(Wick, Encoding.UTF8.GetString([.. back.Settings]));
        Assert.Null(settings.FindDisabledPlugin("lantern"));
    }

    [Fact]
    public void SaveKeepsThePathMirrorsAndTellsTheEditorCancelAndClosingLeaveTheManifest()
    {
        using Bed bed = new Bed();
        ProjectSettings settings = bed.Project.Settings;
        Assert.Equal(string.Empty, settings.DefaultScene);

        bed.Edit("name", new Variant("Cancelled"));

        Button? cancel = bed.FindButton("settings-cancel");
        Assert.NotNull(cancel);
        Assert.True(cancel.HandleActivate());
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal("Settings", settings.Name);
        Assert.Equal(0, bed.Changed);

        Assert.True(bed.Dialog.Open(bed.Root));
        bed.Edit("name", new Variant("Closed"));

        // Its close button, Escape.
        bed.Dialog.Window!.Close();
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal("Settings", settings.Name);
        Assert.Equal(0, bed.Changed);

        Assert.True(bed.Dialog.Open(bed.Root));

        Button? save = bed.FindButton("settings-save");
        Assert.NotNull(save);
        Assert.True(save.HandleActivate());
        Assert.False(bed.Dialog.IsOpen);
        Assert.Equal(bed.Scene, settings.DefaultSceneId);
        Assert.Equal(bed.ScenePath, settings.DefaultScene);
        Assert.Equal(1, bed.Changed);

        // Cleared, its mirror goes with it.
        Assert.True(bed.Dialog.Open(bed.Root));
        bed.Edit("defaultSceneId", new Variant(string.Empty));
        Assert.True(bed.Dialog.Save());
        Assert.Equal(string.Empty, settings.DefaultScene);
        Assert.Equal(2, bed.Changed);
    }

    /// A project named Settings, its default scene a scene of its own, one other UI font and an
    /// older engine's stamp; the dialog open over a GUI scene, its slots over services of their
    /// own; the times the editor was told of a save.
    private sealed class Bed : IDisposable
    {
        internal const string Dir = "scratch_project_settings";

        internal const string OldStamp = "0.0.1-older";

        internal static readonly Guid Font = new Guid(0xf0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        internal Bed()
        {
            _ = FileSystem.RemoveDirectoryRecursive(Dir);

            // No plugin: the sections are the settings'.
            Assert.True(EditorProject.Create(Dir, "Settings", [], []).IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;

            Instance? scene = Project.SourceDb.RootGroup.CreateInstance("Level",
                typeof(Diligent.Scene.Resource.SceneDocument).FullName!);
            Assert.NotNull(scene);
            Scene = scene.Id;
            ScenePath = scene.GetPath();

            ProjectSettings settings = Project.Settings;
            settings.DefaultSceneId = Scene;
            settings.UiFontIds.Add(Font);
            settings.EngineVersion = OldStamp;

            Context.SetProject(Project);
            Context.OnProjectSettingsChanged = () => Changed++;

            Root = GuiFixtures.NewScene(900.0f, 700.0f);
            Dialog = new ProjectSettingsDialog(Context, Refs,
                MarkupFixtures.LoadMarkup(ProjectSettingsDialog.MarkupPath))
            {
                // No plugin the project could enable either: the sections are the settings'.
                LinkedParts = NoParts,
            };

            Assert.True(Dialog.Open(Root));
            Root.UpdateLayout();
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        /// Outlives the dialog: its slots borrow it.
        internal ResourceRefServices Refs { get; } = new ResourceRefServices();

        internal List<PluginPart> NoParts { get; } = [];

        internal SceneRoot Root { get; }

        internal ProjectSettingsDialog Dialog { get; }

        internal Guid Scene { get; }

        internal string ScenePath { get; }

        internal int Changed { get; private set; }

        internal PropertyBag Bag => Dialog.Rows!;

        /// One edit of `path` to `value`, as a row's gesture ends.
        internal void Edit(string path, Variant value)
        {
            Bag.BeginEdit(path);
            Bag.CommitEdit(path, new PropertyWrite(value));
        }

        /// Whether `path`'s value is the text `expected`.
        internal bool TextIs(string path, string expected) =>
            Bag.GetValue(path, 0).AsString == expected;

        internal long IntAt(string path) => Bag.GetValue(path, 0).AsInt;

        /// Whether the grid's editor for `info` is the inspector's asset slot.
        internal bool IsSlot(PropertyInfo info)
        {
            PropertyEditorRegistry editors = Dialog.Grid!.Editors;
            return editors.Create(editors.Choose(info)) is ResourceRefEditor;
        }

        internal Button? FindButton(string id) =>
            Dialog.Window!.Content!.FindElement(id) as Button;

        public void Dispose()
        {
            // Closed while the root is there, before the services its slots borrow.
            Dialog.Detach();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
