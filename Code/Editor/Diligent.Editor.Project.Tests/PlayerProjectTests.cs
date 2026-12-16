using System;
using Xunit;

namespace Diligent.Editor.Project.Tests;

/// The player an export generates: its project links the startup and the parts and keeps the
/// parts through trimming, and its Main registers the game's classes and loads the parts by name
/// only where a module does not initialize itself.
public sealed class PlayerProjectTests
{
    [Fact]
    public void TheProjectLinksTheStartupAndEveryPartAndKeepsThePartsThroughTrimming()
    {
        string text = PlayerProject.ProjectText("Lantern", "/engine/Code/Startup.csproj",
            ["/engine/Code/Plugins/Terrain/Terrain.Engine/Terrain.Engine.csproj",
                "/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"]);

        Assert.Contains("<AssemblyName>Lantern</AssemblyName>", text, StringComparison.Ordinal);
        Assert.Contains("<ProjectReference Include=\"/engine/Code/Startup.csproj\" />", text,
            StringComparison.Ordinal);
        Assert.Contains(
            "<ProjectReference Include=\"/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj\" />",
            text, StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Terrain.Engine\" />", text,
            StringComparison.Ordinal);
        Assert.Contains("<TrimmerRootAssembly Include=\"Lantern.Engine\" />", text,
            StringComparison.Ordinal);

        // NativeAOT for Release, said by the project, so it never reaches a referenced project.
        Assert.Contains(
            "<PublishAot Condition=\"'$(Configuration)' == 'Release'\">true</PublishAot>", text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MainRegistersTheGamesClassesAndLoadsThePartsOnlyUnderTheJit()
    {
        string text = PlayerProject.ProgramText("Startup.Run",
            ["/game/Code/Lantern/Lantern.Engine/Lantern.Engine.csproj"],
            [new PlayerBehaviorClass("Turret", "Turret"),
                new PlayerBehaviorClass("Gate", "Lantern.Doors+Gate")]);

        Assert.Contains("if (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported)",
            text, StringComparison.Ordinal);
        Assert.Contains("System.Reflection.Assembly.Load(\"Lantern.Engine\")", text,
            StringComparison.Ordinal);
        Assert.Contains("Register<global::Turret>(\"Turret\");", text, StringComparison.Ordinal);

        // A nested class's type name, as C# writes it.
        Assert.Contains("Register<global::Lantern.Doors.Gate>(\"Gate\");", text,
            StringComparison.Ordinal);
        Assert.Contains("return Startup.Run(args);", text, StringComparison.Ordinal);

        // No namespace: a game's class named after the game would collide with one.
        Assert.DoesNotContain("namespace", text, StringComparison.Ordinal);
    }

    [Fact]
    public void APlatformWithoutAPublishedPlayerHasNoRuntime()
    {
        Assert.Equal("linux-x64", PlayerProject.RuntimeIdentifier("Linux64"));
        Assert.Equal("win-x64", PlayerProject.RuntimeIdentifier("Win64"));
        Assert.Equal(string.Empty, PlayerProject.RuntimeIdentifier("Web"));
    }
}
