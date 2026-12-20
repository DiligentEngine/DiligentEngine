using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.ProjectManager.Tests;

/// The manager's behaviour against a host that records what it was asked, with no GUI (so what a
/// click asks for runs at once): a folder with no project is not handed on; one this engine saved
/// opens as it is; one that will not open says so; New Project refuses a folder that holds a
/// project, makes the location of a new one and hands it the name and the languages.
public sealed class ProjectManagerAppTests
{
    [Fact]
    public void AFolderWithNoProjectIsNotHandedToTheHost()
    {
        HostBed bed = new HostBed("scratch_manager_app_none");
        bed.App.OpenFrom(CorePath.Join(bed.Root, "Nothing"));
        Assert.Empty(bed.Opened);
    }

    [Fact]
    public void AProjectThisEngineSavedOpensAsItIs()
    {
        HostBed bed = new HostBed("scratch_manager_app_open");
        string project = CorePath.Join(bed.Root, "Harbour");
        Assert.True(ProjectScaffold.Create(project, "Harbour").IsOk);

        bed.App.OpenFrom(project);

        Assert.Equal([(project, false)], bed.Opened);
    }

    [Fact]
    public void AProjectThatDoesNotOpenIsSaidNotTo()
    {
        HostBed bed = new HostBed("scratch_manager_app_fails") { Opens = false };
        string project = CorePath.Join(bed.Root, "Broken");
        Assert.True(ProjectScaffold.Create(project, "Broken").IsOk);

        Assert.False(bed.App.OpenProject(project));
        Assert.Single(bed.Opened);
    }

    [Fact]
    public void NewProjectRefusesAProjectsFolderAndMakesANewOnesLocation()
    {
        HostBed bed = new HostBed("scratch_manager_app_create");
        string existing = CorePath.Join(bed.Root, "There");
        Assert.True(ProjectScaffold.Create(existing, "There").IsOk);

        bed.App.CreateFrom(existing, "There", []);
        Assert.Empty(bed.Created);

        // A location that is not there yet is made before the host is asked.
        string made = CorePath.Join(CorePath.Join(bed.Root, "Games"), "Meadow");
        bed.App.CreateFrom(made, "Meadow", ["lang"]);
        Assert.True(FileSystem.DirectoryExists(CorePath.Join(bed.Root, "Games")));
        Assert.Single(bed.Created);
        Assert.Equal(made, bed.Created[0].Directory);
        Assert.Equal("Meadow", bed.Created[0].Name);
        Assert.Equal(["lang"], bed.Created[0].Languages);
    }

    /// The app over a host that records Open and Create, in a scratch folder of its own.
    private sealed class HostBed
    {
        public HostBed(string name)
        {
            Root = CorePath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Root);
            Assert.True(FileSystem.CreateDirectory(Root));
            ProjectManagerAppServices services = new ProjectManagerAppServices
            {
                Open = (directory, restamp) =>
                {
                    Opened.Add((directory, restamp));
                    return Opens;
                },
                Create = (directory, name, languages) =>
                {
                    Created.Add((directory, name, [.. languages]));
                    return true;
                },
            };
            App = new ProjectManagerApp(services);
        }

        public string Root { get; }

        public ProjectManagerApp App { get; }

        /// What Open answers.
        public bool Opens { get; init; } = true;

        public List<(string Directory, bool Restamp)> Opened { get; } = [];

        public List<(string Directory, string Name, List<string> Languages)> Created { get; } = [];
    }
}
