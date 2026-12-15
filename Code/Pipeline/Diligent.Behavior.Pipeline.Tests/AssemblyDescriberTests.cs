using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Diligent.Behavior.Pipeline.Tests;

/// Describing a game's assembly: the classes, their kinds, their declared tunables with the
/// defaults a fresh instance holds, and the subscriptions they take out.
///
/// A REAL GAME PROJECT, BUILT: the fixture writes a .csproj that references the engine's own
/// Diligent.Behavior.dll beside this suite, builds it with the layer under it, and describes what
/// came out. Nothing here mocks the contract, because the thing being tested IS whether a
/// separately compiled assembly's behaviours can be read at all.
[Collection("BehaviorProjectBuild")]
public class AssemblyDescriberTests
{
    private const string Scratch = "scratch_behavior_describe";

    [Fact]
    public void TheClassesTheirKindsAndTheirTunablesComeBack()
    {
        BehaviorAssemblyDescription description = BuildAndDescribe("Game", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "",
            "public sealed class Turret : EntityBehavior",
            "{",
            "    private float m_spin = 2.5f;",
            "    private bool m_armed = true;",
            "",
            "    public Turret()",
            "    {",
            "        Properties.Bind(\"spin\", () => m_spin, v => m_spin = v);",
            "        Properties.Bind(\"armed\", () => m_armed, v => m_armed = v, replicated: true);",
            "        Messages.Subscribe(\"fire\", () => { });",
            "    }",
            "}",
            "",
            "public sealed class Director : SceneBehavior { }",
            "public sealed class Campaign : RunBehavior { }",
            "public sealed class Helper { public int Unused; }",
            "public abstract class HalfWay : EntityBehavior { }",
        ]));

        Assert.False(description.IsFaulted, description.Fault);

        // Three behaviours: the helper is not one and the abstract base cannot be made.
        Assert.Equal(3, description.Classes.Count);

        BehaviorClassDescription turret = Find(description, "Turret");
        Assert.Equal(BehaviorKind.Entity, turret.Kind);
        Assert.Equal(BehaviorKind.Scene, Find(description, "Director").Kind);
        Assert.Equal(BehaviorKind.Run, Find(description, "Campaign").Kind);

        // The tunables, in the order declared, with the defaults a fresh instance holds: there is
        // nowhere else those values exist, which is why the describer constructs the class.
        Assert.Equal(2, turret.Properties.Count);
        Assert.Equal("spin", turret.Properties[0].Name);
        Assert.Equal(BehaviorValueKind.Float, turret.Properties[0].Kind);
        Assert.False(turret.Properties[0].Replicated);
        Assert.Equal(2.5f, turret.Properties[0].Default.AsFloat(), 3);

        Assert.Equal("armed", turret.Properties[1].Name);
        Assert.True(turret.Properties[1].Replicated);
        Assert.True(turret.Properties[1].Default.AsBool());

        // What it listens for, which the engine gates delivery on.
        Assert.Single(turret.Messages);
        Assert.Equal("fire", turret.Messages[0]);
    }

    [Fact]
    public void AClassThatCannotBeConstructedIsReportedRatherThanDropped()
    {
        BehaviorAssemblyDescription description = BuildAndDescribe("Faulty", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "using System;",
            "",
            "public sealed class Thrower : EntityBehavior",
            "{",
            "    public Thrower() { throw new InvalidOperationException(\"no\"); }",
            "}",
            "",
            "public sealed class NeedsArguments : EntityBehavior",
            "{",
            "    public NeedsArguments(int unused) { }",
            "}",
        ]));

        Assert.False(description.IsFaulted, description.Fault);
        Assert.Equal(2, description.Classes.Count);

        // Both are faults rather than omissions: a game whose class will not construct must see
        // WHY in the editor, not an empty list.
        BehaviorClassDescription thrower = Find(description, "Thrower");
        Assert.True(thrower.IsFaulted);
        Assert.Contains("InvalidOperationException", thrower.Fault, StringComparison.Ordinal);

        BehaviorClassDescription needs = Find(description, "NeedsArguments");
        Assert.True(needs.IsFaulted);
        Assert.Contains("parameterless constructor", needs.Fault, StringComparison.Ordinal);
    }

    [Fact]
    public void TheEnginesTypesAreSharedRatherThanLoadedTwice()
    {
        // The identity question, and the one that would quietly ruin everything: if the context
        // loaded its own Diligent.Behavior, a game's EntityBehavior would be a different type from
        // this suite's and every kind would come back None.
        BehaviorAssemblyDescription description = BuildAndDescribe("Shared", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Probe : EntityBehavior { }",
        ]));

        Assert.False(description.IsFaulted, description.Fault);
        Assert.Equal(BehaviorKind.Entity, Find(description, "Probe").Kind);
    }

    [Fact]
    public void AMissingAssemblyIsAFaultAndNotAThrow()
    {
        BehaviorAssemblyDescription description =
            BehaviorAssemblyDescriber.Describe(Path.Combine(Scratch, "NotThere.dll"));

        Assert.True(description.IsFaulted);
        Assert.Empty(description.Classes);
    }

    private static BehaviorClassDescription Find(BehaviorAssemblyDescription description,
        string name) =>
        description.Classes.First(c => string.Equals(c.ClassName, name, StringComparison.Ordinal));

    /// Writes a game project, builds it with layer one, and describes what it produced.
    ///
    /// REFERENCING THE ENGINE'S OWN Diligent.Behavior.dll, the copy beside this suite: a game
    /// references the engine it was built against, and pointing the fixture at this build's copy is
    /// what makes the shared-identity question above a real one rather than a staged one.
    private static BehaviorAssemblyDescription BuildAndDescribe(string name, string source)
    {
        string root = Path.Combine(Scratch, name);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        Directory.CreateDirectory(root);

        string behaviorAssembly = Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
            "Diligent.Behavior.dll");
        Assert.True(File.Exists(behaviorAssembly), behaviorAssembly);

        File.WriteAllText(Path.Combine(root, "Behaviors.cs"), source);
        string project = Path.Combine(root, name + ".csproj");
        File.WriteAllText(project, string.Join('\n',
        [
            "<Project Sdk=\"Microsoft.NET.Sdk\">",
            "  <PropertyGroup>",
            "    <TargetFramework>net11.0</TargetFramework>",
            "    <Nullable>disable</Nullable>",
            "    <AssemblyName>" + name + "</AssemblyName>",

            // A game's project is its author's: the engine's analysers are not imposed on it, and
            // a warning in a game must not fail its build.
            "    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>",
            "    <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>",
            "  </PropertyGroup>",
            "  <ItemGroup>",
            "    <Reference Include=\"Diligent.Behavior\">",
            "      <HintPath>" + behaviorAssembly + "</HintPath>",
            "      <Private>false</Private>",
            "    </Reference>",
            "  </ItemGroup>",
            "</Project>",
        ]));

        BehaviorBuildResult build = BehaviorProjectBuilder.Build(project, "Debug",
            Path.Combine(root, "out"), BehaviorProjectBuilder.DefaultTimeoutSeconds,
            TestContext.Current.CancellationToken);
        Assert.True(build.Succeeded, build.Output);
        Assert.NotEqual(string.Empty, build.AssemblyPath);

        return BehaviorAssemblyDescriber.Describe(build.AssemblyPath);
    }
}
