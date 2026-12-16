using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The engine checkout an export builds a game's player from: where it is, and which of the
/// engine's own plugin parts a project enables; and the game package's name.
public sealed class EngineCheckoutTests
{
    /// A project's name gives its game package's: only its letters and digits, and a name that
    /// would not start with a letter gets "Game" in front.
    [Fact]
    public void TheGamesNameIsTheProjectsLettersAndDigits()
    {
        Assert.Equal("SkyHopper", GamePackage.NameFor("Sky Hopper"));
        Assert.Equal("Game2Fast", GamePackage.NameFor("2 Fast!"));
        Assert.Equal("Game", GamePackage.NameFor(string.Empty));
    }

    /// A checkout is a data root beside a Code folder with the engine's solution and the players'
    /// startup projects in it. Anywhere else (a distribution's data root) is no checkout.
    [Fact]
    public void ACheckoutIsADataRootBesideTheEnginesCode()
    {
        using Bed bed = new Bed();
        Assert.True(EngineCheckout.Find(IoPath.Join(bed.Checkout, "Data"), out string found));
        Assert.Equal(bed.Checkout, found);
        Assert.True(EngineCheckout.Find($"{bed.Checkout}/Data/", out found),
            "a trailing slash too");
        Assert.True(EngineCheckout.Find($"{Bed.RootName}/checkout/Data", out found)
            && (found == bed.Checkout), "a relative data root, made absolute");
        Assert.False(EngineCheckout.Find(IoPath.Join(bed.Root, "elsewhere", "Data"), out found));
        Assert.Empty(found);
        Assert.False(EngineCheckout.Find(string.Empty, out found));
    }

    /// A player links the engine's plugins the project enables on its platform and no other, so a
    /// game that leaves physics off carries no Jolt; a project's own package is not one of them.
    [Fact]
    public void ThePartsAreTheEnginesPluginsTheProjectEnablesOnThePlatform()
    {
        using Bed bed = new Bed();
        OfficialPlugin(bed, "Physics", "physics");
        OfficialPlugin(bed, "PhysicsJolt", "physics_jolt");
        OfficialPlugin(bed, "Particles", "particles");
        OfficialPlugin(bed, "Terrain", "terrain");
        ProjectSettings settings = new ProjectSettings();
        foreach (string id in (string[])["physics_jolt", "physics", "particles"])
        {
            settings.Plugins.Add(new EnabledPlugin { Id = id });
        }

        settings.Plugins.Add(new EnabledPlugin { Id = "game", Path = "Plugins/Game" });

        // Particles on another platform alone.
        settings.FindPlugin("particles")!.Platforms.Add(
            (PluginHost.HostPlatform == "Web") ? "Linux64" : "Web");

        List<string> parts = [];
        EngineCheckout.PluginParts(bed.Checkout, settings, parts);
        Assert.Equal(2, parts.Count);
        Assert.EndsWith("Physics.Engine.csproj", parts[0], StringComparison.Ordinal);
        Assert.EndsWith("PhysicsJolt.Engine.csproj", parts[1], StringComparison.Ordinal);
        Assert.True(IoPath.IsPathRooted(parts[0]), "by absolute path");

        // None enabled: none.
        parts.Clear();
        EngineCheckout.PluginParts(bed.Checkout, new ProjectSettings(), parts);
        Assert.Empty(parts);
    }

    /// An engine plugin's manifest in the checkout's Code/Plugins/&lt;folder&gt;: its Engine part, on
    /// this host's platform.
    private static void OfficialPlugin(Bed bed, string folder, string id)
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Name = id,
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        Bed.Write(bed.Checkout, $"Code/Plugins/{folder}/Plugin.xml", xml!);
    }

    /// A checkout with the files Find reads: the engine's solution and the players' startups.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            _ = FileSystem.RemoveDirectoryRecursive(RootName);
            Root = IoPath.Join(FileSystem.CurrentDirectory, RootName);
            Checkout = IoPath.Join(Root, "checkout");
            Write(Checkout, "Code/DiligentEngine.slnx", "<Solution>\n</Solution>\n");
            Write(Checkout, $"Code/{PlayerProject.DesktopStartupProject}", string.Empty);
            Write(Checkout, $"Code/{PlayerProject.WebStartupProject}", string.Empty);
            Assert.True(FileSystem.CreateDirectory(IoPath.Join(Checkout, "Data")));
        }

        public static string RootName => "scratch_engine_checkout";

        public string Root { get; }

        public string Checkout { get; }

        public static void Write(string directory, string relative, string text)
        {
            string path = IoPath.Join(directory, relative);
            string? parent = IoPath.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
            {
                _ = System.IO.Directory.CreateDirectory(parent);
            }

            File.WriteAllText(path, text);
        }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(RootName);
    }
}
