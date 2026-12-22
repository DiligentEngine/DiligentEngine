using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// What a project names as behaviour classes, checked against what the game's code declares: a
/// class it does not declare, with the nearest it does, and one of the wrong kind for its slot.
public sealed class BehaviorClassCheckTests
{
    [Fact]
    public void AMissingClassOffersTheNearestOfItsKind()
    {
        BehaviorClassCatalog classes = Classes();

        // Moved to another namespace, or misspelt: the class of the slot's kind that is nearest.
        string? moved = BehaviorClassCheck.ProblemOf(classes, "Old.Lantern", BehaviorKind.Entity);
        Assert.Contains("no behaviour class 'Old.Lantern'", moved);
        Assert.Contains("(nearest: Game.Props.Lantern)", moved);
        string? misspelt = BehaviorClassCheck.ProblemOf(classes, "Game.Props.Lanturn",
            BehaviorKind.Entity);
        Assert.Contains("(nearest: Game.Props.Lantern)", misspelt);

        // Nothing near: none offered; a class of another kind is never offered.
        string? far = BehaviorClassCheck.ProblemOf(classes, "Game.Spaceship", BehaviorKind.Entity);
        Assert.DoesNotContain("nearest", far);
        string? level = BehaviorClassCheck.ProblemOf(classes, "Game.Lanterns", BehaviorKind.Scene);
        Assert.DoesNotContain("nearest", level);

        // Declared, of its kind: nothing to say; of another kind: which it is and which it takes.
        Assert.Null(BehaviorClassCheck.ProblemOf(classes, "Game.Props.Lantern",
            BehaviorKind.Entity));
        Assert.Null(BehaviorClassCheck.ProblemOf(classes, string.Empty, BehaviorKind.Entity));
        Assert.Contains("derives from SceneBehavior, and this slot needs EntityBehavior",
            BehaviorClassCheck.ProblemOf(classes, "Game.Arena", BehaviorKind.Entity));
    }

    [Fact]
    public void AProjectsScenesAndRunBehaviourAreCheckedInTurn()
    {
        string dir = IoPath.Join(FileSystem.CurrentDirectory, "scratch_behavior_class_check");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Instance? level = project.SourceDb.RootGroup.CreateInstance("Level",
                McpDocumentNames.SceneDocumentName);
            Assert.NotNull(level);
            using (Scene authored = new Scene("authored"))
            {
                EngineSceneComposition.AddAllSceneManagers(authored);
                EntityHandle porch = authored.CreateEntity("Porch");
                BehaviorComponentManager behaviors =
                    authored.GetSystem<BehaviorComponentManager>()!;
                Assert.True(behaviors.AddBehavior(porch, "Game.Props.Lantern"));
                Assert.True(behaviors.AddBehavior(porch, "Game.Props.Lanturn"));
                ((SceneBehaviorSettings)authored.GetSystem<BehaviorSystem>()!.Settings!)
                    .BehaviorClass = "Game.Arena";
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            BehaviorClassCatalog classes = Classes();
            List<BehaviorClassProblem> clean = [];
            BehaviorClassCheck.Run(project, classes, clean);
            BehaviorClassProblem misspelt = Assert.Single(clean);
            Assert.Same(level, misspelt.Source);
            Assert.Equal("entity 'Porch' behaviour 1", misspelt.Where);
            Assert.Equal("Game.Props.Lanturn", misspelt.ClassName);

            // The run behaviour, last.
            project.Settings.RunBehaviorClass = "Game.Arena";
            List<BehaviorClassProblem> problems = [];
            BehaviorClassCheck.Run(project, classes, problems);
            Assert.Equal(2, problems.Count);
            Assert.Null(problems[1].Source);
            Assert.Equal("the project's run behaviour", problems[1].Where);
            Assert.Contains("this slot needs RunBehavior", problems[1].Problem);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    private static BehaviorClassCatalog Classes()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        registry.Register<CheckedLantern>("Game.Props.Lantern");
        registry.Register<CheckedArena>("Game.Arena");
        return new BehaviorClassCatalog(registry);
    }
}

public sealed class CheckedLantern : EntityBehavior
{
}

public sealed class CheckedArena : SceneBehavior
{
}
