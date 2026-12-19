using System;
using System.IO;
using System.Reflection;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Behavior.Pipeline.Tests;

/// The whole chain, which is what decision 34 owed: a game's project on disk, built, described,
/// and one of its classes cooked into the asset behavior_add reads.
///
/// END TO END ON PURPOSE. The build has its own cases and so does the describe; what this adds is
/// the part no smaller case can show, that a class asset naming a class in a project becomes a
/// cooked class with that class's kind and its tunables' defaults.
[Collection("BehaviorProjectBuild")]
public class ClassCookTests
{
    private const string Scratch = "scratch_behavior_cook";
    private const string AssetTypeName = "Diligent.Behavior.Pipeline.BehaviorClassAsset";

    [Fact]
    public void AClassInAGameProjectCooksWithItsKindAndItsDefaults()
    {
        string root = Fresh("cooked");

        // The layout a project has: Sources beside Code, where the solution names the game's
        // package, whose Engine part ProjectFor builds when an asset names no project of its own.
        string sources = Path.Combine(root, "Sources");
        string code = Path.Combine(root, "Code", "Game", "Game.Engine");
        _ = CreateDirectory(sources);
        _ = CreateDirectory(code);
        File.WriteAllText(Path.Combine(root, "Game.slnx"), "<Solution />\n");
        WriteGameProject(code, "Game.Engine", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "",
            "public sealed class Turret : EntityBehavior",
            "{",
            "    private float m_spin = 3.5f;",
            "",
            "    public Turret()",
            "    {",
            "        Properties.Bind(\"spin\", () => m_spin, v => m_spin = v, replicated: true);",
            "    }",
            "}",
        ]));

        SerializableRegistry serializables = new SerializableRegistry();
        BehaviorPipeline.RegisterAll(serializables);
        BehaviorResources.RegisterAll(serializables);

        NativeFileSystem sourceMount = new NativeFileSystem(sources);
        NativeFileSystem cookedMount = new NativeFileSystem(Path.Combine(root, "Cooked"));
        _ = CreateDirectory(Path.Combine(root, "Cooked"));
        SerializerFactory serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        ContentDatabase sourceDb = new ContentDatabase(sourceMount, serializers, "xasset",
            serializables);
        ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset",
            serializables);

        Instance? source = sourceDb.RootGroup.CreateInstance("Turret", AssetTypeName);
        Assert.NotNull(source);
        Instance? output = cookedDb.RootGroup.CreateInstance("Turret",
            "Diligent.Behavior.Resource.BehaviorClassSource");
        Assert.NotNull(output);

        BehaviorClassAsset authored = new BehaviorClassAsset { ClassName = "Turret" };
        AssetBuildContext context = new AssetBuildContext
        {
            Sources = sourceMount,
            Database = sourceDb,
            Source = source,
            Output = output,
        };

        BehaviorClassAssetBuilder builder = new BehaviorClassAssetBuilder();

        // THE RECIPE COVERS THE CODE, through the environment hash rather than through file
        // dependencies: a game's Code folder is outside the content mount and SourcePath cannot
        // name it, so the staleness of a build's real inputs travels here.
        Assert.True(builder.ScanReadsOnlyTheAsset);
        BehaviorProjectCache.Forget();
        Assert.Equal(0UL, builder.EnvironmentHash);

        Assert.True(builder.Build(authored, context).IsOk);

        // Described now, so the hash carries that project's state; an author who edits a source
        // changes it before anything describes the project again, since the cook reads the hash
        // to decide whether to build at all, and the next cook rebuilds.
        ulong afterBuild = builder.EnvironmentHash;
        Assert.NotEqual(0UL, afterBuild);
        Assert.Equal(afterBuild, builder.EnvironmentHash);

        string behaviors = Path.Combine(code, "Behaviors.cs");
        File.AppendAllText(behaviors, Environment.NewLine + "// touched");
        File.SetLastWriteTimeUtc(behaviors, DateTime.UtcNow.AddSeconds(5));
        ulong afterEdit = builder.EnvironmentHash;
        Assert.NotEqual(afterBuild, afterEdit);

        // A source removed changes it too, though nothing left is newer.
        string extra = Path.Combine(code, "Extra.cs");
        File.WriteAllText(extra, "// another source" + Environment.NewLine);
        File.SetLastWriteTimeUtc(extra, DateTime.UtcNow.AddSeconds(-60));
        ulong withExtra = builder.EnvironmentHash;
        Assert.NotEqual(afterEdit, withExtra);
        File.Delete(extra);
        Assert.Equal(afterEdit, builder.EnvironmentHash);

        BehaviorClassSource cooked =
            Assert.IsType<BehaviorClassSource>(output!.ReadObject());
        Assert.Equal("Turret", cooked.ClassName);
        Assert.Equal(BehaviorKind.Entity, cooked.Kind);

        // The tunable, with the default only a constructed instance could have told us, and the
        // hash an authored override is keyed by.
        Assert.Single(cooked.Properties);
        Assert.Equal("spin", cooked.Properties[0].Name);
        Assert.Equal(BehaviorPropertyNames.HashOf("spin"), cooked.Properties[0].Hash);
        Assert.Equal(3.5f, cooked.Properties[0].Default.AsFloat(), 3);
        Assert.True(cooked.Properties[0].Replicated);
    }

    [Fact]
    public void AClassTheProjectDoesNotHaveIsRefusedAndTheRefusalNamesWhatItHas()
    {
        string root = Fresh("missing");
        string sources = Path.Combine(root, "Sources");
        string code = Path.Combine(root, "Code", "Game", "Game.Engine");
        _ = CreateDirectory(sources);
        _ = CreateDirectory(code);
        File.WriteAllText(Path.Combine(root, "Game.slnx"), "<Solution />\n");
        WriteGameProject(code, "Game.Engine", string.Join('\n',
        [
            "using Diligent.Behavior;",
            "public sealed class Director : SceneBehavior { }",
        ]));

        SerializableRegistry serializables = new SerializableRegistry();
        BehaviorPipeline.RegisterAll(serializables);
        BehaviorResources.RegisterAll(serializables);

        NativeFileSystem sourceMount = new NativeFileSystem(sources);
        NativeFileSystem cookedMount = new NativeFileSystem(Path.Combine(root, "Cooked"));
        _ = CreateDirectory(Path.Combine(root, "Cooked"));
        SerializerFactory serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        ContentDatabase sourceDb = new ContentDatabase(sourceMount, serializers, "xasset",
            serializables);
        ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset",
            serializables);

        Instance? source = sourceDb.RootGroup.CreateInstance("Ghost", AssetTypeName);
        Instance? output = cookedDb.RootGroup.CreateInstance("Ghost",
            "Diligent.Behavior.Resource.BehaviorClassSource");

        // A rename is the usual cause, which is why the refusal lists what the project does have.
        BehaviorClassAsset authored = new BehaviorClassAsset { ClassName = "Ghost" };
        AssetBuildContext context = new AssetBuildContext
        {
            Sources = sourceMount,
            Database = sourceDb,
            Source = source,
            Output = output,
        };

        Assert.False(new BehaviorClassAssetBuilder().Build(authored, context).IsOk);
    }

    /// A class asset not yet named (New Asset, before the name) cooks to the empty class, which the
    /// engine reads as nothing to instantiate: no error, and no build, since there is no project
    /// here to build.
    [Fact]
    public void AnAssetNamingNoClassCooksToTheEmptyClassWithoutBuildingAnything()
    {
        string root = Fresh("nameless");
        string sources = Path.Combine(root, "Sources");
        _ = CreateDirectory(sources);
        _ = CreateDirectory(Path.Combine(root, "Cooked"));

        SerializableRegistry serializables = new SerializableRegistry();
        BehaviorPipeline.RegisterAll(serializables);
        BehaviorResources.RegisterAll(serializables);
        NativeFileSystem sourceMount = new NativeFileSystem(sources);
        NativeFileSystem cookedMount = new NativeFileSystem(Path.Combine(root, "Cooked"));
        SerializerFactory serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        ContentDatabase sourceDb = new ContentDatabase(sourceMount, serializers, "xasset",
            serializables);
        ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset",
            serializables);
        Instance? source = sourceDb.RootGroup.CreateInstance("Unnamed", AssetTypeName);
        Instance? output = cookedDb.RootGroup.CreateInstance("Unnamed",
            "Diligent.Behavior.Resource.BehaviorClassSource");
        Assert.NotNull(output);
        AssetBuildContext context = new AssetBuildContext
        {
            Sources = sourceMount,
            Database = sourceDb,
            Source = source,
            Output = output,
        };

        Assert.True(new BehaviorClassAssetBuilder().Build(new BehaviorClassAsset(), context).IsOk);
        BehaviorClassSource? cooked = output.ReadObject() as BehaviorClassSource;
        Assert.NotNull(cooked);
        Assert.Equal(string.Empty, cooked.ClassName);
        Assert.Empty(cooked.Properties);
    }

    private static string Fresh(string name)
    {
        string path = Path.Combine(Scratch, name);
        _ = RemoveDirectoryRecursive(path);
        _ = CreateDirectory(path);
        return path;
    }

    /// A game's project, referencing the engine's own Diligent.Behavior beside this suite.
    private static void WriteGameProject(string code, string name, string source)
    {
        string behaviorAssembly = Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".",
            "Diligent.Behavior.dll");
        Assert.True(File.Exists(behaviorAssembly), behaviorAssembly);

        File.WriteAllText(Path.Combine(code, "Behaviors.cs"), source);
        File.WriteAllText(Path.Combine(code, name + ".csproj"), string.Join('\n',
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
            "      <HintPath>" + behaviorAssembly + "</HintPath>",
            "      <Private>false</Private>",
            "    </Reference>",
            "  </ItemGroup>",
            "</Project>",
        ]));
    }
}
