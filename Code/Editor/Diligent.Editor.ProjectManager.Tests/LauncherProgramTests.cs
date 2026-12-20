using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.ProjectManager.Tests;

/// The launcher headless, in a scratch checkout with its own stores: the recent list read from
/// projects.xml; the checkout's editor found by configuration; an open recorded, then the editor
/// started on the project with the launcher's data; an older project stamped first; New Project
/// handing the editor the name, the starter content and the languages; nothing started with no
/// editor built.
public sealed class LauncherProgramTests
{
    [Fact]
    public void StartReadsTheRecentListFromItsOwnFile()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_start");
        SettingsStore store = new SettingsStore();
        ProjectRegistry.TouchRecentProject(store, "/projects/harbour", "Harbour", "0.1.0", 1000);
        Assert.True(new ProjectsStore(bed.Config.ProjectsPath, string.Empty).Save(store).IsOk);

        LauncherProgram launcher = bed.Make();
        launcher.Start();

        Assert.NotNull(launcher.App);
        Assert.False(launcher.Migrated);
        Assert.Equal("Harbour", launcher.Projects.Store.Section<RecentProjectsSettings>()
            .Entries[0].Name);
    }

    [Fact]
    public void TheCheckoutsEditorIsFoundByConfigurationDebugFirst()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_find");
        Assert.False(LauncherProgram.FindStockEditor(bed.Checkout, out _));

        string release = bed.BuildEditor("release");
        Assert.True(LauncherProgram.FindStockEditor(bed.Checkout, out string found));
        Assert.Equal(release, found);

        string debug = bed.BuildEditor("debug");
        Assert.True(LauncherProgram.FindStockEditor(bed.Checkout, out found));
        Assert.Equal(debug, found);
    }

    [Fact]
    public void AnOpenIsRecordedAndTheEditorStartedOnTheProject()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_open");
        string editor = bed.BuildEditor("debug");
        string project = CorePath.Join(bed.Root, "Harbour");
        Assert.True(ProjectScaffold.Create(project, "Harbour").IsOk);

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        launcher.App!.OpenFrom(project);

        (string executable, List<string> arguments) = Assert.Single(bed.Started);
        Assert.Equal(editor, executable);
        Assert.Equal(["--project", project, "--data-root", bed.Config.DataRoot], arguments);
        Assert.Equal("Harbour", launcher.Projects.Store.Section<RecentProjectsSettings>()
            .Entries[0].Name);

        // Saved before the editor starts, which reads it.
        LauncherProgram again = bed.Make();
        again.Start();
        Assert.Single(again.Projects.Store.Section<RecentProjectsSettings>().Entries);
    }

    [Fact]
    public void AnOlderProjectChosenToOpenIsStampedFirst()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_restamp");
        _ = bed.BuildEditor("debug");
        string project = CorePath.Join(bed.Root, "Old");
        Assert.True(ProjectScaffold.Create(project, "Old").IsOk);
        ProjectFixtures.Stamp(project, "0.0.1");

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        Assert.True(launcher.OpenInEditor(project, true));

        ProjectSettings probed = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(project, probed).IsOk);
        Assert.Equal(EngineVersion.Version, probed.EngineVersion);
        Assert.Single(bed.Started);
    }

    [Fact]
    public void NewProjectHandsTheEditorTheNameAndTheStarterContent()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_create");
        _ = bed.BuildEditor("debug");
        string project = CorePath.Join(bed.Root, "Meadow");

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        launcher.App!.CreateFrom(project, "Meadow", ["csharp"]);

        (_, List<string> arguments) = Assert.Single(bed.Started);
        Assert.Equal(["--project", project, "--project-name", "Meadow", "--seed",
            "--data-root", bed.Config.DataRoot], arguments);
    }

    [Fact]
    public void WithNoEditorBuiltNothingStarts()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_no_editor");
        string project = CorePath.Join(bed.Root, "Harbour");
        Assert.True(ProjectScaffold.Create(project, "Harbour").IsOk);

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        Assert.False(launcher.OpenInEditor(project, false));
        Assert.Empty(bed.Started);
    }

    /// A scratch checkout (Data/ with its marker, Bin/ for a built editor) with the launcher's
    /// stores beside it, and what it was asked to start.
    private sealed class ProgramBed
    {
        public ProgramBed(string name)
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            Checkout = CorePath.Join(Root, "Checkout");
            string data = CorePath.Join(Checkout, "Data");
            Assert.True(FileSystem.CreateDirectory(data));
            Config = new LauncherConfig
            {
                DataRoot = data,
                ProjectsPath = CorePath.Join(Root, ProjectsStore.FileName),
                EditorSettingsPath = CorePath.Join(Root, ProjectsStore.EditorSettingsFileName),
                ThemeFolder = CorePath.Join(Root, "theme"),
                Launch = (executable, arguments) =>
                {
                    Started.Add((executable, [.. arguments]));
                    return true;
                },
            };
        }

        public string Root { get; }

        public string Checkout { get; }

        public LauncherConfig Config { get; }

        public List<(string, List<string>)> Started { get; } = [];

        public LauncherProgram Make() => new LauncherProgram(Config);

        /// An empty file where the checkout builds the stock editor in `configuration`.
        public string BuildEditor(string configuration)
        {
            string folder = CorePath.Join(CorePath.Join(CorePath.Join(Checkout, "Bin"), "bin"),
                CorePath.Join(LauncherProgram.StockEditor, configuration));
            Assert.True(FileSystem.CreateDirectory(folder));
            string path = CorePath.Join(folder, System.OperatingSystem.IsWindows()
                ? LauncherProgram.StockEditor + ".exe" : LauncherProgram.StockEditor);
            Assert.True(FileSystem.WriteFile(path, [0]).IsOk);
            return path;
        }
    }
}
