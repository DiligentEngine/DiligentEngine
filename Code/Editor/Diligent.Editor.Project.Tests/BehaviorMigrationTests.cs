using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A project made when a behaviour class was an asset: its references come to name the classes by
/// their types, and the class assets go.
public sealed class BehaviorMigrationTests
{
    private static readonly string[] Registered = ["Game.Orb", "Game.Director", "Village.Lamp",
        "Manor.Lamp"];

    [Fact]
    public void AShortNameIsTheOneRegisteredClassItEndsAndASharedOneIsReported()
    {
        Assert.Equal("Game.Orb", BehaviorReferenceMigration.Resolve("Orb", Registered, out _));
        Assert.Equal("Game.Orb",
            BehaviorReferenceMigration.Resolve("Game.Orb", Registered, out _));

        Assert.Null(BehaviorReferenceMigration.Resolve("Lamp", Registered, out string shared));
        Assert.Contains("Village.Lamp", shared, StringComparison.Ordinal);
        Assert.Contains("Manor.Lamp", shared, StringComparison.Ordinal);
        Assert.Null(BehaviorReferenceMigration.Resolve("Ghost", Registered, out string missing));
        Assert.Contains("no class 'Ghost'", missing, StringComparison.Ordinal);
    }

    /// Only a behaviour payload's version moves, and only the ids of known class assets change; the
    /// nil id, which named no class, comes to name none.
    [Fact]
    public void ABehaviourPayloadOfVersionOneIsStampedTwoAndItsKnownIdsNamed()
    {
        Guid orb = Guid.Parse("57a00253-b7f9-4245-bf96-53bcd6d0901b");
        Guid unknown = Guid.Parse("11111111-2222-3333-4444-555555555555");
        ulong behavior = TypeId.Of(BehaviorClassNames.ComponentTypeId);
        ulong other = TypeId.Of("mesh");
        string text = string.Create(CultureInfo.InvariantCulture, $"""
            <u64 name="type">{behavior}</u64>
            <u32 name="version">1</u32>
            <string name="class">{orb}</string>
            <string name="class">{unknown}</string>
            <string name="class">{Guid.Empty}</string>
            <u64 name="type">{other}</u64>
            <u32 name="version">1</u32>
            """);

        string rewritten = BehaviorReferenceMigration.RewriteText(text,
            new Dictionary<Guid, string> { [orb] = "Game.Orb" });

        Assert.Contains($"<u64 name=\"type\">{behavior}</u64>\n<u32 name=\"version\">2</u32>",
            rewritten, StringComparison.Ordinal);
        Assert.Contains($"<u64 name=\"type\">{other}</u64>\n<u32 name=\"version\">1</u32>",
            rewritten, StringComparison.Ordinal);
        Assert.Contains("<string name=\"class\">Game.Orb</string>", rewritten,
            StringComparison.Ordinal);
        Assert.Contains($"<string name=\"class\">{unknown}</string>", rewritten,
            StringComparison.Ordinal);
        Assert.Contains("<string name=\"class\"/>", rewritten, StringComparison.Ordinal);
        Assert.DoesNotContain(Guid.Empty.ToString(), rewritten, StringComparison.Ordinal);
    }

    /// A scene of version 1, its entity's behaviour and its Level naming class assets, and a
    /// manifest naming the run behaviour's: each names its class after, and the scene reads so; the
    /// class assets the game declares go, and the one it cannot name stays.
    [Fact]
    public void AProjectWithClassAssetsNamesItsClassesByTypeAndLosesTheAssets()
    {
        string dir = IoPath.Join(FileSystem.CurrentDirectory, "scratch_behavior_migration");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            Guid sceneId;
            Guid orb;
            Guid director;
            Guid lamp;
            using (EditorProject? project = EditorProject.Open(dir))
            {
                Assert.NotNull(project);
                Group root = project.SourceDb.RootGroup;
                orb = ClassAsset(root, "Orb", "Orb");
                director = ClassAsset(root, "Director", "Game.Director");
                lamp = ClassAsset(root, "Lamp", "Lamp");
                Instance? level = root.CreateInstance("Level",
                    McpDocumentNames.SceneDocumentName);
                Assert.NotNull(level);
                sceneId = level.Id;

                // Written as version 1 was: the ids where the names go, stamped 1.
                using (Scene authored = new Scene("authored"))
                {
                    EngineSceneComposition.AddAllSceneManagers(authored);
                    EntityHandle spawner = authored.CreateEntity("Spawner");
                    BehaviorComponentManager behaviors =
                        authored.GetSystem<BehaviorComponentManager>()!;
                    Assert.True(behaviors.AddBehavior(spawner, orb.ToString("D")));
                    Assert.True(behaviors.AddBehavior(spawner, lamp.ToString("D")));
                    SceneBehaviorSettings settings = (SceneBehaviorSettings)authored
                        .GetSystem<BehaviorSystem>()!.Settings!;
                    settings.BehaviorClass = director.ToString("D");
                    Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
                }

                AsVersionOne(level);
                project.Settings.RunBehaviorIdBeforeClassNames = director;

                BehaviorMigrationReport report = BehaviorReferenceMigration.Run(project, Registered);
                Assert.Equal(1, report.SourcesRewritten);
                Assert.Equal(2, report.ClassAssetsRemoved);
                Assert.True(report.RunBehaviorNamed);
                string unnamed = Assert.Single(report.Unnamed);
                Assert.Contains("Lamp", unnamed, StringComparison.Ordinal);

                Assert.Null(project.SourceDb.GetInstance(orb));
                Assert.Null(project.SourceDb.GetInstance(director));
                Assert.NotNull(project.SourceDb.GetInstance(lamp));

                // Again: nothing left to do but the class it cannot name.
                BehaviorMigrationReport again = BehaviorReferenceMigration.Run(project, Registered);
                Assert.False(again.Changed);
            }

            using (EditorProject? reopened = EditorProject.Open(dir))
            {
                Assert.NotNull(reopened);
                Assert.Equal("Game.Director", reopened.Settings.RunBehaviorClass);
                Instance? level = reopened.SourceDb.GetInstance(sceneId);
                Assert.NotNull(level);
                using Scene read = new Scene("read");
                EngineSceneComposition.AddAllSceneManagers(read);
                Assert.True(SceneStorage.LoadScene(level, read).IsOk);
                EntityHandle spawner = read.FindEntityByName("Spawner");
                List<AttachedBehavior> attached =
                    read.GetSystem<BehaviorComponentManager>()!.Get(spawner).Behaviors!;
                Assert.Equal("Game.Orb", attached[0].BehaviorClass);
                Assert.Equal(lamp.ToString("D"), attached[1].BehaviorClass);
                SceneBehaviorSettings settings =
                    (SceneBehaviorSettings)read.GetSystem<BehaviorSystem>()!.Settings!;
                Assert.Equal("Game.Director", settings.BehaviorClass);
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A class asset as the engine wrote one before its type left: the envelope's text alone.
    private static Guid ClassAsset(Group root, string name, string className)
    {
        Instance? asset = root.CreateInstance(name, BehaviorReferenceMigration.ClassAssetType);
        Assert.NotNull(asset);
        string envelope = $"""
            <root>
            	<string name="guid">{asset.Id:D}</string>
            	<string name="typeName">{BehaviorReferenceMigration.ClassAssetType}</string>
            	<string name="source"/>
            	<object name="payload">
            		<object>
            			<string name="fileName"/>
            			<string name="className">{className}</string>
            			<string name="projectPath"/>
            			<string name="declaredIn">Behaviors.cs</string>
            		</object>
            	</object>
            </root>
            """;
        IWritableFileSystem mount = Assert.IsAssignableFrom<IWritableFileSystem>(
            root.Database.Mount);
        Assert.True(mount.Save(asset.EnvelopePath(), Encoding.UTF8.GetBytes(envelope)).IsOk);
        Assert.Equal(className, BehaviorReferenceMigration.ClassNameOf(asset));
        return asset.Id;
    }

    /// The scene's behaviour payloads stamped 1, as an engine before names wrote them: the text is
    /// otherwise the same.
    private static void AsVersionOne(Instance scene)
    {
        IStream? stream = scene.ReadData(ExportStaging.SceneStream);
        Assert.NotNull(stream);
        byte[] bytes = new byte[(int)stream.Size()];
        Assert.Equal(bytes.Length, stream.Read(bytes));
        (stream as IDisposable)?.Dispose();
        string text = Encoding.UTF8.GetString(bytes);
        foreach (string stored in new[] { BehaviorClassNames.ComponentTypeId,
                     BehaviorClassNames.SettingsTypeId })
        {
            string type = TypeId.Of(stored).ToString(CultureInfo.InvariantCulture);
            text = System.Text.RegularExpressions.Regex.Replace(text,
                $"(<u64 name=\"type\">{type}</u64>\\s*<u32 name=\"version\">)2(</u32>)",
                "${1}1${2}");
        }

        Assert.Contains(">1</u32>", text, StringComparison.Ordinal);
        Assert.True(scene.WriteData(ExportStaging.SceneStream, Encoding.UTF8.GetBytes(text),
            StreamEncoding.Text).IsOk);
    }
}
