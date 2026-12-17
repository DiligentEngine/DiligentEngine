using System;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The live editing tools over a real EditorContext holding a headless scene page whose scene
/// carries the engine's managers: building a level entity by entity, each call one undo step;
/// components added and removed; a prefab placed and linked; and the refusals.
public class SceneMcpEditToolsTests
{
    [Fact]
    public void AnAgentBuildsALevelOneUndoStepAtATime()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        EditablePage page = (EditablePage)context.AdoptPage(new EditablePage(Guid.NewGuid()))!;
        context.SetActivePage(page);

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        EditorCommandStack commands = page.Commands;
        Diligent.Scenes.Scene scene = page.EditContext.Scene;

        // An entity, placed: one undo step for the create and its transform together.
        Answer made = Call(server, "entity_create",
            "{\"name\":\"Platform\",\"position\":[1,2,3],\"yawDegrees\":90,\"scale\":[2,1,2]}");
        Assert.True(made.Ok, made.Error);
        string platformId = made.Payload!.Get("entity")!.Get("guid")!.AsString();

        JsonValue transform = made.Payload.Get("entity")!.Get("transform")!;
        Assert.Equal(2.0, transform.Get("position")!.At(1)!.AsNumber());
        Assert.Equal(2.0, transform.Get("scale")!.At(0)!.AsNumber());
        Assert.True(System.Math.Abs(transform.Get("rotation")!.At(1)!.AsNumber()
            - System.Math.Sin(System.Math.PI / 4)) < 1e-5, "a quarter turn about +Y");

        commands.Undo();
        Assert.False(scene.FindEntityByName("Platform").IsAssigned,
            "one undo takes the create and its placement back");
        commands.Redo();
        EntityHandle redone = scene.FindEntityByName("Platform");
        Assert.True(redone.IsAssigned);
        Assert.Equal(2.0f, scene.GetLocalTransform(redone).Position.Y);

        // Components by wire name, added once; removed by name.
        Answer added = Call(server, "component_add",
            "{\"entity\":\"Platform\",\"component\":\"physics.RigidBody\"}");
        Assert.True(added.Ok, added.Error);
        Assert.True(HasComponent(added.Payload!.Get("entity")!, "physics.RigidBody"));

        Answer again = Call(server, "component_add",
            "{\"entity\":\"Platform\",\"component\":\"physics.RigidBody\"}");
        Assert.StartsWith("'Platform' already has a physics.RigidBody", again.Error,
            StringComparison.Ordinal);

        Answer unknown = Call(server, "component_add",
            "{\"entity\":\"Platform\",\"component\":\"physics.Warp\"}");
        Assert.StartsWith("no component 'physics.Warp'", unknown.Error, StringComparison.Ordinal);

        Answer removed = Call(server, "component_remove",
            "{\"entity\":\"Platform\",\"component\":\"physics.RigidBody\"}");
        Assert.True(removed.Ok, removed.Error);
        Assert.False(HasComponent(removed.Payload!.Get("entity")!, "physics.RigidBody"));

        // A child made under the platform, then renamed, switched off and moved to the root in
        // one step; a parent loop is refused.
        Answer child = Call(server, "entity_create", "{\"name\":\"Lamp\",\"parent\":\"Platform\"}");
        Assert.True(child.Ok, child.Error);
        Assert.Equal(platformId, child.Payload!.Get("entity")!.Get("parent")!.AsString());

        Answer loop = Call(server, "entity_update",
            "{\"entity\":\"Platform\",\"parent\":\"Lamp\"}");
        Assert.StartsWith("an entity cannot move under itself", loop.Error,
            StringComparison.Ordinal);

        Answer updated = Call(server, "entity_update",
            "{\"entity\":\"Platform/Lamp\",\"name\":\"Torch\",\"active\":false,\"parent\":\"\","
            + "\"position\":[0,5,0]}");
        Assert.True(updated.Ok, updated.Error);
        JsonValue torch = updated.Payload!.Get("entity")!;
        Assert.Equal("Torch", torch.Get("name")!.AsString());
        Assert.False(torch.Get("active")!.AsBool());
        Assert.True(torch.Get("parent")!.IsNull);
        Assert.Equal(5.0, torch.Get("transform")!.Get("position")!.At(1)!.AsNumber());

        commands.Undo();
        EntityHandle lamp = scene.FindEntityByName("Lamp");
        Assert.True(lamp.IsAssigned);
        Assert.True(scene.IsActive(lamp));
        Assert.Equal(scene.FindEntityByName("Platform"), scene.GetParent(lamp));
        commands.Redo();

        // A prefab placed and linked to its prefab, at its position; an unknown one refused.
        Answer spawned = Call(server, "prefab_spawn", string.Create(CultureInfo.InvariantCulture,
            $"{{\"prefab\":\"{page.PrefabId}\",\"position\":[4,0,-2]}}"));
        Assert.True(spawned.Ok, spawned.Error);
        JsonValue root = spawned.Payload!.Get("entity")!;
        Assert.Equal("Crate", root.Get("name")!.AsString());
        Assert.Equal(4.0, root.Get("transform")!.Get("position")!.At(0)!.AsNumber());
        Assert.NotNull(scene.FindPrefabInstanceByRoot(Guid.Parse(root.Get("guid")!.AsString())));

        Answer missing = Call(server, "prefab_spawn", string.Create(CultureInfo.InvariantCulture,
            $"{{\"prefab\":\"{Guid.NewGuid()}\"}}"));
        Assert.StartsWith("no prefab", missing.Error, StringComparison.Ordinal);

        // A behaviour on an entity: entity_inspect lists the behaviour the component holds (its
        // class is not cooked here, so behavior_add would refuse that class).
        Guid behaviorClass = Guid.NewGuid();
        BehaviorComponentManager behaviors =
            (BehaviorComponentManager)page.EditContext.FindManager(typeof(BehaviorComponent))!;
        Assert.True(behaviors.AddBehavior(page.EditContext.Resolve(Guid.Parse(platformId)),
            behaviorClass));

        Answer inspected = Call(server, "entity_inspect", "{\"entity\":\"Platform\"}");
        Assert.True(inspected.Ok, inspected.Error);
        JsonValue? listed = null;
        JsonValue components = inspected.Payload!.Get("entity")!.Get("components")!;
        for (int i = 0; i < components.Count; i++)
        {
            if (components.At(i)!.Get("type")!.AsString() == "behavior")
            {
                listed = components.At(i)!.Get("behaviors");
            }
        }

        Assert.NotNull(listed);
        Assert.Equal(1, listed.Count);
        Assert.Equal(behaviorClass.ToString("D"), listed.At(0)!.Get("class")!.AsString());

        // Not cooked.
        Assert.True(listed.At(0)!.Get("className")!.IsNull);
        Assert.True(listed.At(0)!.Get("enabled")!.AsBool());

        Answer refused = Call(server, "behavior_add", string.Create(CultureInfo.InvariantCulture,
            $"{{\"entity\":\"Platform\",\"class\":\"{behaviorClass}\"}}"));
        Assert.Contains("is not a cooked behaviour class", refused.Error, StringComparison.Ordinal);

        // A deletion takes the subtree; while simulating, every edit is refused.
        Answer deleted = Call(server, "entity_delete", "{\"entity\":\"Platform\"}");
        Assert.True(deleted.Ok, deleted.Error);
        Assert.False(scene.FindEntityByName("Platform").IsAssigned);

        page.Simulating = true;
        Answer locked = Call(server, "entity_create", "{\"name\":\"Late\"}");
        Assert.Contains("is simulating", locked.Error, StringComparison.Ordinal);

        Answer gone = Call(server, "entity_delete", "{\"entity\":\"Nobody\"}");
        Assert.False(gone.Ok);
    }

    /// A behaviour's enum property is written and shown by its enumerator, and one its code marks
    /// read only or hidden is not written.
    [Fact]
    public void ABehaviorsEnumIsByNameAndAReadOnlyPropertyIsRefused()
    {
        const string Root = "scratch_scene_mcp_behavior";
        _ = FileSystem.RemoveDirectoryRecursive(Root);
        Assert.True(FileSystem.CreateDirectory(Root));
        SerializableRegistry serializables = new SerializableRegistry();
        BehaviorResources.RegisterAll(serializables);
        ContentDatabase database = new ContentDatabase(new NativeFileSystem(Root),
            (stream, mode) => new BinarySerializerContext(stream, mode), "asset", serializables);
        Instance stored = database.RootGroup.CreateInstance("Guard",
            "Diligent.Behavior.Resource.BehaviorClassSource")!;
        BehaviorClassSource guard = new BehaviorClassSource
        {
            ClassName = "Guard",
            Kind = BehaviorKind.Entity,
        };
        guard.Properties.Add(new BehaviorPropertyDescriptor
        {
            Name = "mode",
            Kind = BehaviorValueKind.Int,
            Default = BehaviorValue.FromInt(0),
            Display = new BehaviorPropertyDisplay
            {
                ChoiceNames = ["Idle", "Hunting"],
                ChoiceValues = [0, 5],
            },
        });
        guard.Properties.Add(new BehaviorPropertyDescriptor
        {
            Name = "kills",
            Kind = BehaviorValueKind.Int,
            Default = BehaviorValue.FromInt(0),
            Display = new BehaviorPropertyDisplay { ReadOnly = true },
        });
        Assert.True(stored.WriteObject(guard).IsOk);

        using ResourceManager resources = new ResourceManager(database);
        resources.AddFactory(new BehaviorClassFactory());
        EditorContext context = new EditorContext { Resources = resources };
        EditablePage page = (EditablePage)context.AdoptPage(new EditablePage(Guid.NewGuid()))!;
        context.SetActivePage(page);
        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);

        Assert.True(Call(server, "entity_create", "{\"name\":\"Gate\"}").Ok);
        Answer added = Call(server, "behavior_add", string.Create(CultureInfo.InvariantCulture,
            $"{{\"entity\":\"Gate\",\"class\":\"{stored.Id}\",\"properties\":{{\"mode\":\"Hunting\"}}}}"));
        Assert.True(added.Ok, added.Error);
        JsonValue components = added.Payload!.Get("entity")!.Get("components")!;
        JsonValue? shown = null;
        for (int i = 0; i < components.Count; i++)
        {
            shown ??= components.At(i)!.Get("behaviors")?.At(0)!.Get("properties")!.Get("mode");
        }

        Assert.Equal("Hunting", shown!.AsString());
        Answer unknown = Call(server, "behavior_set",
            "{\"entity\":\"Gate\",\"properties\":{\"mode\":\"Sleeping\"}}");
        Assert.Contains("takes one of: Idle, Hunting", unknown.Error, StringComparison.Ordinal);
        Answer locked = Call(server, "behavior_set",
            "{\"entity\":\"Gate\",\"properties\":{\"kills\":3}}");
        Assert.Contains("marks it read only", locked.Error, StringComparison.Ordinal);
    }

    /// A tools/call's answer: the payload when it succeeded, else the error text.
    private sealed class Answer
    {
        internal bool Ok { get; set; }

        internal JsonValue? Payload { get; set; }

        internal string Error { get; set; } = string.Empty;
    }

    /// `tool` with `argumentsJson` as its arguments, as a host would send it.
    private static Answer Call(McpServer server, string tool, string argumentsJson)
    {
        JsonValue parameters = JsonValue.MakeObject();
        parameters.Set("name", JsonValue.MakeString(tool));
        parameters.Set("arguments", JsonValue.Parse(argumentsJson));

        JsonValue request = JsonValue.MakeObject();
        request.Set("jsonrpc", JsonValue.MakeString("2.0"));
        request.Set("id", JsonValue.MakeNumber(1));
        request.Set("method", JsonValue.MakeString("tools/call"));
        request.Set("params", parameters);

        Assert.Equal(LineState.Answered,
            server.HandleLine(request.ToString(), out string reply));

        JsonValue response = JsonValue.Parse(reply);
        JsonValue? result = response.Get("result");
        Assert.NotNull(result);

        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")?.At(0)?.Get("text")?.AsString() ?? string.Empty;
        return new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };
    }

    /// Whether the entity carries the component `wire` names.
    private static bool HasComponent(JsonValue entity, string wire)
    {
        JsonValue? components = entity.Get("components");
        for (int i = 0; i < (components?.Count ?? 0); i++)
        {
            if (components!.At(i)?.Get("type")?.AsString() == wire)
            {
                return true;
            }
        }

        return false;
    }

    /// A scene page to the editor: a real edit context over a scene with the engine's managers,
    /// and a prefab resolver answering one prefab.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
        Justification = "A test page's scene lives as long as the page; the suite drops both.")]
    private sealed class EditablePage : EditorPage, ISceneEditorPage
    {
        private readonly Diligent.Scenes.Scene m_scene = new Diligent.Scenes.Scene("level");
        private readonly SceneEditContext m_edit;
        private readonly ViewportCapture m_capture = new ViewportCapture();

        public bool Simulating;

        public Guid PrefabId { get; } = Guid.NewGuid();

        internal EditablePage(Guid asset)
        {
            InstanceId = asset;
            EngineSceneComposition.AddAllSceneManagers(m_scene);
            _ = m_scene.AddSystem<HealthManager>();
            m_edit = new SceneEditContext(m_scene, Commands);
            m_edit.SetPrefabResolver(id =>
            {
                if (id != PrefabId)
                {
                    return null;
                }

                MemoryStream stream = new MemoryStream();
                _ = stream.Write([.. PrefabPayloads.Capture("Crate", 7)]);
                _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
                return stream;
            });
        }

        public override string Title => "Level";

        public SceneEditContext EditContext => m_edit;

        public bool IsSimulating => Simulating;

        public bool IsPaused => false;

        public ViewportToolManager? ViewportTools => null;

        public GizmoController? Gizmos => null;

        public bool CameraOwnsInput => false;

        public EditorCamera? ViewportCamera => null;

        public ViewportCapture LastViewportCapture => m_capture;

        public double ScriptedInputTime => -1.0;

        public Float2 ViewportPixels => Float2.Zero;

        public bool MarkersShown => true;

        public bool AnimationPanelShown => false;

        public bool SequencePanelShown => false;

        public override Result Save() => Result.Ok;

        public void StartSimulation() => Simulating = true;

        public void StopSimulation() => Simulating = false;

        public void PauseSimulation(bool paused)
        {
        }

        public bool FrameEntities(ReadOnlySpan<Guid> entities, bool ease) => false;

        public Result RequestViewportCapture(string path) => Result.Fail(ErrorCode.NotSupported);

        public Result RequestProjectThumbnail() => Result.Fail(ErrorCode.NotSupported);

        public bool BeginScriptedInput(Diligent.Input.ScriptedInputSource source) => false;

        public void EndScriptedInput()
        {
        }

        public void SetMarkersShown(bool shown)
        {
        }

        public void SetAnimationPanelShown(bool shown)
        {
        }

        public void SetSequencePanelShown(bool shown)
        {
        }

        public void EditSequence(Guid sequence, Guid owner)
        {
        }

        public bool PreviewSequence(Guid sequence, ReadOnlySpan<string> parts,
            ReadOnlySpan<Guid> entities, float time, System.Text.StringBuilder outError) => true;

        public void EditAnimationClip(Guid clip, Guid entity)
        {
        }

        public void CreatePrefabFromEntity(Guid entity)
        {
        }

        public void PickAndSpawnPrefab(Guid parent)
        {
        }

        public void ApplyInstanceToPrefab(Guid root)
        {
        }

        public void RevertInstance(Guid root)
        {
        }
    }
}
