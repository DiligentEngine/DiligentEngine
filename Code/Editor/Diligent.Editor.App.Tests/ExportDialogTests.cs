using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// The export dialog over its markup (Data/Editor/Export.xml), a presets controller and a scratch
/// templates root: the presets listed and the selected one's settings on the grid in their
/// sections under the card naming the template it exports with (or why none), a template picked by
/// name deciding the platform and config, edits applied as made and saved when the selection
/// moves, an override's rows shown only while it overrides, add, duplicate and remove (after
/// asking), and Export running the selected preset after saving. Then the card naming a template
/// the preset picks that is not installed, and what to do; the platform and config read only under
/// a template and editable again under Any; the extra files a list, edited, shortened and an empty
/// row dropped; the render and window overrides' rows; a save as it closes; Export Templates
/// opened over it, the card following what it installed.
public class ExportDialogTests
{
    /// The presets, their settings in their sections, and the template each exports with, or why
    /// none; a template picked by name decides the platform and config, which are then read only.
    [Fact]
    public void ThePresetsTheirSettingsInSectionsAndTheTemplateEachExportsWith()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        Assert.Equal(2, dialog.PresetCount);
        Assert.Equal(0, dialog.SelectedIndex);

        PropertyBag rows = dialog.Rows!;
        Assert.True(f.TextIs("name", "Linux"));
        Assert.Equal("General", rows.FindInfo("name")!.Category);
        Assert.Equal("Content", rows.FindInfo("stageSymbols")!.Category);
        Assert.Equal("Display", rows.FindInfo("orientation")!.Category);

        // Linux resolves to the installed template; Web has none here, and says so.
        Assert.NotNull(dialog.Resolved);
        Assert.Equal("t-linux", dialog.Resolved.Id);
        Assert.Equal("Exports with Linux Release", dialog.ResolveText);
        Assert.True(dialog.ExportButton!.Enabled);

        dialog.Select(1);
        Assert.Null(dialog.Resolved);
        Assert.Equal("No template for Web Release here", dialog.ResolveText);
        Assert.False(dialog.ExportButton.Enabled);

        // A template picked by name decides the platform and config, which then are read only.
        PropertyInfo? template = dialog.Rows!.FindInfo("template");
        Assert.NotNull(template);
        Assert.True(template.Choices.Count >= 2, "Any, then each template");
        Assert.Equal(0, f.IntAt("template"));

        long installed = -1;
        foreach (PropertyChoice choice in template.Choices)
        {
            if (choice.Name == "Linux Release")
            {
                installed = choice.Value;
            }
        }

        Assert.True(installed > 0);
        f.Edit("template", new Variant(installed));
        Assert.Equal("t-linux", f.Presets.At(1).TemplateId);
        Assert.Equal("Linux64", f.Presets.At(1).Platform);
        Assert.True(dialog.Rows!.FindInfo("platform")!.ReadOnly);
        Assert.NotNull(dialog.Resolved);
    }

    /// Edits apply as made and are saved when the selection moves; export saves first.
    [Fact]
    public void EditsApplyAsMadeAndSaveWhenTheSelectionMovesExportSavesFirst()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        Assert.Equal(0, dialog.SelectedIndex);

        f.Edit("name", new Variant("Linux Desktop"));
        f.Edit("pruneToReachable", new Variant(true));
        Assert.Equal("Linux Desktop", f.Presets.At(0).Name);
        Assert.True(f.Presets.At(0).PruneToReachable);
        Assert.Equal(0, f.Saves);

        dialog.Select(1);
        Assert.Equal(1, f.Saves);
        dialog.Select(0);
        Assert.Equal(1, f.Saves);

        // Export saves what is pending, then runs the selected preset.
        f.Edit("pruneToReachable", new Variant(false));
        dialog.ExportSelected();
        Assert.Equal(2, f.Saves);
        Assert.Single(f.Exported);
        Assert.Equal("Linux Desktop", f.Exported[0]);
        Assert.False(f.ExportedAll);
        Assert.False(dialog.IsOpen);
    }

    /// A preset holds the game its own way (a phone-facing Web preset says Landscape), its row
    /// shown only while it does, and the dialog shows the preset's choice again when it is
    /// selected.
    [Fact]
    public void APresetOverridesTheOrientationItsRowShownOnlyWhileItDoes()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        Assert.Equal(0, dialog.SelectedIndex);
        Assert.False(f.FlagAt("overridesOrientation"));
        Assert.False(f.Shows("orientation"));

        f.Edit("overridesOrientation", new Variant(true));
        Assert.True(f.Shows("orientation"));
        f.Edit("orientation", new Variant((long)ScreenOrientation.Landscape));
        Assert.True(f.Presets.At(0).OverridesOrientation);
        Assert.Equal(ScreenOrientation.Landscape, f.Presets.At(0).Orientation);
        Assert.False(f.Presets.At(1).OverridesOrientation);

        // The other preset shows its own; coming back shows this one's again.
        dialog.Select(1);
        Assert.False(f.FlagAt("overridesOrientation"));
        dialog.Select(0);
        Assert.True(f.FlagAt("overridesOrientation"));
        Assert.Equal((long)ScreenOrientation.Landscape, f.IntAt("orientation"));
    }

    /// An Android preset's app (its id, version, name, icon, package and keystore) has a section
    /// of its own, shown for an Android preset alone; Android is a platform to pick with no
    /// template installed.
    [Fact]
    public void AnAndroidPresetsAppRowsShownForItAlone()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        Assert.Equal(0, dialog.SelectedIndex);

        PropertyInfo? row = f.Bag.FindInfo("androidApplicationId");
        Assert.NotNull(row);
        Assert.Equal("Android", row.Category);
        Assert.False(f.Shows("androidApplicationId"), "a Linux preset");

        // Android64 is offered though no template here has it.
        long android = -1;
        foreach (PropertyChoice choice in f.Bag.FindInfo("platform")!.Choices)
        {
            if (choice.Name == "Android64")
            {
                android = choice.Value;
            }
        }

        Assert.True(android >= 0);
        f.Edit("platform", new Variant(android));
        Assert.Equal("Android64", f.Presets.At(0).Platform);
        foreach (string path in new[]
        {
            "androidApplicationId", "androidVersionCode", "androidVersionName", "androidLabel",
            "androidIcon", "androidPackage", "androidKeystore", "androidKeyAlias",
        })
        {
            Assert.NotNull(f.Bag.FindInfo(path));
            Assert.True(f.Shows(path), path);
        }

        f.Edit("androidApplicationId", new Variant("com.studio.game"));
        f.Edit("androidVersionCode", new Variant(4L));
        f.Edit("androidPackage", new Variant((long)AndroidPackageKind.Bundle));
        f.Edit("androidKeystore", new Variant("keys/release.jks"));
        Assert.Equal("com.studio.game", f.Presets.At(0).AndroidApplicationId);
        Assert.Equal(4u, f.Presets.At(0).AndroidVersionCode);
        Assert.Equal(AndroidPackageKind.Bundle, f.Presets.At(0).AndroidPackaging);
        Assert.Equal("keys/release.jks", f.Presets.At(0).AndroidKeystore);

        // The Web preset hides them; this one shows its values again.
        dialog.Select(1);
        Assert.False(f.Shows("androidApplicationId"));
        dialog.Select(0);
        Assert.True(f.Shows("androidApplicationId"));
        Assert.True(f.TextIs("androidApplicationId", "com.studio.game"));
        Assert.Equal(4L, f.IntAt("androidVersionCode"));
    }

    /// An Android preset's icon and keystore are paths with Browse: the icon from the project's
    /// PNGs with the editor's picker, the keystore with the system's dialog (kept outside the
    /// project as a rule), named relative to the project when it is inside it.
    [Fact]
    public void AnAndroidPresetsIconAndKeystoreAreBrowsedFor()
    {
        using Fixture f = new Fixture();
        f.WriteProjectFiles("Branding/AppIcon.png", "Branding/notes.txt", "Cooked/Icon.png",
            "keys/release.jks");

        f.Presets.Add(new ExportPreset
        {
            Name = "Phone",
            Platform = "Android64",
        });

        ExportDialog dialog = f.Open();
        dialog.Select(2);
        Assert.Equal(ExportPathEditor.Hint, f.Bag.FindInfo("androidIcon")!.Hint);
        Assert.Equal(ExportPathEditor.Hint, f.Bag.FindInfo("androidKeystore")!.Hint);

        dialog.Browse("androidIcon");
        Assert.Single(f.Picks);
        Assert.Single(f.Picks[0].Items);
        Assert.Equal("Branding/AppIcon.png", f.Picks[0].Items[0].Key);
        f.Picks[0].OnPicked!("Branding/AppIcon.png");
        Assert.Equal("Branding/AppIcon.png", f.Presets.At(2).AndroidIcon);

        f.FromDisk.Add(CorePath.Join(f.Project, "keys/release.jks"));
        dialog.Browse("androidKeystore");
        Assert.Equal("keys/release.jks", f.Presets.At(2).AndroidKeystore);

        f.FromDisk.Clear();
        f.FromDisk.Add("/home/me/keys/upload.jks");
        dialog.Browse("androidKeystore");
        Assert.Equal("/home/me/keys/upload.jks", f.Presets.At(2).AndroidKeystore);
        Assert.Empty(f.Notices);
    }

    /// A preset's quality level is one of the project's levels, offered by name, or the project's
    /// default.
    [Fact]
    public void APresetStartsAtTheProjectsDefaultOrOneOfItsQualityLevels()
    {
        using Fixture f = new Fixture();
        Guid low = new Guid(0xA1, 0xA2, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid high = new Guid(0xA3, 0xA4, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        f.Levels.Add(new ProjectQualityLevel { Id = low, Name = "Quality/Low" });
        f.Levels.Add(new ProjectQualityLevel { Id = high, Name = "Quality/High" });

        // The other preset already starts at High.
        f.Presets.At(1).QualityLevelId = high;

        ExportDialog dialog = f.Open();
        Assert.Equal(0, dialog.SelectedIndex);

        PropertyInfo? row = dialog.Rows!.FindInfo("qualityLevel");
        Assert.NotNull(row);
        Assert.Equal(3, row.Choices.Count);
        Assert.Equal("The project's default", row.Choices[0].Name);
        Assert.Equal("Quality/Low", row.Choices[1].Name);
        Assert.Equal(0, f.IntAt("qualityLevel"));

        f.Edit("qualityLevel", new Variant(1L));
        Assert.Equal(low, f.Presets.At(0).QualityLevelId);
        f.Edit("qualityLevel", new Variant(2L));
        Assert.Equal(high, f.Presets.At(0).QualityLevelId);

        dialog.Select(1);
        Assert.Equal(2, f.IntAt("qualityLevel"));
        dialog.Select(0);
        f.Edit("qualityLevel", new Variant(0L));
        Assert.Equal(Guid.Empty, f.Presets.At(0).QualityLevelId);
    }

    /// Add takes the host's platform, Duplicate names the copy, Remove asks first and keeps a
    /// neighbour selected; each saves.
    [Fact]
    public void AddDuplicateAndRemoveAfterAsking()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();

        dialog.AddPreset();
        Assert.Equal(3, dialog.PresetCount);
        Assert.Equal(2, dialog.SelectedIndex);
        Assert.Equal("Linux64", f.Presets.At(2).Platform);
        Assert.True(f.TextIs("name", "New Preset"));

        dialog.Select(0);
        dialog.DuplicateSelected();
        Assert.Equal(4, dialog.PresetCount);
        Assert.Equal(3, dialog.SelectedIndex);
        Assert.Equal("Linux Copy", f.Presets.At(3).Name);

        // Remove asks; Escape keeps it, Remove removes it.
        dialog.RemoveSelected();
        MessageBox? question = PagesBed.FindBox(f.Ui);
        Assert.NotNull(question);
        Assert.Equal(
            "Remove the preset 'Linux Copy'? Its settings go; what it exported stays.",
            question.Message);
        question.RequestClose();
        Assert.Equal(4, dialog.PresetCount);

        dialog.RemoveSelected();
        question = PagesBed.FindBox(f.Ui);
        Assert.NotNull(question);
        Assert.NotNull(question.ButtonAt(1));
        Assert.True(question.ButtonAt(1)!.HandleActivate());
        Assert.Equal(3, dialog.PresetCount);
        Assert.Equal(2, dialog.SelectedIndex);
        Assert.True(f.Saves >= 3);

        dialog.ExportAll();
        Assert.True(f.ExportedAll);
    }

    /// A preset picking a template by an id not installed here says so on the card, and what to
    /// do.
    [Fact]
    public void TheCardSaysWhyThereIsNoTemplate()
    {
        using Fixture f = new Fixture();
        f.Presets.At(1).TemplateId = "t-gone";

        ExportDialog dialog = f.Open();
        dialog.Select(1);
        Assert.Null(dialog.Resolved);
        Assert.Equal("Template 't-gone' is not installed here", dialog.ResolveText);
        Assert.Equal("Install or create one in Export Templates, or pick another platform.",
            dialog.ResolveDetail);
        dialog.Select(0);
        Assert.StartsWith("Linux64 · Release", dialog.ResolveDetail, StringComparison.Ordinal);
    }

    /// Under a template picked by name the platform and config are read only; back on Any they may
    /// be chosen again, and the preset names no template.
    [Fact]
    public void ThePlatformAndConfigAreReadOnlyOnlyUnderATemplate()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        Assert.False(dialog.Rows!.FindInfo("platform")!.ReadOnly);
        Assert.False(dialog.Rows.FindInfo("config")!.ReadOnly);

        f.Edit("template", new Variant(1L));
        Assert.NotEqual(string.Empty, f.Presets.At(0).TemplateId);
        Assert.True(dialog.Rows.FindInfo("platform")!.ReadOnly);
        Assert.True(dialog.Rows.FindInfo("config")!.ReadOnly);

        f.Edit("template", new Variant(0L));
        Assert.Equal(string.Empty, f.Presets.At(0).TemplateId);
        Assert.False(dialog.Rows.FindInfo("platform")!.ReadOnly);
        Assert.False(dialog.Rows.FindInfo("config")!.ReadOnly);
    }

    /// The extra files are a list: an element each, an edit to one applying, one removed going,
    /// and a row added and left empty dropped.
    [Fact]
    public void TheExtraFilesAreAList()
    {
        using Fixture f = new Fixture();
        f.Presets.At(0).AdditionalFiles.Add("LICENSE.txt");
        f.Presets.At(0).AdditionalFiles.Add("README.md");

        ExportDialog dialog = f.Open();
        PropertyInfo? files = dialog.Rows!.FindInfo("additionalFiles");
        Assert.NotNull(files);
        Assert.Equal(PropertyKind.List, files.Kind);
        Assert.Equal("Content", files.Category);
        Assert.Equal(2, dialog.Rows.ElementCount("additionalFiles", 0));
        Assert.True(f.TextIs("additionalFiles.0", "LICENSE.txt"));
        Assert.True(f.TextIs("additionalFiles.1", "README.md"));

        f.Edit("additionalFiles.0", new Variant("COPYING"));
        Assert.Equal(2, f.Presets.At(0).AdditionalFiles.Count);
        Assert.Equal("COPYING", f.Presets.At(0).AdditionalFiles[0]);

        Assert.True(dialog.Rows.EditList("additionalFiles",
            new ListEdit(ListEdit.ListOp.Remove, 1)));
        Assert.Single(f.Presets.At(0).AdditionalFiles);

        Assert.True(dialog.Rows.EditList("additionalFiles",
            new ListEdit(ListEdit.ListOp.Insert, 1)));
        Assert.Equal(2, dialog.Rows.ElementCount("additionalFiles", 0));
        Assert.Single(f.Presets.At(0).AdditionalFiles);
        Assert.Equal("COPYING", f.Presets.At(0).AdditionalFiles[0]);
    }

    /// The render size's and the window's rows show only while the preset overrides them.
    [Fact]
    public void TheRenderAndWindowOverridesRowsShowOnlyWhileTheyOverride()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        Assert.Equal(0, dialog.SelectedIndex);
        Assert.False(f.Shows("renderWidth"));
        Assert.False(f.Shows("renderHeight"));
        Assert.False(f.Shows("renderFit"));
        Assert.False(f.Shows("windowWidth"));
        Assert.False(f.Shows("windowMode"));
        Assert.False(f.Shows("windowResizable"));
        Assert.True(f.Shows("overridesRender"));
        Assert.True(f.Shows("overridesWindow"));

        f.Edit("overridesRender", new Variant(true));
        Assert.True(f.Shows("renderWidth"));
        Assert.True(f.Shows("renderHeight"));
        Assert.True(f.Shows("renderFit"));
        Assert.False(f.Shows("windowWidth"), "the window's still hidden");

        f.Edit("renderWidth", new Variant(1280L));
        Assert.True(f.Presets.At(0).OverridesRender);
        Assert.Equal(1280u, f.Presets.At(0).RenderWidth);

        f.Edit("overridesWindow", new Variant(true));
        Assert.True(f.Shows("windowWidth"));
        Assert.True(f.Shows("windowHeight"));
        Assert.True(f.Shows("windowMode"));
        Assert.True(f.Shows("windowResizable"));

        f.Edit("overridesRender", new Variant(false));
        Assert.False(f.Shows("renderWidth"));
        Assert.False(f.Shows("renderFit"));
        Assert.True(f.Shows("windowWidth"));
    }

    /// What was edited is saved as it closes, however it closes; nothing edited, nothing saved.
    [Fact]
    public void ClosingSavesWhatWasEdited()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        dialog.Close();
        Assert.Equal(0, f.Saves);

        Assert.True(dialog.Open(f.Ui));
        f.Edit("stageSymbols", new Variant(true));
        Assert.Equal(0, f.Saves);
        Assert.True(f.FindButton("export-close")!.HandleActivate());
        Assert.False(dialog.IsOpen);
        Assert.Equal(1, f.Saves);
        Assert.True(f.Presets.At(0).StageSymbols);
    }

    /// Export Templates opens over it from its button, and once it closes the card follows what it
    /// installed: a preset that had no template here exports with the new one.
    [Fact]
    public void ExportTemplatesOpensOverItAndTheCardFollowsWhatChanged()
    {
        using Fixture f = new Fixture();
        ExportDialog dialog = f.Open();
        dialog.Select(1);
        Assert.Equal("No template for Web Release here", dialog.ResolveText);
        Assert.False(dialog.ExportButton!.Enabled);

        Assert.True(f.FindButton("export-templates")!.HandleActivate());
        Assert.Equal(1, f.TemplatesOpened);
        Assert.NotNull(f.TemplatesClosed);
        Assert.Equal("No template for Web Release here", dialog.ResolveText);

        f.WriteTemplate("t-web", "Web Release", "Web");
        f.TemplatesClosed();
        Assert.Equal(1, dialog.SelectedIndex);
        Assert.NotNull(dialog.Resolved);
        Assert.Equal("t-web", dialog.Resolved.Id);
        Assert.Equal("Exports with Web Release", dialog.ResolveText);
        Assert.True(dialog.ExportButton.Enabled);

        bool listed = false;
        foreach (PropertyChoice choice in dialog.Rows!.FindInfo("template")!.Choices)
        {
            if (choice.Name == "Web Release")
            {
                listed = true;
            }
        }

        Assert.True(listed, "the template row offers it");
    }

    /// Extra files are the project's: Add Files lists its own files (not the folders the editor, a
    /// cook or an export writes) and adds the one picked by its project-relative path; From Disk
    /// takes a file inside the project the same way (once) and refuses one outside it.
    [Fact]
    public void ExtraFilesComeFromTheProjectNamedRelativeToIt()
    {
        using Fixture f = new Fixture();
        f.WriteProjectFiles("CREDITS.md", "Docs/manual.txt", "Cooked/a.bin",
            "Cooked-android/b.bin", ".cache/c.bin", "Dist/Linux64/game");

        ExportDialog dialog = f.Open();
        Assert.Equal(0, dialog.SelectedIndex);

        dialog.AddFiles();
        Assert.Single(f.Picks);

        List<PickerItem> items = f.Picks[0].Items;
        Assert.Equal(2, items.Count);
        Assert.Equal("CREDITS.md", items[0].Key);
        Assert.Equal("Docs/manual.txt", items[1].Key);
        f.Picks[0].OnPicked!("Docs/manual.txt");
        Assert.Single(f.Presets.At(0).AdditionalFiles);
        Assert.Equal("Docs/manual.txt", f.Presets.At(0).AdditionalFiles[0]);

        // From Disk: inside the project it joins by its relative path (once); outside, it is
        // refused.
        f.FromDisk.Add(CorePath.Join(f.Project, "CREDITS.md"));
        f.FromDisk.Add(CorePath.Join(f.Project, "Docs/manual.txt"));
        f.FromDisk.Add("/elsewhere/licence.txt");
        dialog.AddFilesFromDisk();
        Assert.Equal(2, f.Presets.At(0).AdditionalFiles.Count);
        Assert.Equal("CREDITS.md", f.Presets.At(0).AdditionalFiles[1]);
        Assert.Single(f.Notices);
        Assert.StartsWith("/elsewhere/licence.txt is outside the project", f.Notices[0],
            StringComparison.Ordinal);
    }

    private sealed class Fixture : IDisposable
    {
        internal Fixture()
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_export_dialog_root");
            HostDir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_export_dialog_host");
            Project = CorePath.Join(FileSystem.CurrentDirectory,
                "scratch_export_dialog_project");
            Clean();
            Assert.True(FileSystem.CreateDirectory(Root));

            // An empty directory: no player there, so the host build resolves nothing a test asks
            // for.
            Assert.True(FileSystem.CreateDirectory(HostDir));
            WriteTemplate("t-linux", "Linux Release", "Linux64");

            _ = Presets.Add(new ExportPreset
            {
                Name = "Linux",
                Platform = "Linux64",
            });

            // A platform no machine running the tests hosts (the registry always adds the running
            // build as a template, so a Win64 preset finds one on a Windows runner).
            _ = Presets.Add(new ExportPreset
            {
                Name = "Web",
                Platform = "Web",
            });

            Ui = GuiFixtures.NewScene(1000.0f, 700.0f);
        }

        internal string Root { get; }

        internal string HostDir { get; }

        internal string Project { get; }

        internal SceneRoot Ui { get; }

        internal ExportPresetsController Presets { get; } = new ExportPresetsController();

        internal int Saves { get; private set; }

        internal List<string> Exported { get; } = [];

        internal bool ExportedAll { get; private set; }

        /// What Export Templates was told to tell as it closes; null until it opens.
        internal System.Action? TemplatesClosed { get; private set; }

        internal int TemplatesOpened { get; private set; }

        internal ExportDialog? Dialog { get; private set; }

        /// The pickers the dialog opened.
        internal List<PickerRequest> Picks { get; } = [];

        internal List<string> Notices { get; } = [];

        /// What the system's dialog answers.
        internal List<string> FromDisk { get; } = [];

        /// The project's quality levels the seam offers.
        internal List<ProjectQualityLevel> Levels { get; } = [];

        internal PropertyBag Bag => Dialog!.Rows!;

        /// An installed template's bundle (its manifest) under the root.
        internal void WriteTemplate(string id, string name, string platform)
        {
            string dir = CorePath.Join(Root, id);
            Assert.True(FileSystem.CreateDirectory(dir));

            ExportTemplate template = new ExportTemplate
            {
                Id = id,
                Name = name,
                Platform = platform,
                Config = "Release",
                EngineVersion = EngineVersion.Version,
                PlayerBinary = "Diligent.Engine.Player.Desktop",
            };

            Assert.True(ExportTemplates.SaveManifest(new NativeFileSystem(dir), template).IsOk);
        }

        /// Empty files under the project, their folders made.
        internal void WriteProjectFiles(params string[] files)
        {
            _ = FileSystem.RemoveDirectoryRecursive(Project);
            foreach (string file in files)
            {
                string full = CorePath.Join(Project, file);
                Assert.True(FileSystem.CreateDirectory(new string(CorePath.Parent(full))));
                Assert.True(FileSystem.WriteFile(full, default).IsOk);
            }
        }

        internal ExportDialogSeams Seams() =>
            new ExportDialogSeams
            {
                Refresh = registry => registry.Refresh(Root, HostDir),
                Save = () => Saves++,
                RunExport = (preset, all) =>
                {
                    Exported.Add(preset);
                    ExportedAll = all;
                },
                OpenTemplates = closed =>
                {
                    TemplatesOpened++;
                    TemplatesClosed = closed;
                },
                Pick = Picks.Add,
                Notify = Notices.Add,
                PickFiles = chosen => chosen(FromDisk),
                QualityLevels = outLevels =>
                {
                    foreach (ProjectQualityLevel level in Levels)
                    {
                        outLevels.Add(new ProjectQualityLevel
                        {
                            Id = level.Id,
                            Name = level.Name,
                        });
                    }
                },
                ProjectRoot = Project,
                HostPlatform = "Linux64",
                OutputRoot = "/tmp/project/Dist",
            };

        /// The dialog open over the root, laid out.
        internal ExportDialog Open()
        {
            Dialog = new ExportDialog(Presets, Seams(),
                MarkupFixtures.LoadMarkup(ExportDialog.MarkupPath));
            Assert.True(Dialog.Open(Ui));
            Ui.UpdateLayout();
            return Dialog;
        }

        /// One edit of `path` to `value`, as a row's gesture ends.
        internal void Edit(string path, Variant value)
        {
            Bag.BeginEdit(path);
            Bag.CommitEdit(path, new PropertyWrite(value));
        }

        internal bool TextIs(string path, string expected) =>
            Bag.GetValue(path, 0).AsString == expected;

        internal bool FlagAt(string path) => Bag.GetValue(path, 0).AsBool;

        internal long IntAt(string path) => Bag.GetValue(path, 0).AsInt;

        internal bool Shows(string path) => Bag.FindInfo(path)!.Visible;

        internal Button? FindButton(string id) =>
            Dialog!.Window!.Content!.FindElement(id) as Button;

        public void Dispose()
        {
            // Closed while the root is there.
            Dialog?.Close();
            Clean();
        }

        private void Clean()
        {
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            _ = FileSystem.RemoveDirectoryRecursive(HostDir);
            _ = FileSystem.RemoveDirectoryRecursive(Project);
        }
    }
}
