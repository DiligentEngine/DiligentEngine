using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Projects.Tests;

/// The game template the checkout carries, applied as the launcher's New Project applies an
/// editor's: the game's name in the code and the files' names, its package id in lower case, the
/// editor's package version, the manifest named and stamped for the editor, the project's folders
/// made, and nothing written over a file that is there.
public sealed class ProjectTemplateTests
{
    [Fact]
    public void AGamesNameAsCodeTakesIt()
    {
        Assert.Equal("SnowLine", ProjectTemplate.IdentifierOf("snow line"));
        Assert.Equal("MyCoolGame", ProjectTemplate.IdentifierOf("My Cool-Game!"));
        Assert.Equal("Harbour", ProjectTemplate.IdentifierOf("Harbour"));
        Assert.Equal("_2Fast", ProjectTemplate.IdentifierOf("2 fast"));
        Assert.Equal("Game", ProjectTemplate.IdentifierOf("!!"));
    }

    [Fact]
    public void TheTemplateMakesTheGameNamedAndStampedForTheEditor()
    {
        string template = CorePath.Join(DataRoot.FindDataRoot(), ProjectTemplate.GameTemplate);
        string root = Scratch("scratch_project_template");
        string project = CorePath.Join(root, "Snow Line");

        Assert.True(ProjectTemplate.Apply(template, project, "Snow Line", "0.4.0", "0.4.0").IsOk);

        // The solution and the game's package, renamed.
        Assert.True(FileSystem.FileExists(CorePath.Join(project, "SnowLine.slnx")));
        string part = CorePath.Join(project, "Code/SnowLine/SnowLine.Engine/SnowLineEnginePart.cs");
        Assert.True(FileSystem.FileExists(part));
        Assert.False(FileSystem.FileExists(CorePath.Join(project, ".template.config/template.json")));
        string code = Read(part);
        Assert.Contains("public sealed class SnowLineEnginePart", code, System.StringComparison.Ordinal);
        Assert.Contains("\"snowline\"", code, System.StringComparison.Ordinal);
        Assert.DoesNotContain("MyGame", code, System.StringComparison.Ordinal);
        Assert.Contains("<DiligentVersion>0.4.0</DiligentVersion>",
            Read(CorePath.Join(project, "Directory.Packages.props")), System.StringComparison.Ordinal);

        // The manifest: its own name, the editor's version, the game's package enabled.
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(project, settings).IsOk);
        Assert.Equal("Snow Line", settings.Name);
        Assert.Equal("0.4.0", settings.EngineVersion);
        Assert.Contains(settings.Plugins, plugin => (plugin.Id == "snowline")
            && (plugin.Path == "Code/SnowLine"));
        Assert.True(FileSystem.DirectoryExists(CorePath.Join(project, ProjectLayout.ContentDir)));

        // Again over it: refused, nothing written.
        Assert.Equal(ErrorCode.AlreadyExists,
            ProjectTemplate.Apply(template, project, "Snow Line", "0.5.0", "0.5.0").Error);
        Assert.True(ProjectRegistry.ProbeProject(project, settings).IsOk);
        Assert.Equal("0.4.0", settings.EngineVersion);

        // No template there.
        Assert.Equal(ErrorCode.NotFound, ProjectTemplate.Apply(CorePath.Join(root, "None"),
            CorePath.Join(root, "Other"), "Other", "0.4.0", "0.4.0").Error);
        _ = FileSystem.RemoveDirectoryRecursive(root);
    }

    private static string Read(string path)
    {
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk);
        return Encoding.UTF8.GetString([.. bytes]);
    }

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        Assert.True(FileSystem.CreateDirectory(path));
        return path;
    }
}
