namespace Diligent.Editor.ProjectManager.Tests;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Http.Client;
using Diligent.Xml.Serialization;
using Xunit;
using Button = Diligent.GUI.Button;
using CorePath = Diligent.Core.IO.Path;
using KeyCode = Diligent.GUI.KeyCode;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SettingsStore = Diligent.Settings.Settings;

/// The project manager over its markup (Data/Editor/ProjectManager.xml): the recent projects as
/// a list or a grid (remembered), each by its picture (the thumbnail in its editor folder, an
/// image chosen for it, or its initial); missing ones in a section of their own with Locate...
/// and no Open. Also the pin, the sort and the search, the keys and the focus ring, the first
/// run's welcome, a dropped folder, each project's menu and what it runs, New Project's dialog,
/// and the Samples tab against a loopback release.
public class ProjectLauncherTests
{
    [Fact]
    public void TheProjectsShowAsAListOrAGridTheChoiceRememberedAMissingOneInItsOwnSectionWithNoOpen()
    {
        using LauncherBed l = new LauncherBed();
        Assert.False(l.View.IsWelcome);
        Assert.False(l.View.IsGridView);
        Assert.Equal(3, l.View.ShownCount);

        // No pictures yet: initials.
        Assert.Equal(0, l.View.ThumbnailCount);

        Node list = l.Projects;
        Node? missing = l.View.Content!.FindElement("manager-missing-list");
        Assert.NotNull(missing);

        // First, then Second (most recent first); Gone is missing, so it is listed apart, with
        // Locate... and no Open.
        Assert.Equal(2, list.ChildCount);
        Assert.Equal(1, missing.ChildCount);
        Assert.True(l.View.Content.FindElement("manager-missing")!.Displayed);
        Assert.Equal("2 projects",
            ((Label)l.View.Content.FindElement("manager-count")!).Text);
        Assert.NotNull(GuiFixtures.ButtonText(list.GetChildAt(0)!, "Open"));
        Assert.Null(GuiFixtures.ButtonText(missing.GetChildAt(0)!, "Open"));
        Assert.NotNull(GuiFixtures.ButtonText(missing.GetChildAt(0)!, "Locate..."));

        // The heading reads right for one as for many.
        Assert.Equal("1 · not found at the last known location",
            ((Label)l.View.Content.FindElement("manager-missing-count")!).Text);
        Assert.True(((UIWidget)missing.GetChildAt(0)!).HasClass("missing"));
        Assert.False(((UIWidget)list.GetChildAt(0)!).HasClass("missing"));
        Assert.Equal("Gone", LauncherBed.TextOf(missing.GetChildAt(0)!, "manager-name"));
        Assert.Equal("First", LauncherBed.TextOf(list.GetChildAt(0)!, "manager-name"));
        Assert.True(GuiFixtures.ButtonText(list.GetChildAt(0)!, "Open")!.HandleActivate());
        Assert.Single(l.Opened);
        Assert.True(ProjectFixtures.SamePath(l.First, l.Opened[0]));

        Assert.True(((Button)l.View.Content.FindElement("manager-grid")!).HandleActivate());
        l.Drain();
        Assert.True(l.View.IsGridView);
        Assert.Equal(3, l.View.ShownCount);
        Assert.True(((UIWidget)list).HasClass("grid"));
        Assert.Equal(2, list.ChildCount);
        Assert.True(((UIWidget)list.GetChildAt(0)!).HasClass("manager-tile"));
        Assert.Equal(1, missing.ChildCount);
        Assert.Equal(1, l.Saves);
        Assert.True(l.Controller.Entries.GridView);
        l.View.SetGridView(true);
        Assert.Equal(1, l.Saves);

        // The choice survives the store's file, and a file from before it reads as a list.
        SerializerFactory factory = XmlFormat.XmlSerializerFactory();
        MemoryStream buffer = new MemoryStream();
        Assert.True(l.Store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        Assert.True(loaded.Find<RecentProjectsSettings>()!.GridView);
        Assert.Equal(3, loaded.Find<RecentProjectsSettings>()!.Entries.Count);

        // And back to the list.
        Assert.True(((Button)l.View.Content.FindElement("manager-list")!).HandleActivate());
        l.Drain();
        Assert.False(l.View.IsGridView);
        Assert.False(((UIWidget)list).HasClass("grid"));
        Assert.True(((UIWidget)list.GetChildAt(0)!).HasClass("manager-row"));
        Assert.Equal(2, l.Saves);
    }

    [Fact]
    public void TheHeaderNamesTheProgramBesideTheEnginesVersion()
    {
        using (LauncherBed editor = new LauncherBed())
        {
            Assert.Equal($"Editor {EngineVersion.Display}", HeaderText(editor));
        }

        using LauncherBed launcher = new LauncherBed(configure: services =>
            services.Program = "Launcher");
        Assert.Equal($"Launcher {EngineVersion.Display}", HeaderText(launcher));
    }

    private static string HeaderText(LauncherBed bed) =>
        ((Label)bed.View.Content!.FindElement("manager-engine")!).Text;

    [Fact]
    public void AProjectsPictureIsItsThumbnailAnImageChosenForItOrItsInitial()
    {
        using LauncherBed l = new LauncherBed();

        // A captured thumbnail in the project's editor folder shows.
        string captured = l.WritePicture("captured.png");
        string thumbnail = ProjectScaffold.ThumbnailPath(l.First);
        _ = FileSystem.CreateDirectory(new string(CorePath.Parent(thumbnail)));

        Diligent.Image.Image picture = new Diligent.Image.Image();
        Assert.True(Diligent.Image.IO.ImageIO.LoadImage(captured, picture).IsOk);
        Assert.True(Diligent.Image.IO.ImageIO.SaveImage(picture, thumbnail,
            Diligent.Image.IO.ImageFileFormat.PNG).IsOk);
        l.View.Rebuild();
        Assert.Equal(1, l.View.ThumbnailCount);

        // An image chosen for the second project becomes its thumbnail.
        string chosen = l.WritePicture("chosen.png");
        Assert.True(l.View.SetThumbnailFromImage(l.Second, chosen));
        l.Drain();
        Assert.True(FileSystem.FileExists(ProjectScaffold.ThumbnailPath(l.Second)));
        Assert.Equal(2, l.View.ThumbnailCount);
        Assert.False(l.View.SetThumbnailFromImage(l.Second, "/nowhere/at/all.png"));
        Assert.Equal("That image could not be read.", l.View.Status);
    }

    [Fact]
    public void EachProjectsMenuHoldsWhatAppliesToItRemoveFromListTakesItOffAndSaves()
    {
        using LauncherBed l = new LauncherBed();
        List<string> items = [];
        ProjectManagerView.MenuItemsFor(l.First, items);
        Assert.Equal(5, items.Count);
        Assert.Equal("Open", items[0]);
        Assert.Equal("Show in Folder", items[1]);
        Assert.Equal("Copy Path", items[2]);
        Assert.Equal("Choose Thumbnail Image...", items[3]);
        Assert.Equal("Remove from List", items[4]);

        // With a thumbnail, it can be cleared.
        Assert.True(l.View.SetThumbnailFromImage(l.First, l.WritePicture("p.png")));
        items.Clear();
        ProjectManagerView.MenuItemsFor(l.First, items);
        Assert.Equal("Clear Thumbnail", items[4]);

        // A missing project: only what still makes sense.
        items.Clear();
        ProjectManagerView.MenuItemsFor(l.Gone, items);
        Assert.Equal(3, items.Count);
        Assert.Equal("Show in Folder", items[0]);
        Assert.Equal("Remove from List", items[2]);

        l.Drain();
        int before = l.Saves;
        l.View.Run(l.Gone, "Remove from List");
        l.Drain();
        Assert.Equal(before + 1, l.Saves);
        Assert.Equal(2, l.View.ShownCount);
        Assert.Equal(2, l.Controller.Entries.Entries.Count);
        Assert.Equal("Gone was taken off the list; its files are untouched.", l.View.Status);
    }

    [Fact]
    public void AProjectsMoreButtonOpensItsMenuAndEachItemDoesWhatItSays()
    {
        using LauncherBed l = new LauncherBed();
        l.Scene.UpdateLayout();
        Node list = l.Projects;

        // The first row's "more": its five items; the second's too. A missing row has Locate...
        // and Remove from list for buttons, and no menu.
        Assert.True(((Button)LauncherBed.WithClass(list.GetChildAt(0)!, "slot-button")!)
            .HandleActivate());
        Assert.NotNull(l.View.OpenMenu);
        Assert.Equal(5, l.View.OpenMenu.ItemCount);
        Assert.True(((Button)LauncherBed.WithClass(list.GetChildAt(1)!, "slot-button")!)
            .HandleActivate());
        Assert.NotNull(l.View.OpenMenu);
        Assert.Equal(5, l.View.OpenMenu.ItemCount);
        Assert.Null(LauncherBed.WithClass(
            l.View.Content!.FindElement("manager-missing-list")!, "slot-button"));

        l.View.Run(l.Second, "Open");
        Assert.Single(l.Opened);
        Assert.True(ProjectFixtures.SamePath(l.Second, l.Opened[0]));
        l.View.Run(l.Second, "Show in Folder");
        Assert.Single(l.Dialogs.Shown);
        Assert.True(ProjectFixtures.SamePath(l.Second, l.Dialogs.Shown[0]));
        l.View.Run(l.Second, "Copy Path");
        Assert.True(ProjectFixtures.SamePath(l.Second, l.Clipboard.Held));
        Assert.Equal("Copied the project's path.", l.View.Status);

        // A thumbnail chosen in the file dialog; cancelled, none.
        l.View.Run(l.First, "Choose Thumbnail Image...");
        Assert.Equal(1, l.Dialogs.Asked);
        Assert.False(FileSystem.FileExists(ProjectScaffold.ThumbnailPath(l.First)));

        l.Dialogs.Answer = l.WritePicture("chosen.png");
        l.View.Run(l.Second, "Choose Thumbnail Image...");
        Assert.True(FileSystem.FileExists(ProjectScaffold.ThumbnailPath(l.Second)));
        l.Drain();
        Assert.Equal(1, l.View.ThumbnailCount);
        l.View.Run(l.Second, "Clear Thumbnail");
        Assert.False(FileSystem.FileExists(ProjectScaffold.ThumbnailPath(l.Second)));
        l.Drain();
        Assert.Equal(0, l.View.ThumbnailCount);
        Assert.Equal(0, l.Saves);
    }

    [Fact]
    public void AProjectANewerEngineSavedIsBadgedSoInTheWarningColourAndAnOlderOnesUpgrade()
    {
        using LauncherBed l = new LauncherBed();
        string newer = string.Create(CultureInfo.InvariantCulture,
            $"{EngineVersion.Major + 1}.0.0");
        ProjectFixtures.Stamp(l.First, newer);
        ProjectFixtures.Stamp(l.Second, "0.0.1");
        l.View.Rebuild();

        Node list = l.Projects;
        Node first = list.GetChildAt(0)!;
        Assert.True(((UIWidget)first).HasClass("newer"));
        Assert.Equal("First", LauncherBed.TextOf(first, "manager-name"));
        Assert.Equal("Made with a newer engine", LauncherBed.TextOf(first, "badge"));
        Assert.True(LauncherBed.WithClass(first, "manager-version")!.HasClass("newer"));

        // It still opens (the application asks first).
        Assert.NotNull(GuiFixtures.ButtonText(first, "Open"));

        Node second = list.GetChildAt(1)!;
        Assert.True(((UIWidget)second).HasClass("older"));
        Assert.Equal("Upgrades when opened", LauncherBed.TextOf(second, "badge"));

        l.View.SetGridView(true);
        l.Drain();

        Node tile = list.GetChildAt(0)!;
        Label? stamp = LauncherBed.WithClass(tile, "manager-tile-version") as Label;
        Assert.NotNull(stamp);
        Assert.True(stamp.HasClass("newer"));
        Assert.Equal(newer, stamp.Text);
        Assert.Equal("Made with a newer engine", stamp.Tooltip);
        Assert.True(LauncherBed.WithClass(list.GetChildAt(1)!, "manager-tile-version")!
            .HasClass("older"));
    }

    [Fact]
    public void NewProjectStartsWhereTheLastProjectWentChecksAsItIsTypedAndMakesAFolderOfItsName()
    {
        using LauncherBed l = new LauncherBed();
        l.Controller.SetLastLocation(l.Root);
        l.View.ShowCreateDialog();
        l.Scene.UpdateLayout();

        Window? dialog = l.View.CreateDialog;
        Assert.NotNull(dialog);

        TextField name = (TextField)dialog.FindElement("new-project-name")!;
        TextField parent = (TextField)dialog.FindElement("new-project-parent")!;
        CheckBox ownFolder = (CheckBox)dialog.FindElement("new-project-own-folder")!;
        UIWidget line = (UIWidget)dialog.FindElement("new-project-check")!;
        Label target = (Label)dialog.FindElement("new-project-where")!;
        Button create = (Button)dialog.FindElement("new-project-create")!;
        Assert.True(ProjectFixtures.SamePath(l.Root, parent.Text));
        Assert.True(ownFolder.Checked);

        // No editors given: no Editor row, and the app picks the newest.
        Assert.False(((UIWidget)dialog.FindElement("new-project-editor-field")!).Displayed);
        Assert.False(create.Enabled);
        Assert.True(line.HasClass("error"));
        Assert.Equal("Give the project a name.", target.Text);

        EventDispatcher d = l.Scene.EventDispatcher;
        name.RequestFocus();
        _ = d.InjectText("Harbour");
        Assert.True(create.Enabled);
        Assert.False(line.HasClass("error"));
        Assert.False(line.HasClass("warning"));

        // Without a folder of its name, the location itself must be empty: the scratch root is
        // not.
        Assert.True(ownFolder.HandleActivate());
        Assert.False(ownFolder.Checked);
        Assert.False(create.Enabled);
        Assert.True(line.HasClass("error"));
        Assert.True(ownFolder.HandleActivate());
        Assert.True(create.Enabled);

        int before = l.Saves;
        string expected = CorePath.Join(l.Root, "Harbour");
        Assert.True(create.HandleActivate());
        Assert.Null(l.View.CreateDialog);
        Assert.Single(l.Created);
        Assert.True(ProjectFixtures.SamePath(expected, l.Created[0]));
        Assert.Equal(string.Empty, l.CreatedWith[0]);
        Assert.True(ProjectFixtures.SamePath(l.Root, l.Controller.LastLocation));
        Assert.Equal(before + 1, l.Saves);

        // Browse fills the folder; Cancel makes nothing.
        l.View.ShowCreateDialog();
        l.Scene.UpdateLayout();
        dialog = l.View.CreateDialog;
        Assert.NotNull(dialog);
        name = (TextField)dialog.FindElement("new-project-name")!;
        parent = (TextField)dialog.FindElement("new-project-parent")!;
        create = (Button)dialog.FindElement("new-project-create")!;
        name.RequestFocus();
        _ = d.InjectText("Quay");
        l.Dialogs.Answer = l.Second;
        Assert.True(((Button)dialog.FindElement("new-project-browse")!).HandleActivate());
        Assert.True(ProjectFixtures.SamePath(l.Second, parent.Text));
        Assert.True(create.Enabled);
        Assert.True(((Button)dialog.FindElement("new-project-cancel")!).HandleActivate());
        Assert.Null(l.View.CreateDialog);
        Assert.Single(l.Created);
    }

    /// New Project offers the listed editors that run, the newest first and chosen to begin with;
    /// Create hands the chosen one's root on.
    [Fact]
    public void NewProjectOffersTheListedEditorsTheNewestFirst()
    {
        string root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_launcher_new_editors");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            EditorRegistry registry = new EditorRegistry(
                CorePath.Join(root, EditorRegistry.FileName));
            string older = Packed(root, "Older", "0.1.0");
            string newer = Packed(root, "Newer", "0.2.0");
            Assert.True(registry.Register(older).IsOk);
            Assert.True(registry.Register(newer).IsOk);
            using LauncherBed l = new LauncherBed(0, false, services =>
                services.Editors = new EditorManager(
                    new EditorManagerConfig { EditorsDirectory = CorePath.Join(root, "Editors") },
                    registry, services.Controller));
            l.Controller.SetLastLocation(l.Root);
            l.View.ShowCreateDialog();
            l.Scene.UpdateLayout();
            Window dialog = l.View.CreateDialog!;
            Assert.True(((UIWidget)dialog.FindElement("new-project-editor-field")!).Displayed);
            ComboBox editor = (ComboBox)dialog.FindElement("new-project-editor")!;
            Assert.Equal(2, editor.ItemCount);
            Assert.Equal(0, editor.SelectedIndex);
            Assert.Equal("0.2.0|0.1.0", editor.ItemsText);

            editor.SelectedIndex = 1;
            TextField name = (TextField)dialog.FindElement("new-project-name")!;
            name.RequestFocus();
            _ = l.Scene.EventDispatcher.InjectText("Quiet");
            Assert.True(((Button)dialog.FindElement("new-project-create")!).HandleActivate());
            Assert.True(ProjectFixtures.SamePath(older, Assert.Single(l.CreatedWith)));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    /// A packed editor of `version` in `root`/`name`: its root.
    private static string Packed(string root, string name, string version)
    {
        string folder = CorePath.Join(root, name);
        Assert.True(FileSystem.CreateDirectory(folder));
        Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.InfoFile),
            System.Text.Encoding.UTF8.GetBytes($"{{\"version\": \"{version}\"}}")).IsOk);
        Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.ExecutableFile),
            "#!/bin/sh\n"u8).IsOk);
        return folder;
    }

    [Fact]
    public void TheWheelOverTheGridsCardsScrollsNotchAfterNotchThePointerHeldStillWithMissingProjectsListed()
    {
        using LauncherBed l = new LauncherBed(18);
        WheelOverCards(l);
    }

    [Fact]
    public void TheWheelOverTheGridsCardsScrollsNotchAfterNotchOverProjectsThatAreThere()
    {
        using LauncherBed l = new LauncherBed(18, true);
        WheelOverCards(l);
    }

    [Fact]
    public void UnderTheEditorsSheetACardsPictureFillsItEdgeToEdgeInsideItsBorderAt16By9()
    {
        using LauncherBed l = new LauncherBed();
        l.View.SetGridView(true);
        l.Drain();
        l.StyleAsTheEditor();

        Node list = l.Projects;
        Node card = list.GetChildAt(0)!;
        Button? button = card.GetChildAt(0) as Button;
        Assert.NotNull(button);
        Assert.True(button.ChildCount > 0);

        Node? picture = null;
        for (int i = 0; i < button.ChildCount; i++)
        {
            if ((button.GetChildAt(i) is UIWidget widget)
                && widget.HasClass("manager-tile-picture"))
            {
                picture = widget;
                break;
            }
        }

        Assert.NotNull(picture);

        Rect b = button.ScreenBounds;
        Rect p = picture.ScreenBounds;
        Rect c = card.ScreenBounds;
        float left = p.X - b.X;
        float right = b.X + b.Width - (p.X + p.Width);
        float top = p.Y - b.Y;
        float bottom = b.Y + b.Height - (p.Y + p.Height);

        // The picture stretches across its button at 16:9, so it fills it evenly on every side.
        string values = string.Create(CultureInfo.InvariantCulture,
            $"left {left} top {top} right {right} bottom {bottom}; button {b.Width}x{b.Height}, picture {p.Width}x{p.Height}");
        Assert.True(System.Math.Abs(left - top) < 0.01f, values);
        Assert.True(System.Math.Abs(right - bottom) < 0.01f, values);
        Assert.True(System.Math.Abs(left - right) < 0.01f, values);

        // Inside the card's 1px border (var(--border), so the tokens reached the sheet), edge to
        // edge.
        Assert.True(System.Math.Abs(b.X - (c.X + 1.0f)) < 0.01f, values);
        Assert.True(System.Math.Abs(b.X + b.Width - (c.X + c.Width - 1.0f)) < 0.01f, values);
        Assert.True(
            System.Math.Abs((p.Width / p.Height) - (16.0f / 9.0f)) < 0.01f * (16.0f / 9.0f),
            "16:9, whatever its column's width");
    }

    [Fact]
    public void APinnedProjectComesFirstWhateverTheSortAndTheSortAndTheSearchArrangeWhatWasProbed()
    {
        using LauncherBed l = new LauncherBed();
        Assert.Equal(2, ListedCount(l));
        Assert.Equal("First", FirstName(l));

        // Pinning Second puts it first, and is saved.
        l.View.SetFavourite(l.Second, true);
        l.Drain();
        Assert.Equal(1, l.Saves);
        Assert.Equal("Second", FirstName(l));
        Assert.True(ProjectFixtures.SamePath(l.Second, l.View.FocusedPath));
        Assert.True(LauncherBed.WithClass(l.Projects.GetChildAt(0)!, "manager-star")!
            .HasClass("on"));
        l.View.SetFavourite(l.Second, false);
        l.Drain();
        Assert.Equal("First", FirstName(l));

        // By name: First before Second still, after recency put Second first: it sorts.
        ProjectRegistry.TouchRecentProject(l.Store, l.Second, "Second", "0.1.0");
        l.View.Rebuild();
        Assert.Equal("Second", FirstName(l));
        l.View.SetSortByName(true);
        l.Drain();
        Assert.True(l.Controller.SortByName);
        Assert.Equal("First", FirstName(l));

        // The search matches the name or the folder, any case; the count says how many of how
        // many.
        l.View.SetQuery("sec");
        Assert.Equal(1, ListedCount(l));
        Assert.Equal("1 of 2", ((Label)l.View.Content!.FindElement("manager-count")!).Text);
        Assert.False(l.View.Content.FindElement("manager-missing")!.Displayed);
        l.View.SetQuery("nothing like it");
        Assert.Equal(0, ListedCount(l));
        Assert.True(l.View.Content.FindElement("manager-no-match")!.Displayed);
        l.View.SetQuery(string.Empty);
        Assert.Equal(2, ListedCount(l));
        Assert.False(l.View.Content.FindElement("manager-no-match")!.Displayed);
    }

    [Fact]
    public void UpAndDownMoveTheRingEnterOpensItsProjectDelTakesItOffTheListCtrlNIsNewProject()
    {
        using LauncherBed l = new LauncherBed();
        l.View.Shown();

        EventDispatcher d = l.Scene.EventDispatcher;
        Assert.True(ProjectFixtures.SamePath(l.First, l.View.FocusedPath));
        Assert.True(d.InjectKeyDown((uint)KeyCode.Down));
        Assert.True(ProjectFixtures.SamePath(l.Second, l.View.FocusedPath));
        Assert.True(d.InjectKeyDown((uint)KeyCode.Down));
        Assert.True(ProjectFixtures.SamePath(l.Gone, l.View.FocusedPath));
        Assert.True(d.InjectKeyDown((uint)KeyCode.Down));
        Assert.True(ProjectFixtures.SamePath(l.Gone, l.View.FocusedPath));
        Assert.True(d.InjectKeyDown((uint)KeyCode.Up));
        Assert.True(d.InjectKeyDown((uint)KeyCode.Return));
        Assert.Single(l.Opened);
        Assert.True(ProjectFixtures.SamePath(l.Second, l.Opened[0]));

        Assert.True(d.InjectKeyDown((uint)KeyCode.Delete));
        l.Drain();
        Assert.Equal(1, l.Saves);
        Assert.Equal(2, l.View.ShownCount);
        Assert.Equal("Second was taken off the list; its files are untouched.", l.View.Status);
        Assert.True(FileSystem.FileExists(
            CorePath.Join(l.Second, ProjectLayout.ManifestFile)));

        // In the search, Del edits the text.
        _ = l.View.HandleKey((uint)KeyCode.F, Events.KeyModCtrl);
        TextField? search = l.View.Content!.FindElement("manager-search") as TextField;
        Assert.NotNull(search);
        Assert.Same(search, d.FocusNode);
        Assert.False(l.View.HandleKey((uint)KeyCode.Delete, 0));

        Assert.Null(l.View.CreateDialog);
        Assert.True(l.View.HandleKey((uint)KeyCode.N, Events.KeyModCtrl));
        Assert.NotNull(l.View.CreateDialog);
    }

    [Fact]
    public void LocatePointsAMissingProjectAtItsNewFolderRemoveMissingTakesTheRestOffFilesUntouched()
    {
        using LauncherBed l = new LauncherBed();

        // A folder with no project is refused.
        Assert.False(l.View.Locate(l.Gone, l.Root));
        Assert.Equal(3, l.View.ShownCount);

        // Gone was moved: its project is at Moved now.
        string moved = CorePath.Join(l.Root, "Moved");
        Assert.True(ProjectScaffold.Create(moved, "Gone").IsOk);
        Assert.True(l.View.Locate(l.Gone, moved));
        l.Drain();
        Assert.Equal(1, l.Saves);
        Assert.False(l.View.Content!.FindElement("manager-missing")!.Displayed);
        Assert.Equal(3, ListedCount(l));

        // Two missing, then both off the list at once.
        ProjectRegistry.TouchRecentProject(l.Store, CorePath.Join(l.Root, "Lost1"), "Lost1",
            "0.1.0");
        ProjectRegistry.TouchRecentProject(l.Store, CorePath.Join(l.Root, "Lost2"), "Lost2",
            "0.1.0");
        l.View.Rebuild();
        Assert.Equal(2, l.View.Content.FindElement("manager-missing-list")!.ChildCount);
        Assert.True(GuiFixtures.ButtonText(l.View.Content, "Remove missing from list")!
            .HandleActivate());
        l.Drain();
        Assert.Equal(2, l.Saves);
        Assert.Equal(3, l.View.ShownCount);
        Assert.Equal("2 missing projects were taken off the list; no files were touched.",
            l.View.Status);
    }

    [Fact]
    public void WithNoProjectsAWelcomeWithNewProjectAndOpenFolderStandsInForTheLists()
    {
        EditorProjectsSerializables.Register();

        SettingsStore store = new SettingsStore();
        ProjectManagerController controller = new ProjectManagerController(store);
        SceneRoot scene = GuiFixtures.NewScene();

        ProjectManagerView view = new ProjectManagerView(new ProjectManagerServices
        {
            Controller = controller,
            LoadMarkup = MarkupFixtures.LoadMarkup,
        },
            MarkupFixtures.LoadMarkup(ProjectManagerView.MarkupPath));

        scene.AddChild(view.Content!);
        Assert.True(view.IsWelcome);
        Assert.True(view.Content!.FindElement("manager-welcome")!.Displayed);
        Assert.False(view.Content.FindElement("manager-projects-page")!.Displayed);
        Assert.True(((Button)view.Content.FindElement("manager-welcome-new")!).HandleActivate());
        Assert.NotNull(view.CreateDialog);

        // The Samples tab replaces the welcome while it is chosen.
        view.ShowSamples(true);
        Assert.True(view.IsShowingSamples);
        Assert.False(view.Content.FindElement("manager-welcome")!.Displayed);
        Assert.True(view.Content.FindElement("manager-samples-page")!.Displayed);
        Assert.True(((Button)view.Content.FindElement("manager-tab-samples")!).Checked);

        view.Detach();
    }

    [Fact]
    public void AFolderDroppedOnTheManagerOpensItsProjectOrTheStatusSaysItHoldsNone()
    {
        using LauncherBed l = new LauncherBed();
        Assert.True(l.View.OpenDropped([l.Root]));
        Assert.Empty(l.Opened);
        Assert.Equal(
            "scratch_launcher holds no Project.xml, so it is not a project. New Project makes one.",
            l.View.Status);
        Assert.True(l.View.OpenDropped([l.Second]));
        Assert.Single(l.Opened);
        Assert.True(ProjectFixtures.SamePath(l.Second, l.Opened[0]));
    }

    /// New Project is as tall as what it holds, under the editor's sheet: it ends just under its
    /// buttons, with a check line wrapped onto several lines as with one.
    [Fact]
    public void UnderTheEditorsSheetNewProjectEndsJustUnderItsButtons()
    {
        using LauncherBed l = new LauncherBed();
        string folder = l.Root + "/" + new string('a', 320);
        l.Controller.SetLastLocation(folder);
        l.View.ShowCreateDialog();

        Window? dialog = l.View.CreateDialog;
        Assert.NotNull(dialog);

        // Named, so the line shows the folder, wrapped taller than the height it opens at.
        ((TextField)dialog.FindElement("new-project-name")!).RequestFocus();
        _ = l.Scene.EventDispatcher.InjectText("Harbour");

        // Text measured, as the window draws it.
        l.Sheet = new EditorSheet(true);
        l.Sheet.Apply(l.Scene);
        l.Scene.UpdateLayout();

        Rect window = dialog.ScreenBounds;
        Rect button = dialog.FindElement("new-project-create")!.ScreenBounds;
        Assert.True(button.Y + button.Height <= window.Y + window.Height + 0.5f,
            "inside the window");
        Assert.True(window.Y + window.Height - (button.Y + button.Height) < 40.0f,
            string.Create(CultureInfo.InvariantCulture,
                $"no empty area under the buttons ({window.Y + window.Height - (button.Y + button.Height)})"));
    }

    /// A folder with no spaces in it breaks anywhere in the check line, inside its box.
    [Fact]
    public void UnderTheEditorsSheetALongFolderWrapsInsideTheCheckLine()
    {
        using LauncherBed l = new LauncherBed();
        string folder = l.Root + "/" + new string('a', 160);
        l.Controller.SetLastLocation(folder);
        l.View.ShowCreateDialog();

        Window? dialog = l.View.CreateDialog;
        Assert.NotNull(dialog);

        // Named, so the line shows the folder it will make.
        ((TextField)dialog.FindElement("new-project-name")!).RequestFocus();
        _ = l.Scene.EventDispatcher.InjectText("Harbour");

        // Text measured: a wrap needs its widths.
        l.Sheet = new EditorSheet(true);
        l.Sheet.Apply(l.Scene);
        l.Scene.UpdateLayout();

        Rect text = dialog.FindElement("new-project-where")!.ScreenBounds;
        Rect line = dialog.FindElement("new-project-check")!.ScreenBounds;
        Assert.True(text.X + text.Width <= line.X + line.Width + 0.5f, "inside the line's box");
        Assert.True(text.Height > 30.0f, string.Create(CultureInfo.InvariantCulture,
            $"wrapped onto more than one line ({text.Height})"));
    }

    [Fact]
    public void UnderTheEditorsSheetARowsMenuButtonStandsAsTallAsOpen()
    {
        using LauncherBed l = new LauncherBed();
        l.StyleAsTheEditor();

        Node row = l.Projects.GetChildAt(0)!;
        Rect open = GuiFixtures.ButtonText(row, "Open")!.ScreenBounds;
        Rect more = LauncherBed.WithClass(row, "slot-button")!.ScreenBounds;
        Assert.True(System.Math.Abs(open.Height - 30.0f) < 0.01f);
        Assert.True(System.Math.Abs(more.Height - open.Height) < 0.01f,
            "the menu button beside Open, not the slot button's 18px");
        Assert.True(System.Math.Abs(more.Width - 30.0f) < 0.01f);
    }

    [Fact]
    public void UnderTheEditorsSheetARowStretchesAcrossTheWindowLessThePagesMargins()
    {
        using LauncherBed l = new LauncherBed();
        l.StyleAsTheEditor();

        Rect row = l.Projects.GetChildAt(0)!.ScreenBounds;
        Assert.True(System.Math.Abs(row.X - 40.0f) < 0.01f);
        Assert.True(row.Width > 1100.0f, "1280 less 40 each side and a scroll bar at most");

        Rect missing = l.View.Content!.FindElement("manager-missing-list")!.GetChildAt(0)!
            .ScreenBounds;
        Assert.True(System.Math.Abs(missing.Width - row.Width) < 0.01f);
    }

    [Fact]
    public void TheSamplesTabListsTheReleasesSamplesAndOneDownloadedJoinsTheProjects()
    {
        using NativeHttpClient client = new NativeHttpClient(null);
        using LoopbackFiles server = new LoopbackFiles();
        using LauncherBed l = new LauncherBed(0, false, services =>
        {
            services.Http = client;
            services.ReleaseFile = file =>
                server.Url(string.Create(CultureInfo.InvariantCulture, $"/{file}"));
        });

        // The release: its samples.json, one sample's zip (a project's manifest at its root) and
        // picture.
        //
        // THE ZIP IS PACKED HERE, from a project scaffolded now, where the Beef read the
        // committed Data/Tests/Zip/sample.zip. That file's manifest is at data version 10 and
        // the engine writes 16, so it no longer loads and the download would land a folder the
        // manager reads as no project. A fixture built from the current scaffold cannot go stale.
        byte[] zip = PackedSample(l);

        List<byte> picture = [];
        Assert.True(FileSystem.ReadFile(l.WritePicture("picture.png"), picture).IsOk);

        string catalog = string.Create(CultureInfo.InvariantCulture,
            $"{{\"version\": \"0.1.0\", \"samples\": [{{\"folder\": \"Gallery\", \"name\": \"Shader Gallery\", \"description\": \"A hall of shaders.\", \"archive\": \"sample-Gallery.zip\", \"size\": {zip.Length}, \"sha256\": \"{Sha256.Of(zip)}\", \"picture\": \"sample-Gallery.png\"}}]}}");

        server.Serve("/samples.json", catalog);
        server.Serve("/sample-Gallery.zip", zip);
        server.Serve("/sample-Gallery.png", [.. picture]);

        l.View.ShowSamples(true);
        RunUntil(l, server, () =>
            l.View.SampleCatalogState == ProjectManagerView.CatalogState.Loaded);
        Assert.Equal(ProjectManagerView.CatalogState.Loaded, l.View.SampleCatalogState);
        Assert.Single(l.View.Samples.Samples);

        Node? grid = l.View.Content!.FindElement("manager-samples");
        Assert.NotNull(grid);
        Assert.Equal(1, grid.ChildCount);

        Button? download = GuiFixtures.ButtonText(grid, "Download...");
        Assert.NotNull(download);
        Assert.False(l.View.InProjects(l.View.Samples.Samples[0]));

        // Download... asks where; the location starts where the last project went. Only the
        // first stage shows.
        l.Controller.SetLastLocation(l.Root);
        Assert.True(download.HandleActivate());

        Window? dialog = l.View.DownloadDialog;
        Assert.NotNull(dialog);
        Assert.True(dialog.FindElement("download-sample-choose")!.Displayed);
        Assert.True(dialog.FindElement("download-sample-go")!.Displayed);
        Assert.True(dialog.FindElement("download-sample-cancel")!.Displayed);
        Assert.False(dialog.FindElement("download-sample-progress")!.Displayed);
        Assert.False(dialog.FindElement("download-sample-result")!.Displayed);
        Assert.False(dialog.FindElement("download-sample-close")!.Displayed);
        Assert.False(dialog.FindElement("download-sample-retry")!.Displayed);
        Assert.False(dialog.FindElement("download-sample-open")!.Displayed);
        Assert.StartsWith("Downloads into",
            ((Label)dialog.FindElement("download-sample-where")!).Text,
            StringComparison.Ordinal);

        Button go = (Button)dialog.FindElement("download-sample-go")!;
        Assert.True(go.Enabled);
        Assert.True(go.HandleActivate());

        // The dialog stays, showing the download, then how it ended.
        Assert.NotNull(l.View.DownloadDialog);
        Assert.True(dialog.FindElement("download-sample-progress")!.Displayed);
        Assert.False(dialog.FindElement("download-sample-choose")!.Displayed);
        l.Drain();
        RunUntil(l, server, () => l.View.DownloadOf("Gallery") == null);
        Assert.NotNull(l.View.DownloadDialog);
        Assert.True(dialog.FindElement("download-sample-result")!.Displayed);
        Assert.Contains("is in your projects",
            ((Label)dialog.FindElement("download-sample-result-text")!).Text,
            StringComparison.OrdinalIgnoreCase);

        Button openIt = (Button)dialog.FindElement("download-sample-open")!;
        Assert.True(openIt.Displayed);

        // Opens the new project.
        Assert.True(openIt.HandleActivate());
        Assert.Null(l.View.DownloadDialog);
        Assert.Single(l.Opened);
        Assert.True(ProjectFixtures.SamePath(CorePath.Join(l.Root, "Gallery"), l.Opened[0]));

        // It is one of the projects now, and its card says so.
        string target = CorePath.Join(l.Root, "Gallery");
        Assert.True(FileSystem.FileExists(CorePath.Join(target, "Project.xml")), l.View.Status);

        bool listed = false;
        foreach (RecentProjectEntry e in l.Controller.Entries.Entries)
        {
            listed = listed || ProjectFixtures.SamePath(e.Path, target);
        }

        Assert.True(listed);
        l.Drain();
        Assert.True(l.View.InProjects(l.View.Samples.Samples[0]));
        Assert.True(LauncherBed.HasLabel(
            l.View.Content.FindElement("manager-samples")!.GetChildAt(0)!,
            "In your projects"));
        Assert.Contains("in your projects", l.View.Status, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheSamplesTabSaysWhenTheReleaseHasNoSamplesAndWhenGitHubIsNotReached()
    {
        using NativeHttpClient client = new NativeHttpClient(null);

        // Serves nothing: samples.json is a 404.
        using LoopbackFiles server = new LoopbackFiles();
        using LauncherBed l = new LauncherBed(0, false, services =>
        {
            services.Http = client;
            services.ReleaseFile = file =>
                server.Url(string.Create(CultureInfo.InvariantCulture, $"/{file}"));
        });

        l.View.ShowSamples(true);
        RunUntil(l, server, () =>
            l.View.SampleCatalogState != ProjectManagerView.CatalogState.Fetching);
        Assert.Equal(ProjectManagerView.CatalogState.NotPublished, l.View.SampleCatalogState);
        Assert.True(l.View.Content!.FindElement("manager-samples-state")!.Displayed);
        Assert.Equal("No samples for this version yet",
            ((Label)l.View.Content.FindElement("manager-samples-state-title")!).Text);
        Assert.False(l.View.Content.FindElement("manager-samples-retry")!.Displayed);

        // Nothing to say, the footer says nothing; back on Projects, how to open one.
        Label footer = (Label)l.View.Content.FindElement("manager-status")!;
        Assert.Equal(string.Empty, footer.Text);
        l.View.ShowSamples(false);
        Assert.Equal("Double-click a project or press Enter to open it.", footer.Text);

        // With no client at all, it cannot be reached, and Retry is offered.
        using LauncherBed offline = new LauncherBed();
        offline.View.ShowSamples(true);
        Assert.Equal(ProjectManagerView.CatalogState.Failed, offline.View.SampleCatalogState);
        Assert.True(offline.View.Content!.FindElement("manager-samples-retry")!.Displayed);
    }

    /// A sample's zip: a project scaffolded in a folder of its own, packed with its manifest at
    /// the archive's root, as the sample packing script writes one.
    /// Setup shows with setup checks alone; its first visit checks, and each line says its state,
    /// what was found, what to do, and a command with Copy; Store Token empties the token field.
    [Fact]
    public void TheSetupTabChecksOnItsFirstVisitAndSaysWhatToDo()
    {
        using (LauncherBed bare = new LauncherBed())
        {
            Assert.Null(bare.View.Setup);
            Assert.False(bare.View.Content!.FindElement("manager-tab-setup")!.Displayed);
            bare.View.ShowSetup();
            Assert.False(bare.View.IsShowingSetup);
        }

        List<string> asked = [];
        using SetupChecks setup = new SetupChecks(new SetupChecksConfig
        {
            Run = (executable, arguments, result) =>
            {
                string line = string.Join(' ', arguments);
                lock (asked)
                {
                    asked.Add(line);
                }

                result.ExitCode = 0;
                result.Output = line switch
                {
                    "--list-sdks" => "11.0.101 [/sdk]\n",
                    "workload list" => "Id   Version\n----------\n\n",
                    _ => string.Empty,
                };
            },
            EditorSettingsPath = CorePath.Join(FileSystem.CurrentDirectory, "no-editor-settings.xml"),
            NugetConfigPath = CorePath.Join(FileSystem.CurrentDirectory, "no-nuget.config"),
            FeedOwner = "DiligentEngine",
            PasswordsEncrypted = false,
        });
        using LauncherBed l = new LauncherBed(0, false, services => services.Setup = setup);
        Assert.True(l.View.Content!.FindElement("manager-tab-setup")!.Displayed);
        l.View.ShowSetup();
        Assert.True(l.View.IsShowingSetup);
        Assert.True(l.View.Content.FindElement("manager-setup-page")!.Displayed);
        Assert.False(l.View.Content.FindElement("manager-projects-page")!.Displayed);
        for (int i = 0; (i < 2000) && (setup.Busy || !setup.Checked); i++)
        {
            l.View.Tick();
            Thread.Sleep(1);
        }

        l.View.Tick();
        l.Drain();
        Node lines = l.View.Content.FindElement("manager-setup-lines")!;
        Assert.Equal(4, lines.ChildCount);
        Assert.True(LauncherBed.HasLabel(lines, ".NET SDK"));
        Assert.True(LauncherBed.HasLabel(lines, "dotnet workload install wasm-tools"));
        Assert.True(LauncherBed.HasLabel(lines, "No feed of the engine's packages is listed."));
        Assert.NotEqual("Checking...",
            ((Label)l.View.Content.FindElement("manager-setup-state")!).Text);

        Button copy = GuiFixtures.ButtonText(lines, "Copy")!;
        Assert.True(copy.HandleActivate());
        Assert.Equal("dotnet workload install wasm-tools", l.Clipboard.Held);

        // Store Token: refused without a user; handed over and emptied with one.
        TextField user = (TextField)l.View.Content.FindElement("manager-setup-feed-user")!;
        TextField token = (TextField)l.View.Content.FindElement("manager-setup-feed-token")!;
        Assert.True(token.IsPassword);
        token.Text = "ghp_secret";
        l.View.Setup!.StoreToken();
        Assert.Equal("ghp_secret", token.Text);
        user.Text = "me";
        l.View.Setup.StoreToken();
        Assert.Equal(string.Empty, token.Text);
        for (int i = 0; (i < 2000) && setup.Busy; i++)
        {
            l.View.Tick();
            Thread.Sleep(1);
        }

        Assert.Contains(asked, a => a.StartsWith("nuget add source", StringComparison.Ordinal));
        Assert.DoesNotContain("ghp_secret", l.View.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEditorsTabShowsOnlyWithAnEditorManager()
    {
        using LauncherBed l = new LauncherBed();
        Assert.Null(l.View.Editors);
        Assert.False(l.View.Content!.FindElement("manager-tab-editors")!.Displayed);
        l.View.ShowEditors();
        Assert.False(l.View.IsShowingEditors);
    }

    [Fact]
    public void TheEditorsTabListsTheEditorsAndRemoveAsksFirst()
    {
        string root = CorePath.Join(FileSystem.CurrentDirectory, "scratch_launcher_editors");
        _ = FileSystem.RemoveDirectoryRecursive(root);
        Assert.True(FileSystem.CreateDirectory(root));
        try
        {
            string folder = CorePath.Join(root, "Unpacked");
            Assert.True(FileSystem.CreateDirectory(folder));
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.InfoFile),
                """{"version": "0.1.0", "label": "beta", "platform": "Linux64"}"""u8).IsOk);
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.ExecutableFile),
                "#!/bin/sh\n"u8).IsOk);
            EditorRegistry registry = new EditorRegistry(CorePath.Join(root, EditorRegistry.FileName));
            Assert.True(registry.Register(folder).IsOk);

            // No client: the releases are not asked, and the tab says so.
            using LauncherBed l = new LauncherBed(0, false, services =>
                services.Editors = new EditorManager(
                    new EditorManagerConfig { EditorsDirectory = CorePath.Join(root, "Editors") },
                    registry, services.Controller));
            Assert.True(l.View.Content!.FindElement("manager-tab-editors")!.Displayed);
            l.View.ShowEditors();
            Assert.True(l.View.IsShowingEditors);
            Assert.True(l.View.Content.FindElement("manager-editors-page")!.Displayed);
            Assert.False(l.View.Content.FindElement("manager-projects-page")!.Displayed);

            Node installed = l.View.Content.FindElement("manager-editors-installed")!;
            Assert.Equal(1, installed.ChildCount);
            Assert.True(LauncherBed.HasLabel(installed, "Editor 0.1.0-beta"));
            Assert.True(LauncherBed.HasLabel(installed, "folder"));

            // The bed's three projects are stamped 0.1.0: they open with it.
            Assert.True(LauncherBed.HasLabel(installed, "Opens First, Second, Gone"));
            Assert.Equal("1 editor",
                ((Label)l.View.Content.FindElement("manager-editors-count")!).Text);
            Assert.False(l.View.Content.FindElement("manager-editors-none")!.Displayed);
            Assert.StartsWith("The releases were not reached",
                ((Label)l.View.Content.FindElement("manager-editors-available-state")!).Text,
                StringComparison.Ordinal);

            // Remove... asks first, naming the projects; Remove unlists it, its files kept.
            Button remove = GuiFixtures.ButtonText(installed, "Remove...")!;
            Assert.True(remove.HandleActivate());
            MessageBox question = l.View.Editors!.Asking!;
            Assert.Contains("First, Second, Gone", question.Message, StringComparison.Ordinal);
            l.View.Editors.Remove(folder);
            question.Close();
            l.Drain();
            Assert.Equal(0, installed.ChildCount);
            Assert.True(l.View.Content.FindElement("manager-editors-none")!.Displayed);
            Assert.True(FileSystem.FileExists(CorePath.Join(folder, EditorInfo.InfoFile)));
            Assert.Null(registry.Pick("0.1.0"));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(root);
        }
    }

    private static byte[] PackedSample(LauncherBed l)
    {
        string folder = CorePath.Join(l.Root, "packed");
        _ = FileSystem.RemoveDirectoryRecursive(folder);
        Assert.True(ProjectScaffold.Create(folder, "Shader Gallery").IsOk);

        string archive = CorePath.Join(l.Root, "sample-Gallery.zip");
        _ = FileSystem.DeleteFile(archive);
        System.IO.Compression.ZipFile.CreateFromDirectory(folder, archive);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(archive, bytes).IsOk);
        _ = FileSystem.RemoveDirectoryRecursive(folder);
        _ = FileSystem.DeleteFile(archive);
        return [.. bytes];
    }

    /// Over the first card, held still, frames passing between the notches (a tooltip's time):
    /// each notch scrolls the grid on, over whatever card comes under the pointer.
    private static void WheelOverCards(LauncherBed l)
    {
        l.View.SetGridView(true);
        l.Drain();
        l.StyleAsTheEditor();

        Node list = l.Projects;
        Node? scroller = l.View.Content!.FindElement("manager-scroll");
        Assert.NotNull(scroller);
        Assert.True(scroller.IsScrollContainer);

        // Every notch has room, so each one checks (the pointer comes over whatever scrolls
        // under it: the missing projects' rows, when the older ones are gone).
        Assert.True(scroller.ScrollRange.Y >= 8 * scroller.ScrollStep);

        Rect card = list.GetChildAt(0)!.ScreenBounds;
        Float2 at = new Float2(card.X + (card.Width * 0.5f), card.Y + (card.Height * 0.4f));
        EventDispatcher d = l.Scene.EventDispatcher;
        _ = d.InjectMouseMove(at);

        float last = scroller.ScrollOffset.Y;
        for (int step = 0; (step < 8) && (last < scroller.ScrollRange.Y); step++)
        {
            _ = d.InjectMouseWheel(at, new Float2(0.0f, -1.0f));
            for (int frame = 0; frame < 30; frame++)
            {
                l.Frame();
            }

            float now = scroller.ScrollOffset.Y;
            Assert.True(now > last, string.Create(CultureInfo.InvariantCulture, $"notch {step}"));
            last = now;
        }
    }

    /// The names of the projects listed, in their order.
    private static List<string> ListedNames(LauncherBed l)
    {
        List<string> names = [];
        Node list = l.Projects;
        for (int i = 0; i < list.ChildCount; i++)
        {
            names.Add(LauncherBed.TextOf(list.GetChildAt(i)!, "manager-name"));
        }

        return names;
    }

    /// The first listed name, else empty.
    private static string FirstName(LauncherBed l)
    {
        List<string> names = ListedNames(l);
        return (names.Count == 0) ? string.Empty : names[0];
    }

    private static int ListedCount(LauncherBed l) => l.Projects.ChildCount;

    /// The bed's view pumped with `server` until `until` holds, about five seconds at most.
    private static void RunUntil(LauncherBed l, LoopbackFiles server, Func<bool> until)
    {
        for (int i = 0; i < 5000; i++)
        {
            if (until())
            {
                break;
            }

            server.Pump();
            l.View.Tick();
            l.Drain();
            Thread.Sleep(1);
        }
    }
}
