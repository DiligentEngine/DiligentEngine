using System;
using System.IO;
using System.Reflection;
using Xunit;

namespace Diligent.Behavior.Pipeline.Tests;

/// A whole project's behaviours: found, built and registered in one call, which is what a host
/// opening a project wants.
[Collection("BehaviorProjectBuild")]
public class ProjectHostTests
{
    private const string Scratch = "scratch_behavior_projecthost";

    [Fact]
    public void AProjectsCodeIsFoundBuiltAndRegistered()
    {
        string root = Layout("whole", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ]));

        BehaviorRegistry registry = new BehaviorRegistry();
        using BehaviorAssemblyHost? host = BehaviorProjectHost.Load(root, registry,
            out string fault,
            out System.Collections.Generic.IReadOnlyList<BehaviorBuildDiagnostic> diagnostics);

        Assert.NotNull(host);
        Assert.Equal(string.Empty, fault);
        Assert.Empty(diagnostics);
        Assert.Contains("Turret", host!.Names);
        Assert.NotNull(registry.Create("Turret"));
    }

    [Fact]
    public void AProjectWithNoCodeIsNotAFault()
    {
        // The ORDINARY case: most projects have no Code folder at all, and an editor must not
        // report that as something going wrong.
        string root = Path.Combine(Scratch, "nocode");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);

        BehaviorRegistry registry = new BehaviorRegistry();
        Assert.Null(BehaviorProjectHost.Load(root, registry, out string fault, out _));
        Assert.Equal(string.Empty, fault);
        Assert.Equal(0, registry.Count);
        Assert.Equal(string.Empty, BehaviorProjectHost.FindProject(root));
    }

    [Fact]
    public void ASolutionNamesItsGameProject()
    {
        // The template's layout: the solution at the root names the game, whose project sits in
        // its own folder under Code beside the player's.
        string root = Path.Combine(Scratch, "solution");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        string game = Touch(root, "Code/Mine/Mine.csproj");
        Touch(root, "Code/Mine.Player/Mine.Player.csproj");
        Touch(root, "Mine.slnx");
        Assert.Equal(game, BehaviorProjectHost.FindProject(root));

        // A solution whose game project is missing names nothing; it does not fall back to a
        // guess among the others.
        File.Delete(game);
        Assert.Equal(string.Empty, BehaviorProjectHost.FindProject(root));

        // Two solutions: the choice is not the host's to make.
        Touch(root, "Code/Mine/Mine.csproj");
        Touch(root, "Other.slnx");
        Assert.Equal(string.Empty, BehaviorProjectHost.FindProject(root));
    }

    [Fact]
    public void CodeThatDoesNotCompileFaultsWithItsDiagnostics()
    {
        string root = Layout("broken", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior",
            "{",
            "    public void Fire() { int x = nosuchthing; }",
            "}",
        ]));

        BehaviorRegistry registry = new BehaviorRegistry();
        Assert.Null(BehaviorProjectHost.Load(root, registry, out string fault,
            out System.Collections.Generic.IReadOnlyList<BehaviorBuildDiagnostic> diagnostics));

        // The fault names the project and the diagnostics carry the place, which is what the
        // editor puts in front of an author.
        Assert.Contains("did not build", fault, StringComparison.Ordinal);
        Assert.NotEmpty(diagnostics);
        Assert.Contains(diagnostics,
            d => d.Severity == BehaviorBuildSeverity.Error && d.Line > 0);
        Assert.Equal(0, registry.Count);
    }

    private static string Touch(string root, string relative)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    /// A project laid out as the engine's own project_create does: Code beside Sources.
    private static string Layout(string name, string source)
    {
        string root = Path.Combine(Scratch, name);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(Path.Combine(root, "Sources"));
        string code = Path.Combine(root, "Code");
        Directory.CreateDirectory(code);

        string contract = Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
            "Diligent.Behavior.dll");
        File.WriteAllText(Path.Combine(code, "Behaviors.cs"), source);
        File.WriteAllText(Path.Combine(code, "Game.csproj"), string.Join('\n',
        [
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "  <PropertyGroup>",
            "    <TargetFramework>net11.0</TargetFramework>",
            "    <Nullable>disable</Nullable>",
            "    <AssemblyName>Game</AssemblyName>",
            "    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>",
            "    <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>",
            "  </PropertyGroup>",
            "  <ItemGroup>",
            "    <Reference Include=\"Diligent.Behavior\">",
            "      <HintPath>" + contract + "</HintPath>",
            "      <Private>false</Private>",
            "    </Reference>",
            "  </ItemGroup>",
            "</Project>",
        ]));
        return root;
    }
}
