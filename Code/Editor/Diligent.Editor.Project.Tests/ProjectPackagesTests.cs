using System.Collections.Generic;
using Diligent.Runtime;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The part projects of a project's own packages each host builds and loads with its code: those
/// its role takes, and so a player none but the Engine parts.
public sealed class ProjectPackagesTests
{
    [Fact]
    public void EachRoleTakesThePartsItLoads()
    {
        ProjectPackage game = new ProjectPackage
        {
            Id = "lantern",
            Directory = IoPath.Combine("Project", "Code", "Lantern"),
            Name = "Lantern",
        };
        game.Parts.Add(PluginPartKind.Engine);
        game.Parts.Add(PluginPartKind.Pipeline);
        game.Parts.Add(PluginPartKind.Tooling);
        game.Parts.Add(PluginPartKind.Editor);
        ProjectPackage tools = new ProjectPackage
        {
            Id = "tools",
            Directory = IoPath.Combine("Project", "Plugins", "Tools"),
            Name = "Tools",
        };
        tools.Parts.Add(PluginPartKind.Editor);

        List<string> editor = [];
        ProjectPackages.PartProjects([game, tools], HostRole.Editor, editor);
        Assert.Equal(
        [
            IoPath.Combine("Project", "Code", "Lantern", "Lantern.Engine", "Lantern.Engine.csproj"),
            IoPath.Combine("Project", "Code", "Lantern", "Lantern.Pipeline", "Lantern.Pipeline.csproj"),
            IoPath.Combine("Project", "Code", "Lantern", "Lantern.Tooling", "Lantern.Tooling.csproj"),
            IoPath.Combine("Project", "Code", "Lantern", "Lantern.Editor", "Lantern.Editor.csproj"),
            IoPath.Combine("Project", "Plugins", "Tools", "Tools.Editor", "Tools.Editor.csproj"),
        ], editor);

        // A player takes the Engine parts alone: no editor code reaches it.
        List<string> player = [];
        ProjectPackages.PartProjects([game, tools], HostRole.Player, player);
        Assert.Equal(
            [IoPath.Combine("Project", "Code", "Lantern", "Lantern.Engine", "Lantern.Engine.csproj")],
            player);
    }
}
