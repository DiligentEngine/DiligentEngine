using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Xunit;

namespace Diligent.Behavior.Pipeline.Tests;

/// A whole project's behaviours: its code (the parts of its own plugin packages, the game's
/// among them) found, built and registered in one call, which is what a host opening a project
/// wants.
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
        using BehaviorAssemblyHost? host = BehaviorProjectHost.Load(
            [BehaviorProjectHost.FindProject(root)], registry, out string fault,
            out IReadOnlyList<BehaviorBuildDiagnostic> diagnostics);

        Assert.NotNull(host);
        Assert.Equal(string.Empty, fault);
        Assert.Empty(diagnostics);
        Assert.Contains("Turret", host!.Names);
        Assert.NotNull(registry.Create("Turret"));
    }

    [Fact]
    public void WhatAPartsBuildBringsLoadsWithItAndInitializes()
    {
        // A library the game's part's build brings and the part names no type of: its module
        // initializer still runs, which is how a plugin part registers. The compiler drops the
        // reference, so only the build's .deps.json says it is there.
        string root = Layout("closure", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ]));
        _ = WritePart(Path.Combine(root, "Code", "Game", "Library"), "behavior.closure.probe");
        Reference(BehaviorProjectHost.FindProject(root), "../Library/Library.csproj");

        AppDomain.CurrentDomain.SetData("behavior.closure.probe", null);
        BehaviorRegistry registry = new BehaviorRegistry();
        using BehaviorAssemblyHost? host = BehaviorProjectHost.Load(
            [BehaviorProjectHost.FindProject(root)], registry, out string fault, out _);

        Assert.True(host != null, fault);
        Assert.Equal("registered", AppDomain.CurrentDomain.GetData("behavior.closure.probe"));
        Assert.Contains(host!.Assemblies, a => a.GetName().Name == "Library");
        Assert.All(host.Assemblies, a => Assert.True(host.Holds(a)));

        // The engine's own assemblies stay shared: a game's base types are the editor's.
        Assert.False(host.Holds(typeof(EntityBehavior).Assembly));
    }

    [Fact]
    public void EveryPartTheHostTakesLoadsIntoOneContext()
    {
        // The game's Engine part and an Editor part of its package, which the Engine part (and so
        // a player) does not reference: the editor names both. A part one build brings and the
        // host names again is loaded once.
        string root = Layout("parts", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ]));
        string engine = BehaviorProjectHost.FindProject(root);
        string editor = WritePart(Path.Combine(root, "Code", "Game", "Game.Editor"),
            "behavior.parts.editor");
        string shared = WritePart(Path.Combine(root, "Code", "Game", "Shared"),
            "behavior.parts.shared");
        Reference(engine, "../Shared/Shared.csproj");

        AppDomain.CurrentDomain.SetData("behavior.parts.editor", null);
        AppDomain.CurrentDomain.SetData("behavior.parts.shared", null);
        BehaviorRegistry registry = new BehaviorRegistry();
        using BehaviorAssemblyHost? host = BehaviorProjectHost.Load([engine, editor, shared],
            registry, out string fault, out _);

        Assert.True(host != null, fault);
        Assert.Equal("registered", AppDomain.CurrentDomain.GetData("behavior.parts.editor"));
        Assert.Equal("registered", AppDomain.CurrentDomain.GetData("behavior.parts.shared"));
        Assert.Single(host!.Assemblies, a => a.GetName().Name == "Game.Editor");
        Assert.Single(host.Assemblies, a => a.GetName().Name == "Shared");
        Assert.Contains("Turret", host.Names);
    }

    [Fact]
    public void TwoBuildsAtOnceBothSucceed()
    {
        // A cook describing the game's classes and the editor reloading its code build the same
        // outputs; at once, each failed the other's copies. The builder runs them one at a time.
        string project = BehaviorProjectHost.FindProject(Layout("together", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ])));

        BehaviorBuildResult[] results = new BehaviorBuildResult[2];
        System.Threading.Tasks.Parallel.For(0, 2,
            i => results[i] = BehaviorProjectBuilder.Build(project));
        Assert.All(results, result => Assert.True(result.Succeeded, result.Output));
    }

    [Fact]
    public void ACooksWorkersDescribingOneProjectBuildItOnce()
    {
        // Each class asset of a game describes its project; a cook's workers do so at once. The
        // first builds, and the others take its description rather than each building after it.
        string project = BehaviorProjectHost.FindProject(Layout("describe", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ])));
        BehaviorProjectCache.Forget();

        BehaviorAssemblyDescription[] descriptions = new BehaviorAssemblyDescription[3];
        System.Threading.Tasks.Parallel.For(0, descriptions.Length,
            i => descriptions[i] = BehaviorProjectCache.Describe(project));
        Assert.Equal(string.Empty, descriptions[0].Fault);
        Assert.All(descriptions, d => Assert.Same(descriptions[0], d));
    }

    [Fact]
    public void AProjectWithNoCodeIsNotAFault()
    {
        // THE ORDINARY CASE: most projects have no code at all, and an editor must not report
        // that as something going wrong.
        string root = Path.Combine(Scratch, "nocode");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);

        BehaviorRegistry registry = new BehaviorRegistry();
        Assert.Null(BehaviorProjectHost.Load([], registry, out string fault, out _));
        Assert.Equal(string.Empty, fault);
        Assert.Equal(0, registry.Count);
        Assert.Equal(string.Empty, BehaviorProjectHost.FindProject(root));
    }

    [Fact]
    public void ASolutionNamesItsGamesEnginePart()
    {
        // The template's layout: the solution at the root names the game, whose package sits
        // under Code, its Engine part the code a class with no project of its own is built by.
        string root = Path.Combine(Scratch, "solution");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        string engine = Touch(root, "Code/Mine/Mine.Engine/Mine.Engine.csproj");
        Touch(root, "Code/Mine/Mine.Editor/Mine.Editor.csproj");
        Touch(root, "Mine.slnx");
        Assert.Equal(engine, BehaviorProjectHost.FindProject(root));

        // A solution whose game has no Engine part names nothing; it does not fall back to a
        // guess among the others.
        File.Delete(engine);
        Assert.Equal(string.Empty, BehaviorProjectHost.FindProject(root));

        // Two solutions: the choice is not the host's to make.
        Touch(root, "Code/Mine/Mine.Engine/Mine.Engine.csproj");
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
        Assert.Null(BehaviorProjectHost.Load([BehaviorProjectHost.FindProject(root)], registry,
            out string fault, out IReadOnlyList<BehaviorBuildDiagnostic> diagnostics));

        // The fault names the project and the diagnostics carry the place, which is what the
        // editor puts in front of an author.
        Assert.Contains("did not build", fault, StringComparison.Ordinal);
        Assert.NotEmpty(diagnostics);
        Assert.Contains(diagnostics,
            d => d.Severity == BehaviorBuildSeverity.Error && d.Line > 0);
        Assert.Equal(0, registry.Count);
    }

    /// A library whose module initializer sets `probe` in the app domain's data, as a plugin part
    /// registers itself: its project, under `folder`, named after the folder.
    private static string WritePart(string folder, string probe)
    {
        string name = Path.GetFileName(folder);
        Directory.CreateDirectory(folder);
        string project = Path.Combine(folder, name + ".csproj");
        File.WriteAllText(project, string.Join('\n',
        [
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "  <PropertyGroup>",
            "    <TargetFramework>net11.0</TargetFramework>",
            "    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>",
            "    <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>",
            "  </PropertyGroup>",
            "</Project>",
        ]));
        File.WriteAllText(Path.Combine(folder, name + ".cs"), string.Join('\n',
        [
            "internal static class PartRegistration",
            "{",
            "    [System.Runtime.CompilerServices.ModuleInitializer]",
            "    internal static void Register() =>",
            "        System.AppDomain.CurrentDomain.SetData(\"" + probe + "\", \"registered\");",
            "}",
        ]));
        return project;
    }

    /// Adds a project reference to `project`, relative to its folder.
    private static void Reference(string project, string relative)
    {
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>",
            "  <ItemGroup>\n    <ProjectReference Include=\"" + relative + "\" />\n  </ItemGroup>\n</Project>",
            StringComparison.Ordinal));
    }

    private static string Touch(string root, string relative)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    /// A project laid out as the game template makes one: the solution at the root naming the
    /// game, whose package's Engine part holds `source`.
    private static string Layout(string name, string source)
    {
        string root = Path.Combine(Scratch, name);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(Path.Combine(root, "Sources"));
        File.WriteAllText(Path.Combine(root, "Game.slnx"), "<Solution />\n");
        string part = Path.Combine(root, "Code", "Game", "Game.Engine");
        Directory.CreateDirectory(part);

        string contract = Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
            "Diligent.Behavior.dll");
        File.WriteAllText(Path.Combine(part, "Behaviors.cs"), source);
        File.WriteAllText(Path.Combine(part, "Game.Engine.csproj"), string.Join('\n',
        [
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "  <PropertyGroup>",
            "    <TargetFramework>net11.0</TargetFramework>",
            "    <Nullable>disable</Nullable>",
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
        return Path.GetFullPath(root);
    }
}
