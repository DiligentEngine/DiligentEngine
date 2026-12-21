using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Xunit;
using Button = Diligent.GUI.Button;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.ProjectManager.Tests;

/// The manager's behaviour against a host that records what it was asked, over a GUI of its own
/// and the editors listed in a scratch registry: a folder with no project is not handed on; a
/// project opens in the editor of its version; with none of its version listed it asks (Cancel,
/// Show Editors, or Open in the newest), and opening in another version's editor asks as the
/// engines' gate does (a newer engine's project Open Anyway, its stamp kept; an older one's Open
/// Without Backup and Back Up and Open, the editor asked to stamp it); with no editor listed, it
/// says so; one that will not open says so; New Project refuses a folder that holds a project,
/// makes the game from the chosen editor's template (the newest listed when none is chosen) and
/// hands it to that editor, and says why when nothing was made.
public sealed class ProjectManagerAppTests
{
    [Fact]
    public void AFolderWithNoProjectIsNotHandedToTheHost()
    {
        using HostBed bed = new HostBed("scratch_manager_app_none");
        _ = bed.Editor("Current", EngineVersion.Version);
        bed.App.OpenFrom(CorePath.Join(bed.Root, "Nothing"));
        Assert.Empty(bed.Opened);
        Assert.Equal("Not a project (no Project.xml there).", bed.App.View!.Status);
    }

    [Fact]
    public void AProjectOpensInTheEditorOfItsVersion()
    {
        using HostBed bed = new HostBed("scratch_manager_app_open");
        string current = bed.Editor("Current", EngineVersion.Version);
        string later = bed.Editor("Later", "9.0.0");
        string project = bed.Project("Harbour");

        bed.App.OpenFrom(project);
        Assert.Equal([(project, current, false)], bed.Opened);

        ProjectFixtures.Stamp(project, "9.0.0");
        bed.App.OpenFrom(project);
        Assert.Equal((project, later, false), bed.Opened[^1]);
        Assert.Null(bed.App.Asking);
    }

    [Fact]
    public void WithNoEditorListedNothingOpensAndItSaysSo()
    {
        using HostBed bed = new HostBed("scratch_manager_app_no_editor");
        string project = bed.Project("Harbour");
        bed.App.OpenFrom(project);
        Assert.Empty(bed.Opened);
        Assert.Null(bed.App.Asking);
        Assert.Equal("No editor is listed: install one on the Editors tab.",
            bed.App.View!.Status);
    }

    [Fact]
    public void AProjectNoListedEditorMatchesAsksAndEachAnswerDoesWhatItSays()
    {
        using HostBed bed = new HostBed("scratch_manager_app_not_listed");
        _ = bed.Editor("Middle", "0.2.0");
        string newest = bed.Editor("Newest", "0.3.0");
        string project = bed.Project("Old");
        const string Older = "0.0.1";
        ProjectFixtures.Stamp(project, Older);
        string manifest = CorePath.Join(project, ProjectLayout.ManifestFile);
        string backup = string.Create(CultureInfo.InvariantCulture, $"{manifest}.{Older}.bak");

        // Cancel: nothing.
        bed.App.OpenFrom(project);
        MessageBox question = bed.App.Asking!;
        Assert.Equal("Engine 0.0.1 is not installed", question.Title);
        Assert.Equal(3, question.ButtonCount);
        Assert.True(Named(question, "Cancel").HandleActivate());
        bed.Drain();
        Assert.Empty(bed.Opened);

        // Show Editors: nothing opens.
        bed.App.OpenFrom(project);
        Assert.True(Named(bed.App.Asking!, "Show Editors").HandleActivate());
        bed.Drain();
        Assert.Empty(bed.Opened);

        // Open in the newest: an older engine's project then asks whether to back it up.
        bed.App.OpenFrom(project);
        Assert.True(OpenIn(bed.App.Asking!).HandleActivate());

        // Not inside the click.
        Assert.Null(bed.App.Asking);
        bed.Drain();
        question = bed.App.Asking!;
        Assert.Equal("Open with this engine version?", question.Title);
        Assert.Contains("0.3.0", question.Message, StringComparison.Ordinal);
        Assert.True(Named(question, "Open Without Backup").HandleActivate());
        bed.Drain();
        Assert.Equal([(project, newest, true)], bed.Opened);
        Assert.False(FileSystem.FileExists(backup));

        // Back Up and Open: the manifest backed up beside it first.
        bed.App.OpenFrom(project);
        Assert.True(OpenIn(bed.App.Asking!).HandleActivate());
        bed.Drain();
        Assert.True(Named(bed.App.Asking!, "Back Up and Open").HandleActivate());
        bed.Drain();
        Assert.Equal((project, newest, true), bed.Opened[^1]);
        Assert.True(FileSystem.FileExists(backup));

        // A newer engine's than any listed: Open Anyway, its stamp kept.
        ProjectFixtures.Stamp(project, "5.0.0");
        bed.App.OpenFrom(project);
        Assert.True(OpenIn(bed.App.Asking!).HandleActivate());
        bed.Drain();
        question = bed.App.Asking!;
        Assert.Equal("Project from a newer engine", question.Title);
        Assert.True(Named(question, "Open Anyway").HandleActivate());
        bed.Drain();
        Assert.Equal((project, newest, false), bed.Opened[^1]);
        Assert.Equal(3, bed.Opened.Count);
    }

    [Fact]
    public void AProjectThatDoesNotOpenIsSaidNotTo()
    {
        using HostBed bed = new HostBed("scratch_manager_app_fails") { Opens = false };
        _ = bed.Editor("Current", EngineVersion.Version);
        string project = bed.Project("Broken");

        bed.App.OpenFrom(project);
        Assert.Single(bed.Opened);
        Assert.StartsWith("The project in ", bed.App.View!.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void NewProjectMakesTheGameFromTheChosenEditorsTemplateAndOpensItThere()
    {
        using HostBed bed = new HostBed("scratch_manager_app_create");
        string older = bed.Editor("Older", "0.1.0", true, "0.1.0-dev.12");
        string newest = bed.Editor("Newest", "0.2.0", true);
        string existing = bed.Project("There");

        // A folder that is a project already: refused.
        bed.App.CreateFrom(existing, "There", string.Empty);
        Assert.Empty(bed.Created);
        Assert.Equal("That folder is a project already: Open Folder opens it.",
            bed.App.View!.Status);

        // None chosen: the newest. A location that is not there yet is made first.
        string made = CorePath.Join(CorePath.Join(bed.Root, "Games"), "Meadow");
        bed.App.CreateFrom(made, "Meadow", string.Empty);
        Assert.Equal([(made, newest)], bed.Created);
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(made, settings).IsOk);
        Assert.Equal("Meadow", settings.Name);
        Assert.Equal("0.2.0", settings.EngineVersion);
        Assert.True(FileSystem.FileExists(CorePath.Join(made, "Meadow.slnx")));
        Assert.Contains("<DiligentVersion>0.2.0</DiligentVersion>",
            ReadText(CorePath.Join(made, "Directory.Packages.props")), StringComparison.Ordinal);

        // The one chosen.
        string chosen = CorePath.Join(bed.Root, "Quay");
        bed.App.CreateFrom(chosen, "Quay", older);
        Assert.Equal((chosen, older), bed.Created[^1]);
        Assert.True(ProjectRegistry.ProbeProject(chosen, settings).IsOk);
        Assert.Equal("0.1.0", settings.EngineVersion);

        // A dev release's packages carry their own version: the game names that one.
        Assert.Contains("<DiligentVersion>0.1.0-dev.12</DiligentVersion>",
            ReadText(CorePath.Join(chosen, "Directory.Packages.props")), StringComparison.Ordinal);
    }

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk);
        return Encoding.UTF8.GetString([.. bytes]);
    }

    [Fact]
    public void NewProjectSaysWhyNothingWasMade()
    {
        using HostBed bed = new HostBed("scratch_manager_app_create_refused");
        string target = CorePath.Join(bed.Root, "Meadow");

        // No editor listed.
        bed.App.CreateFrom(target, "Meadow", string.Empty);
        Assert.Equal("No editor is listed: install one on the Editors tab.",
            bed.App.View!.Status);

        // An editor with no template.
        _ = bed.Editor("Bare", "0.2.0");
        bed.App.CreateFrom(target, "Meadow", string.Empty);
        Assert.StartsWith("Editor 0.2.0 carries no game template", bed.App.View.Status,
            StringComparison.Ordinal);

        // A folder holding a file the template would write.
        _ = bed.Editor("Full", "0.3.0", true);
        Assert.True(FileSystem.CreateDirectory(target));
        Assert.True(FileSystem.WriteFile(CorePath.Join(target, "Meadow.slnx"), "mine"u8).IsOk);
        bed.App.CreateFrom(target, "Meadow", string.Empty);
        Assert.Equal(
            "The folder holds files of the same names as the template's: nothing was made.",
            bed.App.View.Status);
        Assert.Empty(bed.Created);
    }

    private static Button Named(MessageBox question, string text)
    {
        for (int i = 0; i < question.ButtonCount; i++)
        {
            if (question.ButtonAt(i)!.Text == text)
            {
                return question.ButtonAt(i)!;
            }
        }

        Assert.Fail($"no {text} button");
        return null!;
    }

    /// The question's Open in (the newest editor) button.
    private static Button OpenIn(MessageBox question)
    {
        for (int i = 0; i < question.ButtonCount; i++)
        {
            if (question.ButtonAt(i)!.Text.StartsWith("Open in ", StringComparison.Ordinal))
            {
                return question.ButtonAt(i)!;
            }
        }

        Assert.Fail("no Open in button");
        return null!;
    }

    /// The app over a GUI and a host that records Open and Create, in a scratch folder of its own
    /// with a registry of editors there.
    private sealed class HostBed : IDisposable
    {
        private readonly SceneRoot m_scene = GuiFixtures.NewScene(1280.0f, 800.0f);

        public HostBed(string name)
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            Assert.True(FileSystem.CreateDirectory(Root));
            Registry = new EditorRegistry(CorePath.Join(Root, EditorRegistry.FileName));
            ProjectManagerAppServices services = new ProjectManagerAppServices
            {
                Projects = new ProjectManagerController(new SettingsStore()),
                Registry = Registry,
                Root = () => m_scene,
                ShowScreen = screen =>
                {
                    if ((screen != null) && (screen.Parent == null))
                    {
                        m_scene.AddChild(screen);
                    }
                },
                LoadMarkup = MarkupFixtures.LoadMarkup,
                Open = (directory, editor, restamp) =>
                {
                    Opened.Add((directory, editor.Root, restamp));
                    return Opens;
                },
                Create = (directory, editor) =>
                {
                    Created.Add((directory, editor.Root));
                    return true;
                },
            };
            App = new ProjectManagerApp(services);
            App.Enter();
        }

        public string Root { get; }

        public EditorRegistry Registry { get; }

        public ProjectManagerApp App { get; }

        /// What Open answers.
        public bool Opens { get; init; } = true;

        public List<(string Directory, string Editor, bool Restamp)> Opened { get; } = [];

        public List<(string Directory, string Editor)> Created { get; } = [];

        /// A packed editor of `version` in the scratch folder, listed, with the checkout's game
        /// template in its data when `template` says so and its packages' version when
        /// `packages` names one: its root.
        public string Editor(string name, string version, bool template = false,
            string packages = "")
        {
            string folder = CorePath.Join(CorePath.Join(Root, "Editors"), name);
            Assert.True(FileSystem.CreateDirectory(folder));
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.InfoFile),
                Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
                    $"{{\"version\": \"{version}\", \"packages\": \"{packages}\"}}"))).IsOk);
            Assert.True(FileSystem.WriteFile(CorePath.Join(folder, EditorInfo.ExecutableFile),
                "#!/bin/sh\n"u8).IsOk);
            Assert.True(Registry.Register(folder).IsOk);
            if (template)
            {
                ProjectFixtures.CopyGameTemplate(folder);
            }

            return EditorInfo.Absolute(folder);
        }

        /// A project made in the scratch folder, stamped with this engine: its folder.
        public string Project(string name)
        {
            string project = CorePath.Join(Root, name);
            Assert.True(ProjectScaffold.Create(project, name).IsOk);
            return project;
        }

        public void Drain() => m_scene.MutationQueue!.Drain();


        public void Dispose()
        {
            App.Detach();
            _ = FileSystem.RemoveDirectoryRecursive(Root);
        }
    }
}
