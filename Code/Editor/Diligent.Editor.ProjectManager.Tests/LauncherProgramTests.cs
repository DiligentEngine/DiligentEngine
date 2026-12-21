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
    public void StartRecordsTheLauncherAndListsTheCheckoutItRunsFrom()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_editors");
        EditorRegistry registry = new EditorRegistry(bed.Config.EditorsPath);

        // Not a checkout: nothing listed, the launcher recorded.
        bed.Make().Start();
        Assert.True(registry.LauncherPath(out string recorded));
        Assert.Equal(bed.Config.LauncherPath, recorded);
        List<ListedEditor> listed = [];
        Assert.True(registry.ReadListed(listed));
        Assert.Empty(listed);

        // A checkout, listed by the user as installed before: listed once, as it was.
        string version = CorePath.Join(bed.Checkout, EditorInfo.VersionFile);
        Assert.True(FileSystem.CreateDirectory(new string(CorePath.Parent(version))));
        Assert.True(FileSystem.WriteFile(version,
            "public const string Version = \"0.1.0\"; public const string Label = \"dev\";"u8).IsOk);
        LauncherProgram launcher = bed.Make();
        launcher.Start();
        Assert.True(registry.ReadListed(listed));
        ListedEditor checkout = Assert.Single(listed);
        Assert.True(ProjectFixtures.SamePath(bed.Checkout, checkout.Root));
        Assert.True(checkout.Info!.IsCheckout);
        Assert.True(registry.Register(bed.Checkout, true).IsOk);
        bed.Make().Start();
        listed.Clear();
        Assert.True(registry.ReadListed(listed));
        Assert.True(Assert.Single(listed).Managed);
    }

    [Fact]
    public void AnOpenIsRecordedAndTheProjectsEditorStartedOnItWithThisLauncher()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_open");
        string editor = bed.BuildEditor("debug");
        bed.WriteVersion(EngineVersion.Version);
        string project = CorePath.Join(bed.Root, "Harbour");
        Assert.True(ProjectScaffold.Create(project, "Harbour").IsOk);

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        launcher.App!.OpenFrom(project);

        // Its own data: the editor finds it beside itself.
        (string executable, List<string> arguments) = Assert.Single(bed.Started);
        Assert.Equal(editor, executable);
        Assert.Equal(["--project", project, "--launcher", bed.Config.LauncherPath], arguments);
        Assert.Equal("Harbour", launcher.Projects.Store.Section<RecentProjectsSettings>()
            .Entries[0].Name);

        // Saved before the editor starts, which reads it.
        LauncherProgram again = bed.Make();
        again.Start();
        Assert.Single(again.Projects.Store.Section<RecentProjectsSettings>().Entries);
    }

    [Fact]
    public void AnOlderProjectChosenToMoveOnIsLeftForTheEditorToStamp()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_restamp");
        _ = bed.BuildEditor("debug");
        bed.WriteVersion(EngineVersion.Version);
        string project = CorePath.Join(bed.Root, "Old");
        Assert.True(ProjectScaffold.Create(project, "Old").IsOk);
        ProjectFixtures.Stamp(project, "0.0.1");

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        EditorInfo editor = new EditorRegistry(bed.Config.EditorsPath).Newest()!;
        Assert.True(launcher.OpenInEditor(project, editor, true));

        // The editor stamps it, with its own version, as it opens; the list already says so.
        ProjectSettings probed = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(project, probed).IsOk);
        Assert.Equal("0.0.1", probed.EngineVersion);
        (_, List<string> arguments) = Assert.Single(bed.Started);
        Assert.Contains("--restamp", arguments);
        Assert.Equal(EngineVersion.Version, launcher.Projects.Store
            .Section<RecentProjectsSettings>().Entries[0].EngineVersion);
    }

    [Fact]
    public void NewProjectIsMadeFromTheEditorsTemplateRecordedAndOpenedToBeSeeded()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_create");
        string editor = bed.BuildEditor("debug");
        bed.WriteVersion(EngineVersion.Version);
        bed.CopyTemplate();
        string project = CorePath.Join(bed.Root, "Meadow");

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        launcher.App!.CreateFrom(project, "Meadow", string.Empty);

        (string executable, List<string> arguments) = Assert.Single(bed.Started);
        Assert.Equal(editor, executable);
        Assert.Equal(["--project", project, "--seed", "--launcher", bed.Config.LauncherPath],
            arguments);
        Assert.True(FileSystem.FileExists(CorePath.Join(project, "Meadow.slnx")));
        Assert.Equal("Meadow", launcher.Projects.Store.Section<RecentProjectsSettings>()
            .Entries[0].Name);
    }

    [Fact]
    public void WithNoEditorListedNothingStarts()
    {
        ProgramBed bed = new ProgramBed("scratch_launcher_no_editor");
        string project = CorePath.Join(bed.Root, "Harbour");
        Assert.True(ProjectScaffold.Create(project, "Harbour").IsOk);

        LauncherProgram launcher = bed.Make();
        launcher.Start();
        launcher.App!.OpenFrom(project);
        launcher.App.CreateFrom(CorePath.Join(bed.Root, "Meadow"), "Meadow", string.Empty);
        Assert.Empty(bed.Started);
        Assert.False(FileSystem.DirectoryExists(CorePath.Join(bed.Root, "Meadow")));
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
                EditorsPath = CorePath.Join(Root, EditorRegistry.FileName),
                EditorsDirectory = CorePath.Join(Root, "Editors"),
                LauncherPath = CorePath.Join(Root, "Launcher/Diligent.Tools.Launcher"),
                NugetConfigPath = CorePath.Join(Root, "NuGet.Config"),

                // No dotnet: Setup is never shown here, and must not reach this machine's tool.
                Tools = (executable, arguments, result) => { },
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

        /// The checkout's version file, at `version`: the launcher then lists the checkout.
        public void WriteVersion(string version)
        {
            string path = CorePath.Join(Checkout, EditorInfo.VersionFile);
            Assert.True(FileSystem.CreateDirectory(new string(CorePath.Parent(path))));
            Assert.True(FileSystem.WriteFile(path, System.Text.Encoding.UTF8.GetBytes(
                $"public const string Version = \"{version}\"; public const string Label = \"dev\";"))
                .IsOk);
        }

        /// The checkout's own game template, copied into the bed's checkout.
        public void CopyTemplate() => ProjectFixtures.CopyGameTemplate(Checkout);

        /// An empty file where the checkout builds the stock editor in `configuration`.
        public string BuildEditor(string configuration)
        {
            string folder = CorePath.Join(CorePath.Join(CorePath.Join(Checkout, "Bin"), "bin"),
                CorePath.Join(EditorInfo.ExecutableName, configuration));
            Assert.True(FileSystem.CreateDirectory(folder));
            string path = CorePath.Join(folder, EditorInfo.ExecutableFile);
            Assert.True(FileSystem.WriteFile(path, [0]).IsOk);
            return path;
        }
    }
}
