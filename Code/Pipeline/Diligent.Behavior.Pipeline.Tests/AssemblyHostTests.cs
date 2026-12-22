using System;
using System.IO;
using System.Reflection;
using Xunit;

namespace Diligent.Behavior.Pipeline.Tests;

/// Registering a game's classes so the engine can MAKE them, which is a different thing from
/// describing them and the thing a running editor needs.
///
/// THE GAP THIS CLOSES, observed in a running editor rather than reasoned about: with the class
/// cooked and nothing loaded, the editor answered "no behavior class 'Turret' is registered in
/// this build" and disabled the slot, and its behavior_list reported zero classes.
[Collection("BehaviorProjectBuild")]
public class AssemblyHostTests
{
    private const string Scratch = "scratch_behavior_host";

    [Fact]
    public void AGamesClassesAreRegisteredAndCanBeMade()
    {
        string assembly = BuildFixture("Made", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "",
            "public sealed class Turret : EntityBehavior",
            "{",
            "    private float m_spin = 1.5f;",
            "    public Turret() { Properties.Bind(\"spin\", () => m_spin, v => m_spin = v); }",
            "}",
            "",
            "public sealed class Campaign : RunBehavior { }",
            "public abstract class Shared : EntityBehavior { }",
            "public sealed class Helper { }",
        ]));

        BehaviorRegistry registry = new BehaviorRegistry();
        using BehaviorAssemblyHost? host = BehaviorAssemblyHost.Load([assembly], registry,
            out string fault);

        Assert.NotNull(host);
        Assert.Equal(string.Empty, fault);

        // Two: the abstract base cannot be made and the helper is not a behaviour.
        Assert.Equal(2, host!.Names.Count);
        Assert.Contains("Turret", host.Names);
        Assert.Contains("Campaign", host.Names);
        Assert.Equal(2, registry.Count);

        // MADE, not described: the registry answers a real instance, which is what the engine
        // needs and what the describer deliberately throws away.
        Behavior? made = registry.Create("Turret");
        Assert.NotNull(made);
        Assert.IsType<EntityBehavior>(made, exactMatch: false);
        Assert.True(made!.Properties.TryRead("spin", out BehaviorValue spin));
        Assert.Equal(1.5f, spin.AsFloat(), 3);
    }

    [Fact]
    public void UnloadingTakesTheClassesBackOut()
    {
        string assembly = BuildFixture("Reloaded", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ]));

        BehaviorRegistry registry = new BehaviorRegistry();

        // The host's own classes, under source nought, must survive a game's unload.
        registry.Register("Host.Own", () => new HostOwnBehavior());

        BehaviorAssemblyHost? host = BehaviorAssemblyHost.Load([assembly], registry, out _);
        Assert.NotNull(host);
        Assert.Equal(2, registry.Count);

        host!.Unload();

        // The game's class is gone and the host's own is not, which is what lets a rebuild
        // replace one without disturbing the other.
        Assert.Equal(1, registry.Count);
        Assert.Null(registry.Create("Turret"));
        Assert.NotNull(registry.Create("Host.Own"));
        Assert.Empty(host.Names);
    }

    [Fact]
    public void TheLoadedAssemblyIsNotLockedSoAuthorsCanRebuild()
    {
        string assembly = BuildFixture("Unlocked", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Turret : EntityBehavior { }",
        ]));

        BehaviorRegistry registry = new BehaviorRegistry();
        using BehaviorAssemblyHost? host = BehaviorAssemblyHost.Load([assembly], registry, out _);
        Assert.NotNull(host);
        Assert.Contains("Turret", host!.Names);

        // THE AUTHORING LOOP DEPENDS ON THIS. The editor keeps a game's assembly loaded so its
        // classes can be made, and loading by PATH would hold the file open: the author's next
        // build then fails with MSB3021, "Unable to copy file ... because it is being used by
        // another process", which is how this was found. Opening the file for writing with no
        // sharing is the same thing the compiler does when it replaces it.
        using FileStream replaceable = new FileStream(assembly, FileMode.Open, FileAccess.Write,
            FileShare.None);
        Assert.True(replaceable.CanWrite);
    }

    /// A class is registered by its full type name, so two sharing a short name in different
    /// namespaces are both there, and a nested class's names are joined by a dot.
    [Fact]
    public void ClassesAreRegisteredByTheirFullNames()
    {
        string assembly = BuildFixture("FullNames", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "namespace Lantern.Doors { public sealed class Gate : EntityBehavior { } }",
            "namespace Lantern.Walls { public sealed class Gate : EntityBehavior { } }",
            "namespace Lantern { public static class Keep { public sealed class Tower : EntityBehavior { } } }",
        ]));

        BehaviorRegistry registry = new BehaviorRegistry();
        using BehaviorAssemblyHost? host = BehaviorAssemblyHost.Load([assembly], registry, out _);
        Assert.NotNull(host);
        Assert.Equal(3, registry.Count);
        Assert.NotNull(registry.Create("Lantern.Doors.Gate"));
        Assert.NotNull(registry.Create("Lantern.Walls.Gate"));
        Assert.NotSame(registry.Create("Lantern.Doors.Gate")!.GetType(), registry.Create("Lantern.Walls.Gate")!.GetType());
        Assert.NotNull(registry.Create("Lantern.Keep.Tower"));
        Assert.Null(registry.Create("Gate"));
    }

    [Fact]
    public void AMissingAssemblyIsAFaultWithAReason()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        Assert.Null(BehaviorAssemblyHost.Load([Path.Combine(Scratch, "NotThere.dll")], registry,
            out string fault));
        Assert.Contains("no assembly at", fault, StringComparison.Ordinal);
        Assert.Equal(0, registry.Count);
    }

    private sealed class HostOwnBehavior : EntityBehavior
    {
    }

    /// Builds a game project and answers its assembly.
    private static string BuildFixture(string name, string source)
    {
        string root = Path.Combine(Scratch, name);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);

        string contract = Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
            "Diligent.Behavior.dll");
        File.WriteAllText(Path.Combine(root, "Behaviors.cs"), source);
        string project = Path.Combine(root, name + ".csproj");
        File.WriteAllText(project, string.Join('\n',
        [
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "  <PropertyGroup>",
            "    <TargetFramework>net11.0</TargetFramework>",
            "    <Nullable>disable</Nullable>",
            "    <AssemblyName>" + name + "</AssemblyName>",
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

        BehaviorBuildResult build = BehaviorProjectBuilder.Build(project, "Debug",
            Path.Combine(root, "out"), BehaviorProjectBuilder.DefaultTimeoutSeconds,
            TestContext.Current.CancellationToken);
        Assert.True(build.Succeeded, build.Output);
        return build.AssemblyPath;
    }
}
