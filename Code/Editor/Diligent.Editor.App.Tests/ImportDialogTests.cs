using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Pipeline.Importer;
using Diligent.Runtime.Client;
using Xunit;
using Label = Diligent.GUI.Label;
using Panel = Diligent.GUI.Panel;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App.Tests;

/// The type the tests' box files are listed by, so a preview can be registered for it.
public class ImportPreviewThing : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

/// The import window over its markup (Data/Editor/Import.xml) and an import of the test's own:
/// what a file would create shown by kind, each kept or not and named; Import open with what it
/// will do, and waiting, saying why, while a file is being read or nothing is kept; the files
/// listed when there are several; Import making what is kept and closing. Keeps the 2026-09-21
/// regression: Import opens once inline files are described (it once stayed shut, "click Import,
/// nothing happens"). Then a file being read but not kept keeps nothing waiting; a failed file's
/// box off and its detail saying so; a row's name choosing its file; the group field picking
/// another group; the importer's choice describing the file again; a kind's box keeping or leaving
/// all of it, and mixed when its entries are; a part's rename in its details; the options' boxes
/// writing through (one pointing at nothing shown not); Import and Cancel by their buttons; and
/// the editor's one import, at once when nothing needs review, else in the window, a second
/// refused while one is open.
public class ImportDialogTests
{
    /// Previews stopped so far, and how many had been when a box last imported: Import must stop
    /// the preview before the import runs.
    private static int s_previewStops;
    private static int s_stopsWhenImported;

    [Fact]
    public void AFilesPartsInATreeUnderItByKindEachKeptImportMakesWhatIsKeptAndCloses()
    {
        using Bed bed = new Bed("scratch_import_window_plan");
        AssetImport.Session session = bed.Open("/somewhere/crate.box");
        Assert.True(bed.Window.IsOpen);
        Assert.Equal("Import", bed.Window.Window!.Title);
        Assert.True(bed.Window.FilesScroll!.Displayed, "one file is listed too");
        Assert.True(Says(bed.Window.Files!, "Box · 1"), "under its importer's label");
        Assert.True(Says(bed.Window.Facts!, "Box"));
        Assert.True(Says(bed.Window.PreviewView!, "crate.box"));
        Assert.Equal("Content", bed.Window.GroupField!.Text);

        // Under the file, its two kinds, closed: a box each beside the file's own, and a count.
        Node detail = bed.Window.Detail!;
        Assert.Equal(3, Count<CheckBox>(bed.Window.Files!));
        Assert.True(Says(bed.Window.Files!, "1 of 1"));
        Assert.True(Says(bed.Window.Files!, "2 of 2"));
        Assert.False(bed.Window.IsKindOpen(ImportResourceKind.Texture));
        Assert.Equal(0, Count<CheckBox>(detail));
        Assert.Equal(0, Count<TextField>(detail));
        Assert.True(Says(detail,
            "What it makes is in the tree under it: open a kind, and select an item to see it."));

        // Opened, each kind lists its items, each with its box.
        bed.Window.SetKindOpen(ImportResourceKind.Mesh, true);
        bed.Window.SetKindOpen(ImportResourceKind.Texture, true);
        Assert.Equal(6, Count<CheckBox>(bed.Window.Files!));

        // A part selected: what it is, its name to give it, its box; the file's row unlit.
        bed.Window.SelectPart(0, 1);
        Assert.Equal(1, bed.Window.SelectedPart);
        Assert.Equal(1, Count<TextField>(detail));
        Assert.True(Says(detail, "Texture"));
        Assert.True(Says(detail, "As the file has it"));
        Assert.True(Says(detail, "Wood is 64 × 64"), "its facts, as the importer tells them");

        // Box: a mesh, nothing to tell.
        bed.Window.SelectPart(0, 0);
        Assert.False(Says(detail, "As the file has it"));
        bed.Window.SelectPart(0, 1);
        Assert.False(((UIWidget)FileRow(bed.Window, 0)).HasClass("selected"));

        List<Panel> parts = [];
        RowsOf(bed.Window, "import-part", parts);
        Assert.Equal(3, parts.Count);
        Assert.True(parts[1].HasClass("selected"));
        Assert.False(parts[0].HasClass("selected"));

        bed.Window.Select(0);
        Assert.Equal(-1, bed.Window.SelectedPart);
        Assert.True(((UIWidget)FileRow(bed.Window, 0)).HasClass("selected"));
        Assert.True(bed.Window.IsKindOpen(ImportResourceKind.Texture), "the tree stays open");
        Assert.True(Says(detail, "crate.box"), "its title");
        Assert.Equal("Import", bed.Window.ImportButton!.Text);
        Assert.Equal(0, Count<ComboBox>(detail));
        Assert.True(bed.Window.ImportButton.Enabled, "the regression: open once described");
        Assert.Equal("Into Content.", bed.Window.Why);
        Assert.False(bed.Window.WhyLine!.HasClass("refused"));

        // Rust left out.
        session.Files[0].Plan.Entries[2].Enabled = false;
        Assert.True(bed.Window.Import());
        Assert.False(bed.Window.IsOpen);
        Assert.NotNull(bed.Top.GetInstance("Box"));
        Assert.NotNull(bed.Top.GetInstance("Wood"));
        Assert.Null(bed.Top.GetInstance("Rust"));
        Assert.True(session.Closed, "the window let go of it");
        Assert.Null(bed.Window.Session);
        Assert.Null(session.OnChanged);
    }

    [Fact]
    public void ImportWaitsWhileAFileIsReadSayingSoSeveralFilesAreListedNoneKeptWaits()
    {
        using Bed bed = new Bed("scratch_import_window_reading");
        AssetImport.Session session = bed.Open("/somewhere/a.box", "/somewhere/b.box");
        Assert.True(bed.Window.ImportButton!.Enabled);
        Assert.Equal("2 of 2 files into Content.", bed.Window.Why);
        Assert.True(bed.Window.FilesScroll!.Displayed);
        Assert.Equal(7, bed.Window.Files!.ChildCount);
        Assert.True(Says(bed.Window.Files, "Box · 2"));
        Assert.Equal("Import 2 Files", bed.Window.ImportButton.Text);
        Assert.Equal("b.box", NameOf(FileRow(bed.Window, 1)).Text);
        Assert.False(Says(FileRow(bed.Window, 1), "Ready"), "a ready file shows no state");
        Assert.True(((UIWidget)FileRow(bed.Window, 0)).HasClass("selected"));
        Assert.False(((UIWidget)FileRow(bed.Window, 1)).HasClass("selected"));

        // As a heavy importer's file while the worker reads it, then told it is ready.
        session.Files[1].State = AssetImport.FileState.Reading;
        session.OnChanged!(1);
        Assert.False(bed.Window.ImportButton.Enabled);
        Assert.Equal("Reading b.box...", bed.Window.Why);
        Assert.True(bed.Window.WhyLine!.HasClass("refused"));
        Assert.True(Says(FileRow(bed.Window, 1), "Reading"));
        Assert.False(bed.Window.Import(), "it stays");
        Assert.True(bed.Window.IsOpen);
        Assert.Null(bed.Top.GetInstance("Box"));

        // Its row's name chooses it: its detail says it is being read.
        Assert.True(NameOf(FileRow(bed.Window, 1)).HandleActivate());
        Assert.Equal(0, bed.Window.Selected);
        bed.Drain();
        Assert.Equal(1, bed.Window.Selected);
        Assert.True(((UIWidget)FileRow(bed.Window, 1)).HasClass("selected"));
        Assert.True(Says(bed.Window.Detail!, "Reading b.box..."));
        Assert.Equal(1, Count<ProgressBar>(bed.Window.Detail!));
        Assert.Equal(4, Count<CheckBox>(bed.Window.Files));

        session.Files[1].State = AssetImport.FileState.Ready;
        session.OnChanged(1);
        Assert.True(bed.Window.ImportButton.Enabled);
        Assert.False(bed.Window.WhyLine.HasClass("refused"));
        Assert.Equal(6, Count<CheckBox>(bed.Window.Files));

        // A file read but not kept keeps nothing waiting: only a kept file must be ready.
        Assert.True(((CheckBox)FileRow(bed.Window, 1).GetChildAt(0)!).HandleActivate());
        Assert.False(session.Files[1].Kept);
        Assert.Equal("1 of 2 files into Content.", bed.Window.Why);
        Assert.Equal("Import", bed.Window.ImportButton.Text);
        session.Files[1].State = AssetImport.FileState.Reading;
        session.OnChanged(1);
        Assert.True(bed.Window.ImportButton.Enabled);

        session.Files[0].Kept = false;
        session.OnChanged(0);
        Assert.False(bed.Window.ImportButton.Enabled);
        Assert.Equal("No file is kept.", bed.Window.Why);
        bed.Window.Close();
        Assert.True(session.Closed);
    }

    /// The preview registered for the type a file is listed by fills the pane, its facts and the
    /// size under it in place of the importer's label; made again only for another file.
    [Fact]
    public void ThePreviewForTheTypeAFileIsListedByIsShownWithItsFactsMadeAgainOnlyForAnother()
    {
        using Bed bed = new Bed("scratch_import_window_preview");
        NamePreviewFactory factory = new NamePreviewFactory();
        bed.Context.ImportPreviews.Register(factory);

        AssetImport.Session session = bed.Open("/somewhere/a.box", "/somewhere/b.box");
        Assert.NotNull(bed.Window.Preview);
        Assert.Equal(1, factory.Made);
        Assert.Equal(1, bed.Window.PreviewView!.ChildCount);
        Assert.True(Says(bed.Window.Facts!, "Made for a.box"));
        Assert.False(Says(bed.Window.Facts!, "Box"));

        // The same file again keeps its preview; another file gets its own.
        bed.Window.Select(0);
        Assert.Equal(1, factory.Made);
        bed.Window.Select(1);
        Assert.Equal(2, factory.Made);
        Assert.True(Says(bed.Window.Facts!, "Made for b.box"));

        // A part selected in the tree is asked of the preview; one it cannot show leaves the whole
        // file, and selecting the file shows the whole file again.
        Assert.Equal("whole", ((NamePreview)bed.Window.Preview!).Shown);

        // b.box's Box, a mesh.
        bed.Window.SelectPart(1, 0);
        Assert.Equal("part Box", ((NamePreview)bed.Window.Preview!).Shown);
        Assert.True(Says(bed.Window.Detail!, "A view of Box"), "its view in its details");

        // Its Wood, a texture this preview cannot show.
        bed.Window.SelectPart(1, 1);
        Assert.Equal("whole", ((NamePreview)bed.Window.Preview!).Shown);
        bed.Window.SelectPart(1, 0);
        bed.Window.Select(1);
        Assert.Equal("whole", ((NamePreview)bed.Window.Preview!).Shown);
        Assert.Equal(2, factory.Made);

        // A preview's read coming back shows its facts again.
        ((NamePreview)bed.Window.Preview!).Arrive("Read at last");
        Assert.True(Says(bed.Window.Facts!, "Read at last"));

        // Import stops the preview first: the import may change what the importer read, which a
        // preview may be reading.
        int before = s_previewStops;
        Assert.True(bed.Window.Import());
        Assert.Equal(before + 1, s_previewStops);
        Assert.Equal(before + 1, s_stopsWhenImported);
        Assert.Null(bed.Window.Preview);
        Assert.True(session.Closed);
    }

    /// While a file's importer reads it, its preview waits (its name says so), and is made when
    /// the read arrives.
    [Fact]
    public void WhileAFilesImporterReadsItItsPreviewWaitsAndIsMadeWhenTheReadArrives()
    {
        using Bed bed = new Bed("scratch_import_window_preview_waits");
        NamePreviewFactory factory = new NamePreviewFactory();
        bed.Context.ImportPreviews.Register(factory);

        AssetImport.Session session = bed.Open("/somewhere/a.box", "/somewhere/b.box");
        Assert.Equal(1, factory.Made);

        // b.box as a heavy importer's file, still being read: selected, it waits.
        session.Files[1].State = AssetImport.FileState.Reading;
        bed.Window.Select(1);
        Assert.Equal(1, factory.Made);
        Assert.Null(bed.Window.Preview);
        Assert.True(Says(bed.Window.PreviewView!, "Reading b.box..."));

        // The read arrives: the preview is made, with it.
        session.Files[1].State = AssetImport.FileState.Ready;
        session.OnChanged!(1);
        Assert.Equal(2, factory.Made);
        Assert.NotNull(bed.Window.Preview);
        bed.Window.Close();
    }

    /// A preview that renders gets the editor's frame from the window while the window is open,
    /// and one that does not is passed nothing.
    [Fact]
    public void APreviewThatRendersIsGivenTheEditorsFrameWhileTheWindowIsOpen()
    {
        using Bed bed = new Bed("scratch_import_window_frames");
        bed.Context.ImportPreviews.Register(new FramedPreviewFactory());
        _ = bed.Open("/somewhere/a.box");

        FramedPreview? framed = bed.Window.Preview as FramedPreview;
        Assert.NotNull(framed);

        FrameContext frame = default;
        bed.Window.OnUpdate(null!, 1.0f / 60.0f);
        bed.Window.OnRenderWindow(null!, ref frame);
        Assert.Equal(1, framed.Updates);
        Assert.Equal(1, framed.Renders);
        bed.Window.Close();
        Assert.Null(bed.Window.Preview);
        bed.Window.OnUpdate(null!, 1.0f / 60.0f);
        bed.Window.OnRenderWindow(null!, ref frame);
    }

    /// "Apply to all" and the importer's label, in this import: gives the chosen file's settings to the drop's other
    /// files of its importer.
    [Fact]
    public void ApplyToAllInThisImportGivesTheChosenFilesSettingsToTheOtherFilesOfItsImporter()
    {
        using Bed bed = new Bed("scratch_import_window_share");
        AssetImport.Session session = bed.Open("/somewhere/a.cfg", "/somewhere/b.cfg",
            "/somewhere/c.box");

        // Another config in the drop: the button offers the settings to it.
        List<Button> buttons = [];
        Collect(bed.Window.Detail!, buttons);

        int offered = 0;
        foreach (Button button in buttons)
        {
            if (button.Text == "Apply to all Config in this import")
            {
                offered++;
            }
        }

        Assert.Equal(1, offered);
        ((ToggledOptions)session.Files[0].Options!).Flip = false;
        Assert.Equal(1, bed.Window.ShareSettings(0));
        Assert.False(((ToggledOptions)session.Files[1].Options!).Flip);

        // The box has no other of its kind: no button.
        bed.Window.Select(2);
        buttons.Clear();
        Collect(bed.Window.Detail!, buttons);
        foreach (Button button in buttons)
        {
            Assert.False(button.Text.StartsWith("Apply to all", StringComparison.Ordinal));
        }

        bed.Window.Close();
    }

    [Fact]
    public void AFailedFilesBoxIsOffItsStateAndDetailSayingSo()
    {
        using Bed bed = new Bed("scratch_import_window_failed");
        AssetImport.Session session = bed.Open("/somewhere/a.box", "/somewhere/b.box");
        Assert.True(((CheckBox)FileRow(bed.Window, 1).GetChildAt(0)!).Enabled);

        // As AssetImport leaves a read that failed: failed, left out.
        session.Files[1].State = AssetImport.FileState.Failed;
        session.Files[1].Kept = false;
        session.OnChanged!(1);

        CheckBox failed = (CheckBox)FileRow(bed.Window, 1).GetChildAt(0)!;
        Assert.False(failed.Enabled, "a failed file cannot be kept");
        Assert.False(failed.Checked);
        Assert.True(((CheckBox)FileRow(bed.Window, 0).GetChildAt(0)!).Enabled);
        Assert.True(Says(FileRow(bed.Window, 1), "Failed"));
        Assert.True(bed.Window.ImportButton!.Enabled);
        Assert.Equal("1 of 2 files into Content.", bed.Window.Why);
        bed.Window.Select(1);
        Assert.True(Says(bed.Window.Detail!, "It could not be read; the Console says why."));
        Assert.Equal(0, Count<CheckBox>(bed.Window.Detail!));
    }

    [Fact]
    public void TheGroupFieldPicksAnotherGroupTheImportGoesThere()
    {
        using Bed bed = new Bed("scratch_import_window_group");
        AssetImport.Session session = bed.Open("/somewhere/crate.box");

        Button field = bed.Window.GroupField!;
        Assert.Equal("Content", field.Text);
        Assert.True(field.HandleActivate());
        Assert.True(bed.Groups.IsOpen, "the group picker");
        bed.Layout();
        Assert.Equal("Content", bed.Groups.LitKey);
        bed.Groups.SetQuery("models");
        bed.Groups.PickLit();
        Assert.False(bed.Groups.IsOpen);
        Assert.Equal("Content/Models", session.GroupKey);
        Assert.Equal("Models", field.Text);
        Assert.Equal("Into Models.", bed.Window.Why);
        Assert.True(bed.Window.ImportButton!.HandleActivate(), "Import by its button");
        Assert.False(bed.Window.IsOpen);
        Assert.NotNull(bed.Models.GetInstance("Box"));
        Assert.Null(bed.Top.GetInstance("Box"));
    }

    [Fact]
    public void ChoosingAnotherImporterDescribesTheFileAgain()
    {
        using Bed bed = new Bed("scratch_import_window_importer");
        AssetImport.Session session = bed.Open("/somewhere/set.kit");

        // Opened first: the meshes' item under the file.
        bed.Window.SetKindOpen(ImportResourceKind.Mesh, true);
        Assert.Equal(3, Count<CheckBox>(bed.Window.Files!));

        List<ComboBox> combos = [];
        Collect(bed.Window.Detail!, combos);
        Assert.Single(combos);
        Assert.Equal(2, combos[0].ItemCount);
        Assert.Equal("Kit", combos[0].SelectedText);
        Assert.True(Says(bed.Window.Detail!, "Import as"));
        combos[0].SelectByUser(1);
        Assert.Equal(1, session.Files[0].ImporterIndex);
        Assert.Equal(3, session.Files[0].Plan.Entries.Count);

        // The detail made again, not under the combo's own event.
        bed.Drain();
        Assert.Equal(5, Count<CheckBox>(bed.Window.Files!));
        Assert.True(Says(bed.Window.Files!, "2 of 2"));
        Assert.True(Says(bed.Window.Files!, "1 of 1"), "the material");
        Assert.True(Says(bed.Window.Facts!, "Parts"), "the facts follow the importer");
        bed.Window.SetKindOpen(ImportResourceKind.Material, true);
        Assert.Equal(6, Count<CheckBox>(bed.Window.Files!));

        combos.Clear();
        Collect(bed.Window.Detail!, combos);
        Assert.Single(combos);
        Assert.Equal("Parts", combos[0].SelectedText);
        Assert.True(bed.Window.Import());
        Assert.NotNull(bed.Top.GetInstance("Parts"));
        Assert.Null(bed.Top.GetInstance("Kit"));
    }

    [Fact]
    public void AKindsBoxKeepsOrLeavesAllOfItMixedWhenItsEntriesAre()
    {
        using Bed bed = new Bed("scratch_import_window_kinds");
        AssetImport.Session session = bed.Open("/somewhere/crate.box");
        List<ImportPlanEntry> entries = session.Files[0].Plan.Entries;

        // Opened by their toggles in the tree: [file][Meshes][Box][Textures][Wood][Rust], in the
        // kinds' order.
        List<Button> toggles = [];
        RowsOf(bed.Window, "import-kind-toggle", toggles);
        Assert.Equal(2, toggles.Count);
        Assert.Equal("Meshes", toggles[0].Text);
        Assert.Equal("Textures", toggles[1].Text);
        Assert.True(toggles[1].HandleActivate());
        Assert.False(bed.Window.IsKindOpen(ImportResourceKind.Texture));
        bed.Drain();
        Assert.True(bed.Window.IsKindOpen(ImportResourceKind.Texture));
        bed.Window.SetKindOpen(ImportResourceKind.Mesh, true);

        List<CheckBox> boxes = [];
        Collect(bed.Window.Files!, boxes);
        Assert.Equal(6, boxes.Count);
        Assert.True(Says(bed.Window.Files!, "2 of 2"));
        Assert.True(boxes[3].Checked);
        Assert.False(boxes[3].Indeterminate);

        // The textures' box leaves both, not the mesh.
        Assert.True(boxes[3].HandleActivate());
        Assert.True(entries[0].Enabled);
        Assert.False(entries[1].Enabled);
        Assert.False(entries[2].Enabled);
        bed.Drain();

        boxes.Clear();
        Collect(bed.Window.Files!, boxes);
        Assert.False(boxes[3].Checked);
        Assert.False(boxes[4].Checked);
        Assert.False(boxes[5].Checked);
        Assert.True(Says(bed.Window.Files!, "0 of 2"));

        // One kept again: the kind's box mixed; pressed, it keeps all.
        Assert.True(boxes[4].HandleActivate());
        Assert.True(entries[1].Enabled);
        Assert.False(entries[2].Enabled);
        bed.Drain();

        boxes.Clear();
        Collect(bed.Window.Files!, boxes);
        Assert.True(boxes[3].Indeterminate);
        Assert.True(boxes[3].HandleActivate());
        Assert.True(entries[1].Enabled);
        Assert.True(entries[2].Enabled);
    }

    [Fact]
    public void APartsNameIsEditedInItsDetailsAndImportedSoCancelImportsNothing()
    {
        using Bed bed = new Bed("scratch_import_window_rename");
        AssetImport.Session session = bed.Open("/somewhere/crate.box");
        bed.Window.SetKindOpen(ImportResourceKind.Mesh, true);

        // Its name in the tree, pressed: its details.
        List<Button> names = [];
        RowsOf(bed.Window, "import-part-name", names);
        Assert.Single(names);
        Assert.Equal("Box", names[0].Text);
        Assert.True(names[0].HandleActivate());
        bed.Drain();
        Assert.Equal(0, bed.Window.SelectedPart);
        Assert.True(Says(bed.Window.Detail!, "Mesh"));

        List<TextField> fields = [];
        Collect(bed.Window.Detail!, fields);
        Assert.Single(fields);
        Assert.Equal("Box", fields[0].Text);
        Assert.Equal("Box", fields[0].Placeholder);
        bed.Type(fields[0], "Hull");
        Assert.Equal("Hull", session.Files[0].Plan.Entries[0].TargetName);
        Assert.Equal("Wood", session.Files[0].Plan.Entries[1].TargetName);

        // Shown again: the file's own name beside the new one, and the tree's row renamed.
        bed.Window.SelectPart(0, 0);
        Assert.True(Says(bed.Window.Detail!, "In the file it is Box."));
        names.Clear();
        RowsOf(bed.Window, "import-part-name", names);
        Assert.Equal("Hull", names[0].Text);
        Assert.True(bed.Window.ImportButton!.HandleActivate());
        Assert.False(bed.Window.IsOpen);
        Assert.NotNull(bed.Top.GetInstance("Hull"));
        Assert.Null(bed.Top.GetInstance("Box"));

        // Cancel closes, importing nothing.
        AssetImport.Session again = bed.Open("/somewhere/other.kit");
        Assert.True(((Button)bed.Window.Window!.FindElement("import-cancel")!).HandleActivate());
        Assert.False(bed.Window.IsOpen);
        Assert.True(again.Closed);
        Assert.Null(bed.Top.GetInstance("Kit"));
    }

    /// A file's settings, as its importer's options declare them, in the inspector's property
    /// grid, written through to the options, its preview made with them and told of the change; a
    /// file whose importer declares none shows none.
    [Fact]
    public void TheSettingsShowInTheInspectorsGridAndWriteThroughToTheOptions()
    {
        using Bed bed = new Bed("scratch_import_window_options");
        bed.Context.ImportPreviews.Register(new NamePreviewFactory());

        AssetImport.Session session = bed.Open("/somewhere/game.cfg", "/somewhere/crate.box");
        List<PropertyGrid> grids = [];
        Collect(bed.Window.Detail!, grids);
        Assert.Single(grids);

        List<PropertyInfo> rows = [];
        grids[0].Source!.GetProperties(string.Empty, rows);
        Assert.Single(rows);
        Assert.Equal("Flip", rows[0].DisplayName);
        Assert.Equal("Flips it", rows[0].Description);

        NamePreview? preview = bed.Window.Preview as NamePreview;
        Assert.NotNull(preview);
        Assert.Same(session.Files[0].Options, preview.Options);
        Assert.Equal(0, preview.SettingsChanged);
        grids[0].Source!.CommitEdit("Flip", new PropertyWrite(new Variant(false)));
        Assert.False(((ToggledOptions)session.Files[0].Options!).Flip, "written through");
        Assert.Equal(1, preview.SettingsChanged);

        ToggledImporter? toggled = session.Files[0].Importer as ToggledImporter;
        Assert.NotNull(toggled);
        Assert.Single(toggled.Changed);
        Assert.Equal("Flip", toggled.Changed[0]);
        Assert.True(Says(bed.Window.Detail!, "It makes one asset, named after the file."));

        // The box's importer declares none: no grid.
        bed.Window.Select(1);
        grids.Clear();
        Collect(bed.Window.Detail!, grids);
        Assert.Empty(grids);
        bed.Window.Select(0);
        grids.Clear();
        Collect(bed.Window.Detail!, grids);
        Assert.Single(grids);
        bed.Window.Close();
    }

    /// A setting that changes what the file makes changes the tree under it.
    [Fact]
    public void ASettingThatChangesWhatTheFileMakesChangesTheTreeUnderIt()
    {
        using Bed bed = new Bed("scratch_import_window_setting_tree");
        AssetImport.Session session = bed.Open("/somewhere/a.crate");
        Assert.Equal(1, Count<CheckBox>(bed.Window.Files!));

        ((CrateOptions)session.Files[0].Options!).Hollow = true;
        bed.Window.SettingChanged(0, "Hollow");

        // A frame: the window's deferred work runs.
        bed.Drain();
        Assert.Equal(2, session.Files[0].Plan.Entries.Count);
        Assert.Equal(3, Count<CheckBox>(bed.Window.Files!));
        Assert.True(Says(bed.Window.Files!, "1 of 1"));

        ((CrateOptions)session.Files[0].Options!).Hollow = false;
        bed.Window.SettingChanged(0, "Hollow");
        bed.Drain();
        Assert.Equal(1, Count<CheckBox>(bed.Window.Files!));
        bed.Window.Close();
    }

    /// A kind row is its importer's setting for the kind: unticked it leaves them all out and
    /// stays, ticked they come back; that setting is not shown twice. A kind with no setting: its
    /// box keeps or leaves the parts, nothing else.
    [Fact]
    public void AKindRowIsItsImportersSettingForTheKindUntickedItLeavesThemOutAndStays()
    {
        using Bed bed = new Bed("scratch_import_window_kind_setting");
        AssetImport.Session session = bed.Open("/somewhere/a.shelf");
        ShelfOptions? options = session.Files[0].Options as ShelfOptions;
        Assert.NotNull(options);
        Assert.True(Says(bed.Window.Files!, "2 of 2"));
        Assert.False(Says(bed.Window.Detail!, "Books"), "the Textures row is that setting");

        bed.Window.SetKindKept(0, ImportResourceKind.Texture, false);
        bed.Drain();
        Assert.False(options.Books);
        Assert.Single(session.Files[0].Plan.Entries);
        Assert.True(Says(bed.Window.Files!, "Left out"), "the row stays, to tick them back");
        Assert.Equal(3, Count<CheckBox>(bed.Window.Files!));

        bed.Window.SetKindKept(0, ImportResourceKind.Texture, true);
        bed.Drain();
        Assert.True(options.Books);
        Assert.Equal(3, session.Files[0].Plan.Entries.Count);
        Assert.True(Says(bed.Window.Files!, "2 of 2"));

        bed.Window.SetKindKept(0, ImportResourceKind.Mesh, false);
        bed.Drain();
        Assert.True(options.Books);
        Assert.False(session.Files[0].Plan.Entries[0].Enabled);
        Assert.True(Says(bed.Window.Files!, "0 of 1"));

        // The settings carry the plan as the review stands, for a preview that draws it so.
        ImportPlanEntry? board = options.Selection.Find(ImportResourceKind.Mesh, "Board");
        Assert.NotNull(board);
        Assert.False(board.Enabled);
        bed.Window.Close();
    }

    /// A part's own settings in its details, given to every part of its kind by one button; a file
    /// setting that is only their default is not shown.
    [Fact]
    public void APartsOwnSettingsShowInItsDetailsOneButtonGivesThemToItsKind()
    {
        using Bed bed = new Bed("scratch_import_window_part_settings");
        AssetImport.Session session = bed.Open("/somewhere/a.shelf");

        List<PropertyGrid> grids = [];
        Collect(bed.Window.Detail!, grids);
        Assert.Single(grids);

        List<PropertyInfo> rows = [];
        grids[0].Source!.GetProperties(string.Empty, rows);

        bool listed = false;
        foreach (PropertyInfo row in rows)
        {
            if (row.DisplayName == "Glossy by default")
            {
                listed = true;
                Assert.False(row.Visible, "each book's own, shown on the books");
            }
        }

        Assert.True(listed);
        Assert.False(Says(bed.Window.Detail!, "Glossy by default"));

        // Atlas, a texture.
        bed.Window.SelectPart(0, 1);
        grids.Clear();
        Collect(bed.Window.Detail!, grids);
        Assert.Single(grids);
        Assert.True(Says(bed.Window.Detail!, "Its own settings"));

        List<Button> buttons = [];
        Collect(bed.Window.Detail!, buttons);

        int offered = 0;
        foreach (Button button in buttons)
        {
            if (button.Text == "Apply to all Textures in this file")
            {
                offered++;
            }
        }

        Assert.Equal(1, offered);

        BookSettings? atlas = session.Files[0].Plan.Entries[1].Settings as BookSettings;
        Assert.True(atlas != null, "made when shown, kept by the plan for the import");
        Assert.False(atlas.Glossy, "the file's default");
        Assert.Null(session.Files[0].Plan.Entries[2].Settings);
        atlas.Glossy = true;
        Assert.Equal(1, bed.Window.SharePartSettings(0, 1));

        BookSettings? other = session.Files[0].Plan.Entries[2].Settings as BookSettings;
        Assert.NotNull(other);
        Assert.True(other.Glossy);
        Assert.Null(session.Files[0].Plan.Entries[0].Settings);

        // The board, a mesh: none of its own.
        bed.Window.SelectPart(0, 0);
        grids.Clear();
        Collect(bed.Window.Detail!, grids);
        Assert.Empty(grids);
        Assert.False(Says(bed.Window.Detail!, "Its own settings"));
        bed.Window.Close();
    }

    [Fact]
    public void TheEditorsImportIsAtOnceWhenNothingNeedsReviewElseInTheWindow()
    {
        using Bed bed = new Bed("scratch_import_window_run");
        bed.Run("/somewhere/player.as");
        Assert.NotNull(bed.Top.GetInstance("Player"));
        Assert.Equal(0, bed.Asked);
        Assert.False(bed.Window.IsOpen);

        bed.Run("/somewhere/crate.box");
        Assert.Equal(1, bed.Asked);
        Assert.True(bed.Window.IsOpen);

        AssetImport.Session? first = bed.Window.Session;
        Assert.NotNull(first);
        Assert.Equal("crate.box", first.Files[0].Name);
        Assert.Null(bed.Top.GetInstance("Box"));

        bed.Run("/somewhere/set.kit");
        Assert.Equal("An import is open already: finish it first.", bed.LastSaid);
        Assert.Same(first, bed.Window.Session);
        Assert.True(bed.Window.Import());
        Assert.NotNull(bed.Top.GetInstance("Box"));
        Assert.Null(bed.Top.GetInstance("Kit"));

        // Nothing anything takes: no import, no window.
        bed.Run("/somewhere/notes.txt");
        Assert.Equal("Nothing imports notes.txt.", bed.LastSaid);
        Assert.False(bed.Window.IsOpen);
    }

    private static int Count<T>(Node node)
        where T : Node
    {
        int count = (node is T) ? 1 : 0;
        for (int i = 0; i < node.ChildCount; i++)
        {
            count += Count<T>(node.GetChildAt(i)!);
        }

        return count;
    }

    /// Every T under `node`, in tree order.
    private static void Collect<T>(Node node, List<T> outFound)
        where T : Node
    {
        if (node is T found)
        {
            outFound.Add(found);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Collect(node.GetChildAt(i)!, outFound);
        }
    }

    /// Whether a label under `node` says `text`.
    private static bool Says(Node node, string text)
    {
        List<Label> labels = [];
        Collect(node, labels);
        foreach (Label label in labels)
        {
            if (label.Text == text)
            {
                return true;
            }
        }

        return false;
    }

    /// The files' row `index` (the group heads skipped): its box, its icon, its name, its size or
    /// state.
    private static Node FileRow(ImportWindow window, int index)
    {
        int seen = 0;
        for (int i = 0; i < window.Files!.ChildCount; i++)
        {
            if ((window.Files.GetChildAt(i) is not UIWidget row)
                || !row.HasClass("import-file"))
            {
                continue;
            }

            if (seen == index)
            {
                return row;
            }

            seen++;
        }

        Assert.Fail("no such row");
        return null!;
    }

    /// The name's button on a file's row.
    private static Button NameOf(Node row) => (Button)row.GetChildAt(2)!;

    /// The rows under the files with `cssClass` (a kind's toggle, a part's name), in tree order.
    private static void RowsOf<T>(ImportWindow window, string cssClass, List<T> outFound)
        where T : UIWidget
    {
        List<T> all = [];
        Collect(window.Files!, all);
        foreach (T found in all)
        {
            if (found.HasClass(cssClass))
            {
                outFound.Add(found);
            }
        }
    }

    /// Takes ".box": would make a mesh and two textures, each kept or not and named as chosen.
    private sealed class BoxImporter : IFileImporter
    {
        public string Label => "Box";

        public bool Accepts(string ext) => ext == "box";

        public string ListedTypeName(string sourcePath) =>
            "Diligent.Editor.App.Tests.ImportPreviewThing";

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Box", "Box"));
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Texture, "Wood", "Wood"));
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Texture, "Rust", "Rust"));
        }

        /// A texture tells its size; the rest say nothing.
        public void DescribePart(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlanEntry part, List<ImportPartFact> outFacts)
        {
            if (part.Kind == ImportResourceKind.Texture)
            {
                outFacts.Add(new ImportPartFact("Size", string.Create(
                    CultureInfo.InvariantCulture, $"{part.SourceName} is 64 × 64")));
            }
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            s_stopsWhenImported = s_previewStops;
            Instance? primary = null;
            foreach (ImportPlanEntry entry in options!.Selection.Entries)
            {
                if (!entry.Enabled)
                {
                    continue;
                }

                Instance? made = group.CreateInstance(
                    options.SelectionName(entry.Kind, entry.SourceName), "Tests.WindowThing");
                primary ??= made;
            }

            return (primary != null)
                ? primary
                : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// Takes ".kit": as Kit one mesh, as Parts two meshes and a material.
    private sealed class KitImporter : IFileImporter
    {
        private readonly string m_label;

        internal KitImporter(string label) => m_label = label;

        public string Label => m_label;

        public bool Accepts(string ext) => ext == "kit";

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            if (m_label == "Kit")
            {
                outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Kit", "Kit"));
                return;
            }

            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Left", "Left"));
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Right", "Right"));
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Material, "Paint", "Paint"));
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? made = group.CreateInstance(m_label, "Tests.WindowThing");
            return (made != null) ? made : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// No options and nothing to review: one instance of its name, imported at once.
    private sealed class ScriptImporter : IFileImporter
    {
        public string Label => "Script";

        public bool Accepts(string ext) => ext == "as";

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? made = group.CreateInstance("Player", "Tests.WindowThing");
            return (made != null) ? made : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// A preview naming its file.
    ///
    /// Its view is a node, which the GUI tree owns once the window adopts it: the Beef counted a
    /// reference for it and released it here, so nothing of the preview's owns it now.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Design", "CA1001",
        Justification = "The GUI tree owns the view this holds; see the type's comment.")]
    private class NamePreview : IImportPreview, IImportPartPreview
    {
        private readonly Label m_view = new Label();
        private readonly List<string> m_facts = [];
        private System.Action? m_onChanged;

        internal NamePreview(string path) =>
            m_facts.Add(string.Create(CultureInfo.InvariantCulture,
                $"Made for {ImportPaths.FileNameOf(path)}"));

        /// What it was last asked to show: "whole", or "part " and the name; it shows a mesh alone
        /// and nothing else.
        internal string Shown { get; private set; } = string.Empty;

        /// The file's settings it was made with (borrowed), and how often it was told they
        /// changed.
        internal ImportOptions? Options { get; set; }

        internal int SettingsChanged { get; private set; }

        public Node View => m_view;

        public IReadOnlyList<string> Facts => m_facts;

        public bool ShowPart(ImportPlanEntry part)
        {
            Shown = string.Create(CultureInfo.InvariantCulture, $"part {part.SourceName}");
            return part.Kind == ImportResourceKind.Mesh;
        }

        public void ShowWhole() => Shown = "whole";

        /// A mesh has a view of its own for its details.
        public Node? PartView(ImportPlanEntry part)
        {
            if (part.Kind != ImportResourceKind.Mesh)
            {
                return null;
            }

            return new Label
            {
                Text = string.Create(CultureInfo.InvariantCulture,
                    $"A view of {part.SourceName}"),
            };
        }

        public void SetOnChanged(System.Action? onChanged) => m_onChanged = onChanged;

        public void OnSettingsChanged() => SettingsChanged++;

        public void StopReading() => s_previewStops++;

        /// As a read coming back does: a new fact, and the window told.
        internal void Arrive(string fact)
        {
            m_facts.Add(fact);
            m_onChanged?.Invoke();
        }
    }

    /// A preview that renders, counting the frames it is given.
    private sealed class FramedPreview : NamePreview, IImportPreviewFrames
    {
        internal FramedPreview(string path)
            : base(path)
        {
        }

        internal int Updates { get; private set; }

        internal int Renders { get; private set; }

        public void OnUpdate(IApplicationHost host, float dt) => Updates++;

        public void OnRenderWindow(IApplicationHost host, ref FrameContext frame) => Renders++;
    }

    /// Previews the box files' type with FramedPreviews.
    private sealed class FramedPreviewFactory : IImportPreviewFactory
    {
        public Type AssetType => typeof(ImportPreviewThing);

        public IImportPreview? Create(ImportPreviewSource file, TaskPool tasks) =>
            new FramedPreview(file.Path);
    }

    /// Previews the box files' type, counting how many it has made.
    private sealed class NamePreviewFactory : IImportPreviewFactory
    {
        internal int Made { get; private set; }

        public Type AssetType => typeof(ImportPreviewThing);

        public IImportPreview? Create(ImportPreviewSource file, TaskPool tasks)
        {
            Made++;
            return new NamePreview(file.Path)
            {
                Options = file.Options,
            };
        }
    }

    /// One setting, declared as a real importer's are.
    internal sealed class ToggledOptions : ImportOptions
    {
        [DisplayName("Flip")]
        [Description("Flips it")]
        public bool Flip = true;
    }

    /// Takes ".cfg": options with toggles, no plan.
    private sealed class ToggledImporter : IFileImporter
    {
        /// The settings changed, by name, as the window passes each on.
        internal List<string> Changed { get; } = [];

        public string Label => "Config";

        public bool Accepts(string ext) => ext == "cfg";

        public string ListedTypeName(string sourcePath) =>
            "Diligent.Editor.App.Tests.ImportPreviewThing";

        public ImportOptions? CreateOptions() => new ToggledOptions();

        public void SettingChanged(ImportOptions options, FieldAccessor setting) =>
            Changed.Add(setting.Name);

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? made = group.CreateInstance("Config", "Tests.WindowThing");
            return (made != null) ? made : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// A hollow crate is lined: its plan has the lining's texture as well.
    internal sealed class CrateOptions : ImportOptions
    {
        [DisplayName("Hollow")]
        [Description("Lined inside")]
        public bool Hollow;
    }

    /// Takes ".crate": one asset, and a lining's texture while it is hollow (a plan that follows a
    /// setting).
    private sealed class CrateImporter : IFileImporter
    {
        public string Label => "Crate";

        public bool Accepts(string ext) => ext == "crate";

        public ImportOptions? CreateOptions() => new CrateOptions();

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Asset, "Crate", "Crate"));
            if ((options is CrateOptions crate) && crate.Hollow)
            {
                outPlan.Add(new ImportPlanEntry(ImportResourceKind.Texture, "Lining",
                    "Lining"));
            }
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared,
            List<DeferredImportWrite>? deferredWrites) =>
            Result<Instance>.Fail(ErrorCode.NotSupported);
    }

    /// A shelf's options: whether its books (textures) come in, a setting that leaves a whole kind
    /// out, and the default each book's own Glossy starts from.
    internal sealed class ShelfOptions : ImportOptions
    {
        [DisplayName("Books")]
        public bool Books = true;

        [DisplayName("Glossy by default")]
        public bool GlossyDefault = false;
    }

    /// A book's own settings in the import.
    internal sealed class BookSettings
    {
        [DisplayName("Glossy")]
        public bool Glossy;
    }

    /// Takes ".shelf": a board (a mesh) and, while Books is on, two books (textures).
    private sealed class ShelfImporter : IFileImporter
    {
        public string Label => "Shelf";

        public bool Accepts(string ext) => ext == "shelf";

        public ImportOptions? CreateOptions() => new ShelfOptions();

        public string KindSetting(ImportResourceKind kind) =>
            (kind == ImportResourceKind.Texture) ? "Books" : string.Empty;

        public object? PartSettings(string sourcePath, ImportOptions? options,
            ImportPlanEntry part, Group? group)
        {
            if (part.Kind != ImportResourceKind.Texture)
            {
                return null;
            }

            return new BookSettings
            {
                Glossy = (options is ShelfOptions shelf) && shelf.GlossyDefault,
            };
        }

        public bool SettingIsPerPart(string setting) => setting == "GlossyDefault";

        public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
            ImportPlan outPlan)
        {
            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Mesh, "Board", "Board"));
            if ((options is not ShelfOptions shelf) || shelf.Books)
            {
                outPlan.Add(new ImportPlanEntry(ImportResourceKind.Texture, "Atlas", "Atlas"));
                outPlan.Add(new ImportPlanEntry(ImportResourceKind.Texture, "Index", "Index"));
            }
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
        {
            Instance? made = group.CreateInstance("Shelf", "Tests.WindowThing");
            return (made != null) ? made : Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }
    }

    /// A scratch project (Content, Models) open in an editor context, its importers registered;
    /// the window over its markup in a root of 1000 by 700, its group field opening the picker
    /// over its own markup. The notices in Said.
    private sealed class Bed : IDisposable
    {
        private readonly string m_dir;

        internal Bed(string dir)
        {
            m_dir = dir;
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            Assert.True(EditorProject.Create(m_dir, "Window").IsOk);

            EditorProject? project = EditorProject.Open(m_dir);
            Assert.NotNull(project);
            Project = project;
            Top = Project.SourceDb.RootGroup;
            Models = Top.CreateGroup("Models")!;
            Assert.NotNull(Models);
            Context.SetProject(Project);
            Context.OnNotice = (kind, message) => Said.Add(message);

            ImporterRegistry importers = Context.Importers;
            importers.Register(new BoxImporter());
            importers.Register(new KitImporter("Kit"));
            importers.Register(new KitImporter("Parts"));
            importers.Register(new ScriptImporter());
            importers.Register(new ToggledImporter());
            importers.Register(new CrateImporter());
            importers.Register(new ShelfImporter());

            Import = new AssetImport(new AssetImportServices { Context = Context });
            Root = GuiFixtures.NewScene(1000.0f, 700.0f);
            Groups = new Picker(MarkupFixtures.LoadMarkup(Picker.MarkupPath));
            Assert.NotNull(Groups.Content);
            Window = new ImportWindow(Import, Groups,
                MarkupFixtures.LoadMarkup(ImportWindow.MarkupPath))
            {
                Previews = Context.ImportPreviews,
                Tasks = Context.Tasks,
            };

            Assert.NotNull(Window.Window);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal AssetImport Import { get; }

        internal SceneRoot Root { get; }

        internal Picker Groups { get; }

        internal ImportWindow Window { get; }

        internal Group Top { get; }

        internal Group Models { get; }

        internal List<string> Said { get; } = [];

        /// How often Run asked for the window.
        internal int Asked { get; private set; }

        internal string LastSaid => (Said.Count == 0) ? string.Empty : Said[^1];

        /// An import of `paths` into the top, open in the window and laid out.
        internal AssetImport.Session Open(params string[] paths)
        {
            AssetImport.Session? session = Import.Begin(paths, Top);
            Assert.NotNull(session);
            Assert.True(Window.Open(Root, session));
            Layout();
            return session;
        }

        /// The editor's one import of `paths` into the top, over the bed's window.
        internal void Run(params string[] paths)
        {
            ImportWindow.Run(Import, Context, paths, Top, Root, () =>
            {
                Asked++;
                return Window;
            });

            Layout();
        }

        /// Twice: a popup is sized by what it holds, then what it holds is placed in it.
        internal void Layout()
        {
            Root.UpdateLayout();
            Root.UpdateLayout();
        }

        /// What the window asked to do after the event (a rebuild), done.
        internal void Drain()
        {
            Root.MutationQueue!.Drain();
            Layout();
        }

        /// As the user types into `field`: over what is there.
        internal void Type(TextField field, string text)
        {
            field.RequestFocus();
            field.SelectAll();
            _ = Root.EventDispatcher.InjectText(text);
        }

        public void Dispose()
        {
            // The window (closed, its session let go) while the root and the picker are there; the
            // context before the project it borrows.
            Window.Detach();
            Groups.Detach();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
        }
    }
}
