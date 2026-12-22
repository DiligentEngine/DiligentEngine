using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Editor.Mcp;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Registration;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// The tools that speak of the game's behaviour classes: behavior_list says what the code declares,
/// by full type name, kind and properties; scene_validate and project_health say where a scene,
/// a prefab or the project names a class that would not run.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class BehaviorClassToolsTests
{
    [Fact]
    public void BehaviorListNamesEachClassWithItsKindAndProperties()
    {
        McpServer server = new McpServer();
        BehaviorListTool.Register(server, Classes());

        JsonValue all = CallOk(server, "behavior_list", Obj());
        Assert.Equal(2, all.Get("count")!.AsInt());
        JsonValue turret = all.Get("classes")!.At(0)!;
        Assert.Equal("Tests.Mcp.Turret", turret.Get("name")!.AsString());
        Assert.Equal("Entity", turret.Get("kind")!.AsString());
        JsonValue range = turret.Get("properties")!.At(0)!;
        Assert.Equal("range", range.Get("name")!.AsString());
        Assert.Equal("Float", range.Get("kind")!.AsString());
        Assert.Equal(12.0, range.Get("default")!.AsNumber());

        // One kind only; a kind that is none of the three is refused.
        JsonValue scenes = CallOk(server, "behavior_list", With(Obj(), "kind", "scene"));
        Assert.Equal(1, scenes.Get("count")!.AsInt());
        Assert.Equal("Tests.Mcp.Arena", scenes.Get("classes")!.At(0)!.Get("name")!.AsString());
        Assert.Contains("Entity, Scene or Run",
            CallErr(server, "behavior_list", With(Obj(), "kind", "Turret")));
    }

    [Fact]
    public void SceneValidateWarnsOfAClassTheGameDoesNotRegisterOrOfTheWrongKind()
    {
        McpServer server = new McpServer();
        SceneTools.Register(server, new ProjectSession(), Classes());
        string xml = SceneText();

        JsonValue report = CallOk(server, "scene_validate", With(Obj(), "xml", xml));
        Assert.True(report.Get("valid")!.AsBool());
        string warnings = report.Get("warnings")!.ToString();
        Assert.Equal(3, report.Get("warnings")!.Count);
        Assert.Contains("entity 'guard' behaviour 1: no behaviour class 'Tests.Mcp.Gone'", warnings);
        Assert.Contains("entity 'guard' behaviour 2: 'Tests.Mcp.Arena' derives from SceneBehavior",
            warnings);
        Assert.Contains("the scene's Level: 'Tests.Mcp.Turret' derives from EntityBehavior",
            warnings);

        // A host with no game code loaded says so once, rather than calling each class missing.
        McpServer bare = new McpServer();
        SceneTools.Register(bare, new ProjectSession(),
            new BehaviorClassCatalog(new BehaviorRegistry()));
        JsonValue unchecked_ = CallOk(bare, "scene_validate", With(Obj(), "xml", xml));
        Assert.Equal(1, unchecked_.Get("warnings")!.Count);
        Assert.Contains("not checked", unchecked_.Get("warnings")!.ToString());
    }

    [Fact]
    public void ProjectHealthListsTheClassesThatWouldNotRunAndIsNotSound()
    {
        string dir = Scratch("mcp_behavior_health");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            McpServer server = new McpServer();
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOpenTools.Register(server, session, new ProjectOwner());
            ProjectHealthTool.Register(server, session, builders, Classes());
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Classes"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            JsonValue clean = CallOk(server, "project_health", Obj());
            Assert.True(clean.Get("sound")!.AsBool());
            Assert.True(clean.Get("behaviorClassesChecked")!.AsBool());
            Assert.Equal(0, clean.Get("behaviorClasses")!.Count);

            // A scene naming classes that would not run, and a run behaviour that is an entity's.
            using (Scene authored = Authored())
            {
                Instance instance = session.Project!.SourceDb.RootGroup.CreateInstance("arena",
                    McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);
            }

            session.Project!.Settings.RunBehaviorClass = "Tests.Mcp.Turret";
            JsonValue health = CallOk(server, "project_health", Obj());
            Assert.False(health.Get("sound")!.AsBool());
            JsonValue classes = health.Get("behaviorClasses")!;
            Assert.Equal(4, classes.Count);
            Assert.Equal("arena", classes.At(0)!.Get("name")!.AsString());
            Assert.Equal("the project's run behaviour", classes.At(3)!.Get("where")!.AsString());
            Assert.Contains("derives from EntityBehavior, and this slot needs RunBehavior",
                classes.At(3)!.Get("problem")!.AsString());
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// An entity behaviour and a Level, each by its own registration.
    private static BehaviorClassCatalog Classes()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        registry.Register<McpTurret>("Tests.Mcp.Turret");
        registry.Register<McpArena>("Tests.Mcp.Arena");
        return new BehaviorClassCatalog(registry);
    }

    /// A guard with a turret, a class that is gone and a Level on an entity; the Level an entity's.
    private static Scene Authored()
    {
        Scene authored = new Scene("arena");
        EngineSceneComposition.AddAllSceneManagers(authored);
        EntityHandle guard = authored.CreateEntity("guard");
        BehaviorComponentManager behaviors = authored.GetSystem<BehaviorComponentManager>()!;
        Assert.True(behaviors.AddBehavior(guard, "Tests.Mcp.Turret"));
        Assert.True(behaviors.AddBehavior(guard, "Tests.Mcp.Gone"));
        Assert.True(behaviors.AddBehavior(guard, "Tests.Mcp.Arena"));
        ((SceneBehaviorSettings)authored.GetSystem<BehaviorSystem>()!.Settings!).BehaviorClass =
            "Tests.Mcp.Turret";
        return authored;
    }

    private static string SceneText()
    {
        using Scene authored = Authored();
        return SceneStorage.SourceText(authored, true).Value;
    }
}

/// An entity behaviour with one tunable, bound in code.
public sealed class McpTurret : EntityBehavior
{
    private float m_range = 12.0f;

    public McpTurret()
    {
        Properties.Bind("range", () => m_range, value => m_range = value);
    }
}

/// A Level with no tunables.
public sealed class McpArena : SceneBehavior
{
}
