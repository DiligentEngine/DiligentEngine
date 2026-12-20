using System;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Xunit;
using Button = Diligent.GUI.Button;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// The project manager's part of the application, headless: a real EditorSession over the real
/// cook, job and thumbnail services (its registry never written to the user data: no
/// UserSettings), the pages and the GUI of a PagesBed, the screen the window would show kept
/// here. The manager shows over the window and its Open opens at the next drain, the frame back;
/// a folder with no project is said; a project another engine saved asks first (a newer one's
/// Cancel and Open Anyway, its stamp kept; an older one's Open Without Backup and Back Up and
/// Open, stamped with this engine, the backup beside the manifest); New Project makes the project
/// with the starter content and opens it, a folder that is a project already refused; Close
/// Project asks about the unsaved pages (Cancel stays), then closes the project and shows the
/// manager, and does nothing with no project.
public class ProjectManagerModeTests
{
    [Fact]
    public void TheManagerShowsOverTheWindowItsOpenOpensAtTheNextDrainTheFrameBackAFolderWithNoProjectIsSaid()
    {
        using ModeBed bed = new ModeBed("scratch_manager_mode_open");
        string dir = bed.MadeProject("Harbour", "Harbour");
        bed.Projects.NoteOpened(dir, "Harbour", EngineVersion.Version);
        bed.Mode.Enter();
        Assert.True(bed.ShowsManager);

        // Said once it shows.
        Assert.Equal(1, bed.Shows);
        Assert.Equal(1, bed.Mode.View!.ShownCount);

        Button? open = GuiFixtures.ButtonText(bed.Mode.View.Content!, "Open");
        Assert.NotNull(open);
        Assert.True(open.HandleActivate());

        // Not inside the click.
        Assert.Null(bed.Session.Project);
        bed.Drain();
        Assert.NotNull(bed.Session.Project);
        Assert.True(ProjectFixtures.SamePath(dir, bed.Session.Project.Directory));

        // The frame back.
        Assert.Null(bed.Shown);

        bed.Session.Close();
        bed.Mode.Enter();
        Assert.True(bed.ShowsManager);
        Assert.Equal(2, bed.Shows);

        bed.Mode.OpenFrom(CorePath.Join(bed.Dir, "Nowhere"));
        Assert.Equal("Not a project (no Project.xml there).", bed.Mode.View.Status);
        Assert.Null(bed.Session.Project);
        Assert.True(bed.ShowsManager);

        // Shown again, its status line starts empty.
        bed.Mode.Enter();
        Assert.Equal(string.Empty, bed.Mode.View.Status);
    }

    [Fact]
    public void AProjectAnotherEngineSavedAsksFirstEachOfItsAnswersDoingWhatItSays()
    {
        using ModeBed bed = new ModeBed("scratch_manager_mode_engines");
        string dir = bed.MadeProject("Old", "Old");
        string newer = string.Create(CultureInfo.InvariantCulture,
            $"{EngineVersion.Major + 1}.0.0");
        const string Older = "0.0.1";
        string manifest = CorePath.Join(dir, ProjectLayout.ManifestFile);
        string backup = string.Create(CultureInfo.InvariantCulture, $"{manifest}.{Older}.bak");
        bed.Mode.Enter();

        // A newer engine's: Cancel stays, Open Anyway opens with its stamp kept.
        ProjectFixtures.Stamp(dir, newer);
        bed.Mode.OpenFrom(dir);

        MessageBox question = bed.Question();
        Assert.Equal("Project from a newer engine", question.Title);
        Assert.Equal(2, question.ButtonCount);
        Assert.Null(PagesBed.ButtonNamed(question, "Open Without Backup"));
        Assert.True(PagesBed.ButtonNamed(question, "Cancel")!.HandleActivate());
        bed.Drain();
        Assert.Null(bed.Session.Project);
        Assert.True(bed.ShowsManager);

        bed.Mode.OpenFrom(dir);
        question = bed.Question();
        Assert.True(PagesBed.ButtonNamed(question, "Open Anyway")!.HandleActivate());

        // Not inside the click.
        Assert.Null(bed.Session.Project);
        bed.Drain();
        Assert.NotNull(bed.Session.Project);
        Assert.Null(bed.Shown);
        Assert.Equal(newer, ModeBed.StampOf(dir));
        bed.Session.Close();
        bed.Mode.Enter();

        // An older engine's: Open Without Backup opens and stamps it, no backup made.
        ProjectFixtures.Stamp(dir, Older);
        bed.Mode.OpenFrom(dir);
        question = bed.Question();
        Assert.Equal("Open with this engine version?", question.Title);
        Assert.Equal(3, question.ButtonCount);
        Assert.Null(PagesBed.ButtonNamed(question, "Open Anyway"));
        Assert.True(PagesBed.ButtonNamed(question, "Open Without Backup")!.HandleActivate());
        bed.Drain();
        Assert.NotNull(bed.Session.Project);
        Assert.Equal(EngineVersion.Version, ModeBed.StampOf(dir));
        Assert.False(FileSystem.FileExists(backup));
        bed.Session.Close();
        bed.Mode.Enter();

        // A backup that cannot be written (a folder where it would go): not opened, and said.
        ProjectFixtures.Stamp(dir, Older);
        Assert.True(FileSystem.CreateDirectory(backup));
        bed.Mode.OpenFrom(dir);
        question = bed.Question();
        Assert.True(PagesBed.ButtonNamed(question, "Back Up and Open")!.HandleActivate());
        bed.Drain();
        Assert.Null(bed.Session.Project);
        Assert.Equal("The backup FAILED: not opening.", bed.Mode.View!.Status);
        Assert.Equal(Older, ModeBed.StampOf(dir));
        Assert.True(FileSystem.RemoveDirectoryRecursive(backup));

        // Back Up and Open: the manifest backed up beside it first, then the same.
        bed.Mode.OpenFrom(dir);
        question = bed.Question();
        Assert.True(PagesBed.ButtonNamed(question, "Back Up and Open")!.HandleActivate());
        bed.Drain();
        Assert.NotNull(bed.Session.Project);
        Assert.True(FileSystem.FileExists(backup));
        Assert.Equal(EngineVersion.Version, ModeBed.StampOf(dir));
    }

    [Fact]
    public void NewProjectMakesItWithTheStarterContentAndOpensItAFolderThatIsAProjectAlreadyIsRefused()
    {
        using ModeBed bed = new ModeBed("scratch_manager_mode_create");
        bed.Mode.Enter();

        // New Project starts at the last location (else the home folder): the scratch folder
        // here.
        bed.Projects.SetLastLocation(bed.Dir);

        ProjectManagerView view = bed.Mode.View!;
        view.ShowCreateDialog();
        bed.Pages.Root.UpdateLayout();

        Window? dialog = view.CreateDialog;
        Assert.NotNull(dialog);

        EventDispatcher d = bed.Pages.Root.EventDispatcher;
        ((TextField)dialog.FindElement("new-project-name")!).RequestFocus();
        _ = d.InjectText("Harbour");

        // The languages this editor links. The Beef checked AngelScript by default and the case
        // unchecked it; the port's default list is empty with the no scripting decision, so none
        // is checked and the project is made with none either way.
        if (dialog.FindElement("new-project-language-angelscript") is CheckBox angelscript)
        {
            Assert.False(angelscript.Checked);
        }

        Assert.True(((Button)dialog.FindElement("new-project-create")!).HandleActivate());

        // Not inside the click.
        Assert.Null(bed.Session.Project);
        bed.Drain();

        string made = CorePath.Join(bed.Dir, "Harbour");
        Assert.NotNull(bed.Session.Project);
        Assert.True(ProjectFixtures.SamePath(made, bed.Session.Project.Directory));
        Assert.Equal("Harbour", bed.Session.Project.Name);
        Assert.Null(bed.Session.Project.Settings.FindPlugin("angelscript"));

        // The starter content, once; the frame back.
        Assert.Equal(1, bed.Seeds);
        Assert.Null(bed.Shown);

        // Its folder is a project now: refused, nothing opened or seeded.
        bed.Session.Close();
        bed.Mode.Enter();
        bed.Mode.CreateFrom(made, "Again", ProjectScaffold.NewProjectLanguages);
        Assert.Equal("That folder is a project already: Open Folder opens it.", view.Status);
        Assert.Null(bed.Session.Project);
        Assert.Equal(1, bed.Seeds);
        Assert.True(bed.ShowsManager);
    }

    [Fact]
    public void CloseProjectAsksAboutTheUnsavedPagesThenClosesItAndShowsTheManager()
    {
        using ModeBed bed = new ModeBed("scratch_manager_mode_close");

        // No project: nothing to close, nothing asked.
        bed.Mode.CloseProject();
        bed.Drain();
        Assert.Null(PagesBed.FindBox(bed.Pages.Root));
        Assert.Null(bed.Shown);

        string dir = bed.MadeProject("Harbour", "Harbour");
        Assert.True(bed.Mode.OpenProject(dir));

        PagesTestPage? page = (PagesTestPage?)bed.Pages.Pages!.Open(bed.Pages.One);
        Assert.NotNull(page);
        page.MarkDirty();

        bed.Mode.CloseProject();
        MessageBox question = bed.Question();
        Assert.Equal("Unsaved changes", question.Title);
        Assert.NotNull(PagesBed.ButtonNamed(question, "Save All and Close"));
        Assert.True(PagesBed.ButtonNamed(question, "Cancel")!.HandleActivate());
        bed.Drain();
        Assert.NotNull(bed.Session.Project);
        Assert.Null(bed.Shown);

        bed.Mode.CloseProject();
        question = bed.Question();
        Assert.True(PagesBed.ButtonNamed(question, "Close Without Saving")!.HandleActivate());

        // Not inside the click.
        Assert.NotNull(bed.Session.Project);
        bed.Drain();
        Assert.Null(bed.Session.Project);
        Assert.True(bed.ShowsManager);
        Assert.Equal(0, page.Saves);
        Assert.Equal(1, bed.Mode.View!.ShownCount);

        // Save All and Close saves first; nothing unsaved closes with no question.
        Assert.True(bed.Mode.OpenProject(dir));
        Assert.Null(bed.Shown);
        bed.Mode.CloseProject();
        question = bed.Question();
        Assert.True(PagesBed.ButtonNamed(question, "Save All and Close")!.HandleActivate());
        Assert.Equal(1, page.Saves);
        bed.Drain();
        Assert.Null(bed.Session.Project);
        Assert.True(bed.ShowsManager);

        Assert.True(bed.Mode.OpenProject(dir));
        bed.Mode.CloseProject();
        Assert.Null(PagesBed.FindBox(bed.Pages.Root));
        bed.Drain();
        Assert.Null(bed.Session.Project);
        Assert.True(bed.ShowsManager);
    }

    /// The manager's part over a real session, the pages' bed for its GUI and pages, and the
    /// screen the window would show kept here.
    private sealed class ModeBed : IDisposable
    {
        private Node? m_shown;

        internal ModeBed(string leaf)
        {
            EditorAppSerializables.RegisterEditorProjectSettingsTypes();

            Dir = CorePath.Join(FileSystem.CurrentDirectory, leaf);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(FileSystem.CreateDirectory(Dir));

            Projects = new ProjectManagerController(Registry);
            Session = new EditorSession(new EditorSessionServices
            {
                Context = Context,
                Cook = Cook,
                Builders = Builders,
                Thumbnails = Thumbnails,
                Projects = Projects,
                SeedNewProject = (context, project) => Seeds++,
            });

            Pages = new PagesBed(CorePath.Join(Dir, "Pages"));
            Mode = new ProjectManagerMode(new ProjectManagerModeServices
            {
                Projects = Projects,
                Session = Session,
                Pages = Pages.Pages,
                Root = () => Pages.Root,
                ShowScreen = Show,
                LoadMarkup = MarkupFixtures.LoadMarkup,
                StoreChanged = () => StoreSaves++,
                Shown = () => Shows++,
            });
        }

        internal string Dir { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry Builders { get; } = new BuilderRegistry();

        internal EditorCookService Cook { get; } = new EditorCookService();

        internal ThumbnailService Thumbnails { get; } = new ThumbnailService();

        /// The user's project registry, never written to the user data.
        internal SettingsStore Registry { get; } = new SettingsStore();

        internal ProjectManagerController Projects { get; }

        internal EditorSession Session { get; }

        internal PagesBed Pages { get; }

        internal ProjectManagerMode Mode { get; }

        /// The screen over the window; null: the frame.
        internal Node? Shown => m_shown;

        internal int Seeds { get; private set; }

        internal int StoreSaves { get; private set; }

        /// How often the manager said it showed (the application's MCP host then serves it).
        internal int Shows { get; private set; }

        internal bool ShowsManager => (m_shown != null) && (Mode.View != null)
            && ReferenceEquals(m_shown, Mode.View.Content);

        internal static string StampOf(string directory)
        {
            ProjectSettings probed = new ProjectSettings();
            Assert.True(ProjectRegistry.ProbeProject(directory, probed).IsOk);
            return probed.EngineVersion;
        }

        /// As EditorWindow.ShowScreen: the screen over the window in place of the frame.
        internal void Show(Node? screen)
        {
            m_shown?.RemoveFromParent();
            m_shown = screen;
            if (m_shown != null)
            {
                Pages.Root.AddChild(m_shown);
            }
        }

        /// The GUI's next drain: what a click asked for happens.
        internal void Drain() => Pages.Root.MutationQueue!.Drain();

        /// A project named `name` made in the scratch folder `leaf`.
        internal string MadeProject(string leaf, string name)
        {
            string dir = CorePath.Join(Dir, leaf);
            Assert.True(EditorProject.Create(dir, name).IsOk);
            return dir;
        }

        /// The question open over the GUI (asserted that one is).
        internal MessageBox Question()
        {
            Pages.Root.UpdateLayout();
            MessageBox? question = PagesBed.FindBox(Pages.Root);
            Assert.True(question != null, "it asks");
            return question;
        }

        public void Dispose()
        {
            Show(null);
            Mode.Detach();

            // The project closed while the cook it shuts down lives.
            Session.Dispose();
            Cook.Shutdown();
            Pages.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
