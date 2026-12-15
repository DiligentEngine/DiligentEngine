using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Diligent.Engine.Project.Tests;

/// A game inside an engine checkout builds against the checkout's source: each engine package it
/// names becomes a reference to the project that packs it (Code/Packages/Diligent.FromSource.targets),
/// and a third party's package stays a package. Asked of MSBuild's evaluation, which is seconds,
/// rather than a build, which compiles the engine.
///
/// The scratch is under the test's own output folder, so it sits inside the checkout as a sample
/// does, and takes its props from the game template.
public class FromSourceTests
{
    [Fact]
    public void InACheckoutTheEnginesPackagesBecomeItsProjects()
    {
        using ProjectScratch scratch = new ProjectScratch(
            Path.Combine(AppContext.BaseDirectory, "scratch_from_source"));
        string root = scratch.Root;
        WriteTemplateProps(root);
        string project = Write(root, "Code/Game/Game.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Diligent.Game" Version="$(DiligentVersion)" />
                <PackageReference Include="Particles.Engine" Version="$(DiligentVersion)" />
                <PackageReference Include="Diligent.VFS.Pak" Version="$(DiligentVersion)" />
                <PackageReference Include="Some.Third.Party" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """);

        using JsonDocument evaluated = Evaluate(project);
        JsonElement items = evaluated.RootElement.GetProperty("Items");

        // The engine's packages are its projects, found by name, and copy nothing beside the game;
        // with them come the engine's generators, as Diligent.Core's package brings them.
        string[] projects = Identities(items, "ProjectReference");
        Assert.Equal(4, projects.Length);
        Assert.Contains(projects, p => p.EndsWith("Code/Foundation/Diligent.Core.Generators/Diligent.Core.Generators.csproj", StringComparison.Ordinal));
        Assert.Contains(projects, p => p.EndsWith("Code/Packages/Diligent.Game/Diligent.Game.csproj", StringComparison.Ordinal));
        Assert.Contains(projects, p => p.EndsWith("Code/Plugins/Particles/Particles.Engine/Particles.Engine.csproj", StringComparison.Ordinal));
        // A package id differs from its project's name only in case: still found.
        Assert.Contains(projects, p => p.EndsWith("Code/Foundation/Diligent.Vfs.Pak/Diligent.Vfs.Pak.csproj", StringComparison.Ordinal));
        foreach (JsonElement reference in items.GetProperty("ProjectReference").EnumerateArray())
        {
            Assert.Equal("false", reference.GetProperty("Private").GetString());

            // An output folder given to the game's build stays the game's: the default every
            // project reference takes, the SDK's own for what Diligent.Game brings in among them.
            Assert.Contains("OutputPath", reference.GetProperty("GlobalPropertiesToRemove").GetString(),
                StringComparison.Ordinal);
        }

        // A third party's package is left a package.
        Assert.Equal(["Some.Third.Party"], Identities(items, "PackageReference"));
    }

    [Fact]
    public void InACheckoutAPlayerCarriesTheEngine()
    {
        // An executable is what carries the engine's assemblies, as it would carry a package's:
        // its references to the engine's projects copy their output.
        using ProjectScratch scratch = new ProjectScratch(
            Path.Combine(AppContext.BaseDirectory, "scratch_from_source_player"));
        string root = scratch.Root;
        WriteTemplateProps(root);
        string project = Write(root, "Code/Game.Player/Game.Player.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <OutputType>Exe</OutputType>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Diligent.Player.DesktopMain" Version="$(DiligentVersion)" />
              </ItemGroup>
            </Project>
            """);

        using JsonDocument evaluated = Evaluate(project);
        JsonElement items = evaluated.RootElement.GetProperty("Items");
        JsonElement reference = Assert.Single(items.GetProperty("ProjectReference").EnumerateArray(),
            r => r.GetProperty("Identity").GetString()!.Replace('\\', '/').EndsWith(
                "Code/Player/Diligent.Player.DesktopMain/Diligent.Player.DesktopMain.csproj", StringComparison.Ordinal));
        Assert.Equal("true", reference.GetProperty("Private").GetString());
    }

    /// The game template's own props (Data/Templates/Game): the checkout found above, the source
    /// build on, the version pinned.
    private static void WriteTemplateProps(string root)
    {
        string checkout = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(checkout, "Code", "DiligentEngine.slnx")))
        {
            checkout = Path.GetDirectoryName(checkout.TrimEnd(Path.DirectorySeparatorChar))
                ?? throw new InvalidOperationException("the tests run outside an engine checkout");
        }

        foreach (string name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
        {
            File.Copy(Path.Combine(checkout, "Data", "Templates", "Game", name), Path.Combine(root, name));
        }
    }

    private static string Write(string root, string relative, string text)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private static JsonDocument Evaluate(string project)
    {
        ProcessStartInfo start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string argument in new[] { "msbuild", project, "-getItem:ProjectReference", "-getItem:PackageReference", "-nologo", "-nodeReuse:false" })
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        string errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors);
        return JsonDocument.Parse(output);
    }

    private static string[] Identities(JsonElement items, string kind)
    {
        if (!items.TryGetProperty(kind, out JsonElement list))
        {
            return [];
        }

        string[] identities = new string[list.GetArrayLength()];
        int i = 0;
        foreach (JsonElement item in list.EnumerateArray())
        {
            identities[i++] = item.GetProperty("Identity").GetString()!.Replace('\\', '/');
        }

        return identities;
    }
}
