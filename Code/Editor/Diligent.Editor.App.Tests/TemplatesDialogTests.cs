using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The export templates dialog over its markup (Data/Editor/Templates.xml) and a scratch
/// templates root: it lists what the root holds and the host build, shows the selected one's
/// details (its engine version, warned when not this editor's), installs a bundle from a folder,
/// and removes one after asking (from its button or Delete on the list), never the host build.
/// Then a row built for another engine warned of and one built for this editor not, an empty
/// detail left out, and Remove's question over the host build never asked.
public class TemplatesDialogTests
{
    /// The root's templates and the host build are listed; the selected one's details show, a
    /// template built for another engine says so, and the host build is never removable.
    [Fact]
    public void ListsTheRootsTemplatesAndTheHostBuildTheSelectedOnesDetails()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        Assert.Equal(3, dialog.TemplateCount);
        Assert.NotNull(dialog.Selected);

        int linuxIndex = Fixture.IndexOf(dialog, "t-linux");
        Assert.True(linuxIndex >= 0);
        dialog.Select(linuxIndex);
        Assert.Equal("Linux64", dialog.DetailText("Platform"));
        Assert.Equal(EngineVersion.Version, dialog.DetailText("Engine"));
        Assert.Equal("libwgpu_native.so", dialog.DetailText("Runtime files"));
        Assert.Equal("for the test", dialog.DetailText("Notes"));
        Assert.True(dialog.RemoveButton!.Enabled);
        Assert.True(dialog.RevealButton!.HandleActivate());
        Assert.Single(f.Revealed);
        Assert.EndsWith("t-linux", f.Revealed[0], StringComparison.Ordinal);

        // Built for another engine: it says so, and that an export still runs.
        dialog.Select(Fixture.IndexOf(dialog, "t-old"));
        Assert.StartsWith("0.0.1 (this editor is", dialog.DetailText("Engine"),
            StringComparison.Ordinal);

        // The host build is this editor's own: never removable.
        dialog.Select(Fixture.HostIndex(dialog));
        Assert.True(dialog.Selected!.IsHost);
        Assert.False(dialog.RemoveButton.Enabled);
        dialog.RemoveSelected(true);
        Assert.Equal(3, dialog.TemplateCount);
    }

    /// Install copies the picked folder's bundle in, lists and selects it; a cancelled pick does
    /// nothing; Remove asks first, from its button or Delete on the list, and its Remove deletes
    /// the folder and the row.
    [Fact]
    public void InstallsABundleFromAFolderAndRemovesOneTheListFollowing()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        Assert.Equal(3, dialog.TemplateCount);

        // Install: the picked folder's bundle is copied into the root, listed and selected.
        WriteBundle(f.Source, "t-new", "New Linux", EngineVersion.Version);
        f.Picked = f.Source;
        dialog.InstallFromFolder();
        Assert.Equal(4, dialog.TemplateCount);
        Assert.NotNull(dialog.Selected);
        Assert.Equal("t-new", dialog.Selected.Id);
        Assert.True(FileSystem.DirectoryExists(CorePath.Join(f.Root, "t-new")));

        // A cancelled pick does nothing.
        f.Picked = string.Empty;
        dialog.InstallFromFolder();
        Assert.Equal(4, dialog.TemplateCount);

        // Remove asks first; Cancel keeps it.
        Assert.True(dialog.RemoveButton!.HandleActivate());
        MessageBox? question = PagesBed.FindBox(f.Ui);
        Assert.NotNull(question);

        // Escape: its cancel.
        question.RequestClose();
        Assert.Equal(4, dialog.TemplateCount);
        Assert.True(FileSystem.DirectoryExists(CorePath.Join(f.Root, "t-new")));

        // Delete on the list asks the same; Remove: its folder goes, and so does its row.
        dialog.Select(Fixture.IndexOf(dialog, "t-new"));
        Assert.NotNull(dialog.Selected);
        dialog.List!.RequestFocus();
        _ = f.PressDelete();
        question = PagesBed.FindBox(f.Ui);
        Assert.NotNull(question);
        Assert.NotNull(question.ButtonAt(1));
        Assert.True(question.ButtonAt(1)!.HandleActivate());
        Assert.Equal(3, dialog.TemplateCount);
        Assert.False(FileSystem.DirectoryExists(CorePath.Join(f.Root, "t-new")));
        Assert.True(Fixture.IndexOf(dialog, "t-new") < 0);
    }

    /// A row built for another engine carries the warning, one built for this editor none; the
    /// Engine detail is marked for the one and not the other.
    [Fact]
    public void ATemplateBuiltForAnotherEngineIsWarnedOfInItsRowAndItsDetail()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        f.SizeList();

        int linuxIndex = Fixture.IndexOf(dialog, "t-linux");
        int oldIndex = Fixture.IndexOf(dialog, "t-old");
        Assert.True(linuxIndex >= 0);
        Assert.True(oldIndex >= 0);

        TemplateRow old = f.RowOf(oldIndex);
        Assert.Equal("Old Linux", old.ShownName);
        Assert.Equal("Linux64 · Release · 0.0.1", old.ShownSummary);
        Assert.True(old.ShowsWarning);
        Assert.False(f.RowOf(linuxIndex).ShowsWarning);
        Assert.EndsWith(" · this editor's own",
            f.RowOf(Fixture.HostIndex(dialog)).ShownSummary, StringComparison.Ordinal);

        dialog.Select(oldIndex);
        Assert.True(dialog.DetailWarns("Engine"));
        dialog.Select(linuxIndex);
        Assert.False(dialog.DetailWarns("Engine"));
        Assert.Equal(EngineVersion.Version, dialog.DetailText("Engine"));
    }

    /// A detail with nothing to say is left out, its caption with it; one with something shows.
    [Fact]
    public void AnEmptyDetailIsLeftOutItsCaptionWithIt()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        dialog.Select(Fixture.IndexOf(dialog, "t-linux"));
        Assert.Equal(string.Empty, dialog.Selected!.Compiler);
        Assert.False(dialog.ShowsDetail("Compiler"));
        Assert.Equal(string.Empty, dialog.DetailText("Compiler"));
        Assert.True(dialog.ShowsDetail("Notes"));
        Assert.True(dialog.ShowsDetail("Platform"));
        Assert.False(dialog.ShowsEmpty);
    }

    /// The host build is never asked about: neither its Remove button (disabled) nor Delete on
    /// the list opens the question, and nothing is removed.
    [Fact]
    public void RemoveNeverAsksAboutTheHostBuildByItsButtonOrByDelete()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        dialog.Select(Fixture.HostIndex(dialog));
        Assert.True(dialog.Selected!.IsHost);
        dialog.RemoveSelected();
        Assert.Null(PagesBed.FindBox(f.Ui));
        dialog.List!.RequestFocus();
        _ = f.PressDelete();
        Assert.Null(PagesBed.FindBox(f.Ui));
        Assert.Equal(3, dialog.TemplateCount);

        // An installed one is asked about, by its message.
        dialog.Select(Fixture.IndexOf(dialog, "t-old"));
        dialog.RemoveSelected();
        MessageBox? question = PagesBed.FindBox(f.Ui);
        Assert.NotNull(question);
        Assert.StartsWith("Remove 'Old Linux'? Its folder is deleted", question.Message,
            StringComparison.Ordinal);
        question.RequestClose();
        Assert.Equal(3, dialog.TemplateCount);
    }

    /// A long folder wraps inside the details, never past their edge: a path has no spaces to
    /// break at, so the value breaks anywhere. Under the editor's sheet with its fonts, since
    /// without one text has no width and the overflow cannot show.
    [Fact]
    public void ALongFolderWrapsInsideTheDetailsNeverPastTheirEdge()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        EditorSheet sheet = new EditorSheet(true);
        dialog.Select(Fixture.IndexOf(dialog, "t-linux"));

        Label? folder = dialog.DetailValue("Folder");
        Assert.NotNull(folder);
        Assert.Null(dialog.DetailValue("Nowhere"));

        // One path with no spaces to break at, far wider than the window.
        StringBuilder path = new StringBuilder("/home");
        for (int i = 0; i < 40; i++)
        {
            _ = path.Append("/averylongfoldername");
        }

        folder.Text = path.ToString();
        sheet.Apply(f.Ui);
        f.Ui.UpdateLayout();

        UIWidget? fields = folder.Parent as UIWidget;
        Assert.NotNull(fields);

        Rect edge = fields.ScreenBounds;
        Rect value = folder.ScreenBounds;
        Assert.True(value.Width > 0.0f);
        Assert.True(value.X + value.Width <= edge.X + edge.Width + 0.5f, "inside the details");
        Assert.True(value.Height > 30.0f, "wrapped onto several lines");
    }

    /// A template's row under the editor's sheet: --space-l at its side and between its icon and
    /// its text, a 28-pixel icon, a gap (--space-xs) between its name and summary; two lines high
    /// with room above and below (the list's row, 52 pixels: the views' default one line had
    /// squeezed the rows into each other).
    [Fact]
    public void ATemplatesRowHasRoomAtItsSidesALargerIconAGapBetweenItsLines()
    {
        using Fixture f = new Fixture();
        TemplatesDialog dialog = f.Open();
        EditorSheet sheet = new EditorSheet(true);
        sheet.Apply(f.Ui);
        f.SizeList();

        TemplateRow row = f.RowOf(Fixture.IndexOf(dialog, "t-linux"));
        UIWidget icon = (UIWidget)row.GetChildAt(0)!;
        UIWidget text = (UIWidget)row.GetChildAt(1)!;
        Assert.True(icon.HasClass("template-row-icon"));
        Assert.True(text.HasClass("template-row-text"));

        UIWidget name = (UIWidget)text.GetChildAt(0)!;
        UIWidget summary = (UIWidget)text.GetChildAt(1)!;
        Assert.True(name.Size.Y > 0.0f, "laid out, with its font");

        Float2 at = row.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        Float2 iconAt = icon.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        Float2 textAt = text.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        Float2 nameAt = name.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        Float2 summaryAt = summary.ConvertToRootSpace(new Float2(0.0f, 0.0f));
        Assert.Equal(dialog.List!.RowHeight, row.Size.Y);
        Assert.Equal(52.0f, dialog.List.RowHeight);
        Assert.Equal(28.0f, icon.Size.X);
        Assert.Equal(28.0f, icon.Size.Y);
        Assert.Equal(12.0f, iconAt.X - at.X);
        Assert.Equal(12.0f, textAt.X - (iconAt.X + icon.Size.X));
        Assert.Equal(2.0f, summaryAt.Y - (nameAt.Y + name.Size.Y));
    }

    /// A template bundle in `dir`: its manifest and a player file.
    private static void WriteBundle(string dir, string id, string name, string engineVersion)
    {
        Assert.True(FileSystem.CreateDirectory(dir));
        ExportTemplate template = new ExportTemplate
        {
            Id = id,
            Name = name,
            Platform = "Linux64",
            Config = "Release",
            EngineVersion = engineVersion,
            PlayerBinary = "Diligent.Engine.Player.Desktop",
            Notes = "for the test",
        };

        template.Sidecars.Add("libwgpu_native.so");
        Assert.True(ExportTemplates.SaveManifest(new NativeFileSystem(dir), template).IsOk);
        Assert.True(FileSystem.WriteFile(
            CorePath.Join(dir, "Diligent.Engine.Player.Desktop"), "#!player\n"u8).IsOk);
    }

    private sealed class Fixture : IDisposable
    {
        internal Fixture()
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_templates_dialog_root");
            Source = CorePath.Join(FileSystem.CurrentDirectory,
                "scratch_templates_dialog_source");
            HostDir = CorePath.Join(FileSystem.CurrentDirectory,
                "scratch_templates_dialog_host");
            Clean();

            Assert.True(FileSystem.CreateDirectory(Root));
            WriteBundle(CorePath.Join(Root, "t-linux"), "t-linux", "Linux Release",
                EngineVersion.Version);
            WriteBundle(CorePath.Join(Root, "t-old"), "t-old", "Old Linux", "0.0.1");

            // The host build: a player beside the (pretend) editor.
            Assert.True(FileSystem.CreateDirectory(HostDir));
            Assert.True(FileSystem.WriteFile(
                CorePath.Join(HostDir, BuildLayout.ExecutableName(BuildLayout.PlayerBaseName)),
                "#!player\n"u8).IsOk);

            Ui = GuiFixtures.NewScene(1000.0f, 700.0f);
        }

        internal string Root { get; }

        internal string Source { get; }

        internal string HostDir { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SceneRoot Ui { get; }

        /// What the folder picker answers; empty is a cancel.
        internal string Picked { get; set; } = string.Empty;

        internal List<string> Revealed { get; } = [];

        internal TemplatesDialog? Dialog { get; private set; }

        internal static int IndexOf(TemplatesDialog dialog, string id)
        {
            for (int i = 0; i < dialog.TemplateCount; i++)
            {
                if (dialog.TemplateAt(i)!.Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        internal static int HostIndex(TemplatesDialog dialog)
        {
            for (int i = 0; i < dialog.TemplateCount; i++)
            {
                if (dialog.TemplateAt(i)!.IsHost)
                {
                    return i;
                }
            }

            return -1;
        }

        internal TemplatesDialogSeams Seams() =>
            new TemplatesDialogSeams
            {
                TemplatesRoot = () => Root,
                Refresh = registry => registry.Refresh(Root, HostDir),
                PickFolder = chosen => chosen(Picked),
                RevealFolder = Revealed.Add,
            };

        /// The dialog open over the root, laid out.
        internal TemplatesDialog Open()
        {
            Dialog = new TemplatesDialog(Context, Seams(),
                MarkupFixtures.LoadMarkup(TemplatesDialog.MarkupPath));
            Assert.True(Dialog.Open(Ui));
            Ui.UpdateLayout();
            return Dialog;
        }

        /// The list a fixed 290 by 300, as the editor's sheet makes it, so it realises its rows.
        internal void SizeList()
        {
            Dialog!.List!.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(290.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            Ui.UpdateLayout();
            Ui.UpdateLayout();
        }

        /// The row showing template `index`; asserted realised.
        internal TemplateRow RowOf(int index)
        {
            ItemRow? row = Dialog!.List!.RowForItem(index);
            Assert.True(row != null, "realised");
            TemplateRow? shown = row.Content as TemplateRow;
            Assert.NotNull(shown);
            return shown;
        }

        internal bool PressDelete() =>
            Ui.EventDispatcher.InjectKeyDown((uint)KeyCode.Delete);

        public void Dispose()
        {
            // Closed while the root is there.
            Dialog?.Close();
            Clean();
        }

        private void Clean()
        {
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            _ = FileSystem.RemoveDirectoryRecursive(Source);
            _ = FileSystem.RemoveDirectoryRecursive(HostDir);
        }
    }
}
