namespace Diligent.Editor.App.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Image.IO;
using Diligent.Pipeline.Core;
using Xunit;
using Button = Diligent.GUI.Button;
using CorePath = Diligent.Core.IO.Path;
using Panel = Diligent.GUI.Panel;

/// The Project page over its markup (Data/Editor/ProjectHome.xml): the project's name and summary
/// (location, engine version, the settings carrying a [SettingSummary] with an asset shown by its
/// name, an unset one by its empty text, a missing one in the warning colour, and the window),
/// its buttons, the scenes (the assets of the default scene setting's type) as cards that open
/// them with the default one marked, a project with no scenes, and the page filled again when the
/// settings are marked changed, when a cook lands and when the thumbnail changes. The Project
/// panel shows it while a project is open, the welcome after.
public class ProjectHomeTests
{
    private const string SceneType = "Diligent.Scene.Resource.SceneDocument";

    [Fact]
    public void TheSummaryTheButtonsAndTheScenesAsCardsThatOpenThem()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_project_home");
        try
        {
            using EditorProject project = MakeProject(dir);
            Instance? docks = project.SourceDb.RootGroup.GetInstance("Docks");
            Instance? arrival = project.SourceDb.RootGroup.GetInstance("Arrival");
            Assert.NotNull(docks);
            Assert.NotNull(arrival);

            // An input map no asset is: missing.
            project.Settings.DefaultInputMapId = Guid.NewGuid();

            EditorContext context = new EditorContext();
            context.SetProject(project);

            Node? content = LoadHome();
            Assert.NotNull(content);

            ProjectHomeView home = new ProjectHomeView(context, null, content);
            List<Guid> opened = [];
            string shown = string.Empty;
            int settingsOpened = 0;
            int scenesMade = 0;
            home.SetOnOpenAsset(opened.Add);
            home.SetOnShowFolder(folder => shown = folder);
            home.SetOnProjectSettings(() => settingsOpened++);
            home.SetOnNewScene(() => scenesMade++);

            Label? name = content.FindElement("home-name") as Label;
            Assert.NotNull(name);
            Assert.Equal("Harbour", name.Text);

            // The summary: where it is, its engine, the settings marked for it (in declaration
            // order), and the window; no others.
            IReadOnlyList<string> rows = home.SummaryRows;
            Assert.Equal(7, rows.Count);
            Assert.StartsWith("Location: ", rows[0], StringComparison.Ordinal);
            Assert.Equal(
                string.Create(CultureInfo.InvariantCulture,
                    $"Engine version: {project.Settings.EngineVersion}"),
                rows[1]);
            Assert.Equal("Default scene: Docks", rows[2]);
            Assert.Equal("Input map: (missing)", rows[3]);
            Assert.Equal("Run behavior: (none)", rows[4]);
            Assert.StartsWith("UI font: ", rows[5], StringComparison.Ordinal);
            Assert.Equal("Window: 1280 × 720, windowed", rows[6]);
            Assert.DoesNotContain("Default bus layout: (built-in)", rows);

            // An asset the project holds, a link to it; one it does not, in the warning colour;
            // an unset one by its empty text.
            Button? defaultScene = ValueOf(content, "Default scene") as Button;
            Assert.NotNull(defaultScene);
            Assert.True(defaultScene.HasClass("link"));
            Assert.Equal("Docks", defaultScene.Text);

            Label? missing = ValueOf(content, "Input map") as Label;
            Assert.NotNull(missing);
            Assert.True(missing.HasClass("missing"));

            Label? unset = ValueOf(content, "Run behavior") as Label;
            Assert.NotNull(unset);
            Assert.True(unset.HasClass("dim"));
            Assert.False(unset.HasClass("missing"));

            // Its buttons.
            Assert.True(((Button)content.FindElement("home-show-folder")!).HandleActivate());
            Assert.Equal(project.Directory, shown);
            Assert.True(((Button)content.FindElement("home-settings")!).HandleActivate());
            Assert.Equal(1, settingsOpened);

            Button newScene = (Button)content.FindElement("home-new-scene")!;
            Assert.True(newScene.Displayed);
            Assert.True(newScene.HandleActivate());
            Assert.Equal(1, scenesMade);
            Assert.False(content.FindElement("home-no-scenes")!.Displayed);

            // A card per scene, in the asset tree's order (by name); each opens its scene, and
            // the default one is marked. With no thumbnail service, each shows the scene type's
            // icon.
            Assert.Equal(2, home.Scenes.Count);
            Assert.Equal(arrival.Id, home.Scenes[0]);
            Assert.Equal(docks.Id, home.Scenes[1]);
            Assert.Equal("2", ((Label)content.FindElement("home-scene-count")!).Text);

            Node? grid = content.FindElement("home-scenes");
            Assert.NotNull(grid);
            Assert.Equal(2, grid.ChildCount);

            Button? first = grid.GetChildAt(0) as Button;
            Assert.NotNull(first);
            Assert.True(first.HandleActivate());
            Assert.Single(opened);
            Assert.Equal(arrival.Id, opened[0]);
            Assert.False(Marked(grid.GetChildAt(0)!));
            Assert.True(Marked(grid.GetChildAt(1)!));
            Assert.Equal(0, home.ThumbnailsShown);

            // A change to the settings shows at the next refresh, once marked.
            project.Settings.DefaultSceneId = arrival.Id;
            home.Refresh();
            Assert.Contains("Default scene: Docks", home.SummaryRows);
            home.MarkChanged();
            home.Refresh();
            Assert.Contains("Default scene: Arrival", home.SummaryRows);
            Assert.True(Marked(grid.GetChildAt(0)!));

            // Without a project, nothing to show.
            context.SetProject(null);
            home.Rebuild();
            Assert.Empty(home.Scenes);
            Assert.Empty(home.SummaryRows);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A project with no scenes shows a note with its own New Scene, in place of the cards.
    [Fact]
    public void AProjectWithNoScenesShowsANoteWithNewScene()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_project_home_empty");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "Harbour").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            context.SetProject(project);

            Node? content = LoadHome();
            Assert.NotNull(content);

            ProjectHomeView home = new ProjectHomeView(context, null, content);
            int scenesMade = 0;
            home.SetOnNewScene(() => scenesMade++);

            Assert.Empty(home.Scenes);
            Assert.Contains("Default scene: (none)", home.SummaryRows);
            Assert.Equal("0", ((Label)content.FindElement("home-scene-count")!).Text);
            Assert.True(content.FindElement("home-no-scenes")!.Displayed);
            Assert.False(content.FindElement("home-scenes")!.Displayed);

            // The note has its own.
            Assert.False(content.FindElement("home-new-scene")!.Displayed);
            Assert.True(((Button)content.FindElement("home-first-scene")!).HandleActivate());
            Assert.Equal(1, scenesMade);
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A cook that lands fills the page again (a new scene listed), as does a new thumbnail (the
    /// initial's tile giving way to the picture); neither marked changed.
    [Fact]
    public void ACookThatLandsOrANewThumbnailFillsItAgain()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_project_home_refill");
        try
        {
            using EditorProject project = MakeProject(dir);
            EditorContext context = new EditorContext();
            context.SetProject(project);

            // Nothing buildable: an empty plan.
            BuilderRegistry builders = new BuilderRegistry();
            EditorCookService cook = new EditorCookService();
            cook.Initialize(project, builders);

            Node? content = LoadHome();
            Assert.NotNull(content);

            ProjectHomeView home = new ProjectHomeView(context, cook, content);
            Assert.Equal(2, home.Scenes.Count);

            Node? slot = content.FindElement("home-picture");
            Assert.NotNull(slot);
            Assert.Equal(1, slot.ChildCount);

            Panel? tile = slot.GetChildAt(0) as Panel;
            Assert.NotNull(tile);
            Assert.True(tile.HasClass("project-initial"));
            Assert.True(tile.HasClass("home-picture"));

            Label? initial = tile.GetChildAt(0) as Label;
            Assert.NotNull(initial);
            Assert.Equal("H", initial.Text);

            // A scene added: not shown until the cook lands.
            Assert.NotNull(project.SourceDb.RootGroup.CreateInstance("Beacon", SceneType));
            home.Refresh();
            Assert.Equal(2, home.Scenes.Count);
            cook.RequestCook(false);

            Stopwatch watch = Stopwatch.StartNew();
            while (((cook.Revision == 0) || !cook.IsIdle) && (watch.ElapsedMilliseconds < 60000))
            {
                cook.Update();
                Thread.Sleep(1);
            }

            Assert.Equal(1ul, cook.Revision);
            home.Refresh();
            Assert.Equal(3, home.Scenes.Count);
            Assert.Equal(3, content.FindElement("home-scenes")!.ChildCount);

            // A thumbnail written: the picture shows it at the next refresh.
            string thumbnail = ProjectScaffold.ThumbnailPath(project.Directory);
            _ = FileSystem.CreateDirectory(new string(CorePath.Parent(thumbnail)));
            Diligent.Image.Image picture = new Diligent.Image.Image(4, 4, Diligent.Image.PixelFormat.RGBA8);
            Assert.True(ImageIO.SaveImage(picture, thumbnail, ImageFileFormat.PNG).IsOk);
            home.Refresh();
            Assert.Equal(1, slot.ChildCount);

            GUI.Image? pictureShown = slot.GetChildAt(0) as GUI.Image;
            Assert.NotNull(pictureShown);
            Assert.True(pictureShown.HasClass("project-picture"));
            Assert.True(pictureShown.HasClass("home-picture"));
            Assert.NotNull(pictureShown.Drawable);

            cook.Shutdown();
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// The Project panel shows the page while a project is open, over the session's hooks as the
    /// application gives them, and the welcome again once it closes.
    [Fact]
    public void TheProjectPanelShowsThePageWhileAProjectIsOpenAndTheWelcomeAfter()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_project_home_panel");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "Harbour").IsOk);
            EditorAppSerializables.RegisterEditorProjectSettingsTypes();

            using DockBed bed = new DockBed();
            Node? holder = bed.Dock.Controller.Content(EditorDock.PanelProject);
            Assert.NotNull(holder);
            Assert.Equal(1, holder.ChildCount);
            Assert.Same(bed.Welcome, holder.GetChildAt(0));

            EditorContext context = new EditorContext();
            BuilderRegistry builders = new BuilderRegistry();
            EditorCookService cook = new EditorCookService();
            ThumbnailService thumbnails = new ThumbnailService();
            ProjectHomeView? home = null;

            EditorSessionServices services = new EditorSessionServices
            {
                Context = context,
                Cook = cook,
                Builders = builders,
                Thumbnails = thumbnails,
            };

            // As the application's hooks do.
            services.OnOpened = project =>
            {
                home = new ProjectHomeView(context, cook, LoadHome());
                bed.Dock.SetProjectContent(home.Content);
            };

            services.OnClosing = () =>
            {
                bed.Dock.SetProjectContent(null);
                home = null;
            };

            using EditorSession session = new EditorSession(services);
            Assert.True(session.Open(dir));
            Assert.NotNull(home);
            Assert.Equal(1, holder.ChildCount);
            Assert.Same(home.Content, holder.GetChildAt(0));
            Assert.Null(bed.Welcome.Parent);

            Label? name = home.Content!.FindElement("home-name") as Label;
            Assert.NotNull(name);
            Assert.Equal("Harbour", name.Text);

            session.Close();
            Assert.Null(home);
            Assert.Equal(1, holder.ChildCount);
            Assert.Same(bed.Welcome, holder.GetChildAt(0));
            cook.Shutdown();
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// The page's frame, read from the repository's Data with the GUI's elements.
    private static Node? LoadHome() => MarkupFixtures.LoadMarkup(ProjectHomeView.MarkupPath);

    /// A scratch project named Harbour with the scenes Docks (the default) and Arrival, and an
    /// asset of another type.
    private static EditorProject MakeProject(string dir)
    {
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        Assert.True(EditorProject.Create(dir, "Harbour").IsOk);

        EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);

        Instance? docks = project.SourceDb.RootGroup.CreateInstance("Docks", SceneType);
        Assert.NotNull(docks);
        Assert.NotNull(project.SourceDb.RootGroup.CreateInstance("Arrival", SceneType));

        // An asset of another type is not a scene.
        Assert.NotNull(project.SourceDb.RootGroup.CreateInstance("Controls",
            "Diligent.Input.Pipeline.InputMapAsset"));
        project.Settings.DefaultSceneId = docks.Id;
        return project;
    }

    /// The value beside the summary row labelled `label`; null when no row is.
    private static Node? ValueOf(Node content, string label)
    {
        Node? summary = content.FindElement("home-summary");
        Assert.NotNull(summary);
        for (int i = 0; i < summary.ChildCount; i++)
        {
            Node row = summary.GetChildAt(i)!;
            if ((row.ChildCount == 2) && (row.GetChildAt(0) is Label name)
                && (name.Text == label))
            {
                return row.GetChildAt(1);
            }
        }

        return null;
    }

    /// Whether a card's picture carries the Default badge.
    private static bool Marked(Node card)
    {
        Node picture = card.GetChildAt(0)!;
        for (int i = 0; i < picture.ChildCount; i++)
        {
            if ((picture.GetChildAt(i) is Label label) && (label.Text == "Default"))
            {
                return true;
            }
        }

        return false;
    }
}
