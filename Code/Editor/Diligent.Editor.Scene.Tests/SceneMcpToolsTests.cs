using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Render;
using Diligent.Engine.Spline;
using Diligent.Json;
using Diligent.Materials;
using Diligent.Mcp;
using Diligent.Net.Replication;
using Diligent.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The scene editor's MCP tools over a real EditorContext holding pages that implement
/// ISceneEditorPage (a headless scene and edit context behind each) beside one that does not:
/// page addressing (the active page, an explicit page, a page that is not a scene), the
/// selection round trip with names and the primary, the refusals for unknown entities and
/// pages, and the simulate control reflecting the page's state.
public class SceneMcpToolsTests
{
    [Fact]
    public void PageAddressingTheSelectionRoundTripItsRefusalsAndTheSimulateControl()
    {
        PhysicsAsLoaded.Enable();
        Guid sceneA = Guid.NewGuid();
        Guid sceneB = Guid.NewGuid();
        Guid material = Guid.NewGuid();

        EditorContext context = new EditorContext();
        HeadlessScenePage pageA =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneA))!;
        HeadlessScenePage pageB =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Menu", sceneB))!;
        PlainPage plain = (PlainPage)context.AdoptPage(new PlainPage(material))!;
        Assert.Equal(3, context.OpenPages.Count);

        Guid lamp = pageA.EditContext.CreateEntity("Lamp");
        Guid table = pageA.EditContext.CreateEntity("Table");

        // The other page's entity is minted straight on its scene with its own guid (a page's
        // CreateEntity also selects, and two fresh scenes may mint the same first guid).
        Guid otherSceneEntity = Guid.NewGuid();
        _ = pageB.EditContext.Scene.CreateEntity(otherSceneEntity, "Elsewhere");
        pageA.EditContext.EntitySelection.Clear();

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);

        // The test's scratch folder, as a host allows its own.
        server.Paths.AddFolder(FileSystem.CurrentDirectory);
        Assert.Equal(SceneMcpTools.SceneLiveToolCount, server.ToolCount);
        Assert.Equal(20, SceneMcpTools.SceneLiveToolCount);

        string onA = string.Create(CultureInfo.InvariantCulture, $"{{\"page\":\"{sceneA}\"}}");

        // Default addressing: the active page, a scene page, then a page that is not one.
        context.SetActivePage(pageA);
        Answer got = Call(server, "selection_get", "{}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("Bistro", got.Payload!.Get("page")!.Get("title")!.AsString());
        Assert.Equal(0, got.Payload.Get("entities")!.Count);
        Assert.True(got.Payload.Get("primary")!.IsNull);

        context.SetActivePage(plain);
        got = Call(server, "selection_get", "{}");
        Assert.False(got.Ok);
        Assert.StartsWith("page 'a material' is not a scene or prefab page", got.Error,
            StringComparison.Ordinal);

        // Explicit addressing reaches a scene page whatever is active; unknown pages refuse.
        got = Call(server, "selection_get", onA);
        Assert.True(got.Ok, got.Error);
        Assert.Equal("Bistro", got.Payload!.Get("page")!.Get("title")!.AsString());

        Answer unknown = Call(server, "selection_get",
            "{\"page\":\"00000000-0000-0000-0000-000000000000\"}");
        Assert.False(unknown.Ok);
        Assert.StartsWith("no open page for guid", unknown.Error, StringComparison.Ordinal);

        // The selection round trip: order kept, the first is the primary, names resolved.
        Answer set = Call(server, "selection_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneA}\",\"entities\":[\"{table}\",\"{lamp}\"]}}"));
        Assert.True(set.Ok, set.Error);
        JsonValue entities = set.Payload!.Get("entities")!;
        Assert.Equal(2, entities.Count);
        Assert.Equal("Table", entities.At(0)!.Get("name")!.AsString());
        Assert.Equal("Lamp", entities.At(1)!.Get("name")!.AsString());
        Assert.Equal(table.ToString("D"), set.Payload.Get("primary")!.AsString());
        Assert.Equal(2, pageA.EditContext.EntitySelection.Count);
        Assert.Equal(table, pageA.EditContext.EntitySelection.Primary);

        // The other page is untouched.
        Assert.True(pageB.EditContext.EntitySelection.IsEmpty);

        // An entity of ANOTHER page's scene is refused for this page; nothing changes.
        Answer wrong = Call(server, "selection_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneA}\",\"entities\":[\"{otherSceneEntity}\"]}}"));
        Assert.False(wrong.Ok);
        Assert.StartsWith("no entity with guid", wrong.Error, StringComparison.Ordinal);
        Assert.Equal(2, pageA.EditContext.EntitySelection.Count);

        // An empty list clears.
        set = Call(server, "selection_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneA}\",\"entities\":[]}}"));
        Assert.True(set.Ok, set.Error);
        Assert.True(pageA.EditContext.EntitySelection.IsEmpty);

        // Simulate reflects the page's state and addresses the same way.
        Answer sim = Call(server, "simulate_start", onA);
        Assert.True(sim.Ok, sim.Error);
        Assert.True(sim.Payload!.Get("simulating")!.AsBool());
        Assert.True(pageA.IsSimulating);
        Assert.False(pageB.IsSimulating);

        sim = Call(server, "simulate_stop", onA);
        Assert.True(sim.Ok, sim.Error);
        Assert.False(sim.Payload!.Get("simulating")!.AsBool());
        Assert.False(pageA.IsSimulating);

        context.SetActivePage(plain);
        Assert.False(Call(server, "simulate_start", "{}").Ok);
    }

    /// entity_inspect with `pie` reads the scene of the Game tab with that id through
    /// IGameScenePage alone, so the scene tools need nothing of play in editor; the primary is
    /// the default, and a tab that is missing or stopped is refused by name.
    [Fact]
    public void EntityInspectReadsARunningGamesSceneThroughItsGameScenePage()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        HeadlessGameScenePage primary = (HeadlessGameScenePage)context.AdoptPage(
            new HeadlessGameScenePage(GameScenePages.PrimaryPieId))!;
        _ = primary.Level.CreateEntity("Player");
        HeadlessGameScenePage other =
            (HeadlessGameScenePage)context.AdoptPage(new HeadlessGameScenePage("game-page-1"))!;

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        Answer got = Call(server, "entity_inspect", "{\"pie\":\"\",\"entity\":\"Player\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("game-page", got.Payload!.Get("pie")!.AsString());
        Assert.Equal("Level1", got.Payload.Get("scene")!.AsString());
        Assert.Equal("Player", got.Payload.Get("entity")!.Get("name")!.AsString());

        other.Running = false;
        Answer stopped = Call(server, "entity_inspect",
            "{\"pie\":\"game-page-1\",\"entity\":\"Player\"}");
        Assert.StartsWith("PIE instance 'game-page-1' is not running a scene", stopped.Error,
            StringComparison.Ordinal);

        Answer missing = Call(server, "entity_inspect",
            "{\"pie\":\"game-page-2\",\"entity\":\"Player\"}");
        Assert.Equal("no PIE instance 'game-page-2' (pie_list names them)", missing.Error);
    }

    /// entity_inspect reads an entity and its components through run time reflection:
    /// identity, hierarchy, transform, enums by name, references as guids, lists expanded, the
    /// primary selection as the default, and the refusals.
    [Fact]
    public void EntityInspectReadsAnEntityAndItsComponentsThroughReflection()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneId))!;
        SceneEditContext edit = page.EditContext;
        Diligent.Scenes.Scene scene = edit.Scene;
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        Guid lampId = edit.CreateEntity("Lamp");
        Guid bulbId = edit.CreateEntity("Bulb", lampId);
        EntityHandle lamp = edit.Resolve(lampId);
        EntityHandle bulb = edit.Resolve(bulbId);

        ref LightComponent light = ref lights.Add(bulb);
        light.Type = LightType.Spot;
        light.Intensity = 2.5f;
        light.Color = new Color(1.0f, 0.5f, 0.25f, 1.0f);

        Guid meshAsset = Guid.NewGuid();
        Guid materialAsset = Guid.NewGuid();
        ref MeshComponent mesh = ref meshes.Add(lamp);
        mesh.Mesh.SetId(meshAsset);
        mesh.Materials ??= [];
        mesh.Materials.Add(new Ref<Material>(materialAsset));
        mesh.Visible = false;

        Transform placed = new Transform
        {
            Position = new Float3(1.0f, 2.0f, 3.0f),
        };
        scene.SetLocalTransform(lamp, placed);

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);
        string pageGuid = sceneId.ToString("D");

        // By guid: the lamp with its child, its transform, and the mesh's references and list.
        Answer got = Call(server, "entity_inspect", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"entity\":\"{lampId}\"}}"));
        Assert.True(got.Ok, got.Error);
        JsonValue entity = got.Payload!.Get("entity")!;
        Assert.Equal("Lamp", entity.Get("name")!.AsString());
        Assert.True(entity.Get("active")!.AsBool());
        Assert.True(entity.Get("parent")!.IsNull);
        Assert.Equal(1, entity.Get("children")!.Count);
        Assert.Equal(bulbId.ToString("D"), entity.Get("children")!.At(0)!.AsString());
        Assert.Equal(3.0, entity.Get("transform")!.Get("position")!.At(2)!.AsNumber());
        Assert.Equal(1, entity.Get("components")!.Count);

        JsonValue meshJson = entity.Get("components")!.At(0)!;
        Assert.Equal("mesh", meshJson.Get("type")!.AsString());
        Assert.Equal("MeshComponent", meshJson.Get("typeName")!.AsString());

        JsonValue props = meshJson.Get("properties")!;
        Assert.Equal(meshAsset.ToString("D"), props.Get("Mesh")!.AsString());
        Assert.False(props.Get("Visible")!.AsBool());
        Assert.Equal(1, props.Get("Materials")!.Count);
        Assert.Equal(materialAsset.ToString("D"), props.Get("Materials")!.At(0)!.AsString());
        Assert.False(props.Has("MaterialCache"), "[Hidden] stays out, as in the inspector");

        // The primary selection as the default: the bulb, a child, its light's enum by name.
        edit.EntitySelection.Set(bulbId);
        got = Call(server, "entity_inspect", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\"}}"));
        Assert.True(got.Ok, got.Error);
        JsonValue bulbJson = got.Payload!.Get("entity")!;
        Assert.Equal(lampId.ToString("D"), bulbJson.Get("parent")!.AsString());
        Assert.Equal(1, bulbJson.Get("components")!.Count);

        JsonValue lightProps = bulbJson.Get("components")!.At(0)!.Get("properties")!;
        Assert.Equal("Spot", lightProps.Get("Type")!.AsString());
        Assert.True(Near(lightProps.Get("Intensity")!.AsNumber(), 2.5));
        Assert.Equal(4, lightProps.Get("Color")!.Count);
        Assert.True(Near(lightProps.Get("Color")!.At(1)!.AsNumber(), 0.5));

        // Refusals: no selection and no entity; an unknown entity.
        edit.EntitySelection.Clear();
        got = Call(server, "entity_inspect", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\"}}"));
        Assert.False(got.Ok);
        Assert.StartsWith("page 'Bistro' has no selection", got.Error, StringComparison.Ordinal);

        Answer missing = Call(server, "entity_inspect",
            string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"entity\":\"00000000-0000-0000-0000-000000000001\"}}"));
        Assert.False(missing.Ok);
        Assert.StartsWith("no entity with guid", missing.Error, StringComparison.Ordinal);
    }

    /// component_set writes one field through the undo path (leaves, an enum by name, a
    /// reference by guid): one locked step per call that Undo takes back, and the refusals
    /// leave nothing behind.
    [Fact]
    public void ComponentSetWritesOneFieldThroughTheUndoPath()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneId))!;
        SceneEditContext edit = page.EditContext;
        Diligent.Scenes.Scene scene = edit.Scene;
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        Guid lampId = edit.CreateEntity("Lamp");
        EntityHandle lamp = edit.Resolve(lampId);
        lights.Add(lamp).Intensity = 1.0f;
        _ = meshes.Add(lamp);
        page.ClearDirty();
        edit.Commands.Clear();

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        string pageGuid = sceneId.ToString("D");
        string lampGuid = lampId.ToString("D");
        Answer Set(string component, string property, string valueJson) =>
            Call(server, "component_set", string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"entity\":\"{lampGuid}\",\"component\":\"{component}\",\"property\":\"{property}\",\"value\":{valueJson}}}"));

        void SetOk(string component, string property, string valueJson)
        {
            Answer answer = Set(component, property, valueJson);
            Assert.True(answer.Ok, answer.Error);
        }

        // A float, by the component's serialization id; the page is dirty after, the value read
        // back as entity_inspect shows it.
        Answer got = Set("light", "Intensity", "2.5");
        Assert.True(got.Ok, got.Error);
        Assert.True(Near(lights.Get(lamp).Intensity, 2.5));
        Assert.Equal(2.5, got.Payload!.Get("value")!.AsNumber());
        Assert.Equal("light", got.Payload.Get("component")!.AsString());
        Assert.True(page.IsDirty);

        // An enum by name, by the type's name; a colour as four numbers; a bool.
        SetOk("LightComponent", "Type", "\"Spot\"");
        Assert.Equal(LightType.Spot, lights.Get(lamp).Type);
        SetOk("light", "Color", "[0.1,0.2,0.3,1]");
        Assert.True(Near(lights.Get(lamp).Color.G, 0.2));
        SetOk("mesh", "Visible", "false");
        Assert.False(meshes.Get(lamp).Visible);

        // A reference by guid (no resource manager in a headless page: the id is the write).
        Guid meshAsset = Guid.NewGuid();
        got = Set("mesh", "Mesh", string.Create(CultureInfo.InvariantCulture, $"\"{meshAsset}\""));
        Assert.True(got.Ok, got.Error);
        Assert.Equal(meshAsset, meshes.Get(lamp).Mesh.Id);
        Assert.Equal(meshAsset.ToString("D"), got.Payload!.Get("value")!.AsString());

        // Five writes, five undo steps: each Undo takes exactly one back, the reference first.
        EditorCommandStack commands = edit.Commands;
        Assert.True(commands.CanUndo);
        commands.Undo();
        Assert.Equal(Guid.Empty, meshes.Get(lamp).Mesh.Id);
        Assert.False(meshes.Get(lamp).Visible, "the previous step still stands");
        commands.Undo();
        Assert.True(meshes.Get(lamp).Visible);
        commands.Undo();
        Assert.True(Near(lights.Get(lamp).Color.G, 1.0));
        commands.Undo();
        Assert.Equal(LightType.Directional, lights.Get(lamp).Type);
        commands.Undo();
        Assert.True(Near(lights.Get(lamp).Intensity, 1.0));
        Assert.False(commands.CanUndo);

        // Two writes of the SAME field are still two steps (the user's scrubs merge; an
        // agent's calls do not).
        SetOk("light", "Intensity", "3");
        SetOk("light", "Intensity", "4");
        commands.Undo();
        Assert.True(Near(lights.Get(lamp).Intensity, 3.0));
        commands.Undo();
        Assert.True(Near(lights.Get(lamp).Intensity, 1.0));

        // Refusals, each leaving the value and the stack as they were.
        int stackBefore = commands.UndoIndex;
        void Refused(string component, string property, string valueJson, string expected)
        {
            Answer answer = Set(component, property, valueJson);
            Assert.False(answer.Ok);
            Assert.StartsWith(expected, answer.Error, StringComparison.Ordinal);
        }

        Refused("light", "Intensity", "\"bright\"",
            "field 'Intensity' of 'light' takes a number");
        Refused("light", "Type", "\"Laser\"",
            "field 'Type' takes one of: Directional, Point, Spot");
        Refused("light", "Brightness", "1", "component 'light' has no field 'Brightness'");
        Refused("physics.RigidBody", "Mass", "1", "entity 'Lamp' has no reflected component");
        Refused("mesh", "Materials", "[\"not-a-guid\"]",
            "field 'Materials' of 'mesh' is a list of asset guids or nulls - element 0 has the "
            + "wrong shape");
        Refused("mesh", "Materials", "7",
            "field 'Materials' of 'mesh' is a list - `value` is an array");
        Refused("mesh", "MaterialCache", "[]", "component 'mesh' has no field 'MaterialCache'");
        Refused("mesh", "Mesh", "\"not-a-guid\"", "field 'Mesh' is a reference");
        Assert.Equal(stackBefore, commands.UndoIndex);
        Assert.True(Near(lights.Get(lamp).Intensity, 1.0));

        // Simulating locks the edits.
        page.StartSimulation();
        Refused("light", "Intensity", "9", "page 'Bistro' is simulating");
        page.StopSimulation();
        Assert.True(Near(lights.Get(lamp).Intensity, 1.0));
    }

    /// component_set over every value shape: a string, a vector, a quaternion, an entity
    /// reference and its clearing, a reference cleared to null, an enum by number; and a
    /// [ReadOnly] field refused.
    [Fact]
    public void ComponentSetWritesEveryValueShapeAndRefusesAReadOnlyField()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneId))!;
        SceneEditContext edit = page.EditContext;
        Diligent.Scenes.Scene scene = edit.Scene;
        AudioSourceComponentManager sources = scene.AddSystem<AudioSourceComponentManager>();
        NetworkedTransformComponentManager transforms =
            scene.AddSystem<NetworkedTransformComponentManager>();
        NetworkComponentManager networks = scene.AddSystem<NetworkComponentManager>();
        PathFollowComponentManager followers = scene.AddSystem<PathFollowComponentManager>();
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        Guid thingId = edit.CreateEntity("Thing");
        Guid trackId = edit.CreateEntity("Track");
        EntityHandle thing = edit.Resolve(thingId);
        sources.Add(thing).BusName = "Music";
        _ = transforms.Add(thing);
        networks.Add(thing).Authority = NetworkAuthority.Server;
        _ = followers.Add(thing);
        _ = lights.Add(thing);
        meshes.Add(thing).Mesh.SetId(Guid.NewGuid());
        edit.Commands.Clear();

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        string pageGuid = sceneId.ToString("D");
        string thingGuid = thingId.ToString("D");
        Answer Set(string component, string property, string valueJson) =>
            Call(server, "component_set", string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"entity\":\"{thingGuid}\",\"component\":\"{component}\",\"property\":\"{property}\",\"value\":{valueJson}}}"));

        void SetOk(string component, string property, string valueJson)
        {
            Answer answer = Set(component, property, valueJson);
            Assert.True(answer.Ok, answer.Error);
        }

        EditorCommandStack commands = edit.Commands;

        // A string; undo restores the text. THE BEEF ALSO CHECKED that the component kept its
        // own String object, which it wrote into; a C# string is a value to the field, so the
        // field is what the write and the undo replace.
        Answer got = Set("AudioSourceComponent", "BusName", "\"Ambience\"");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("Ambience", got.Payload!.Get("value")!.AsString());
        Assert.Equal("Ambience", sources.Get(thing).BusName);
        commands.Undo();
        Assert.Equal("Music", sources.Get(thing).BusName);

        Answer wrongShape = Set("AudioSourceComponent", "BusName", "7");
        Assert.False(wrongShape.Ok);
        Assert.StartsWith("field 'BusName' of 'AudioSourceComponent' takes a string",
            wrongShape.Error, StringComparison.Ordinal);

        // A vector and a quaternion, as entity_inspect shows them.
        SetOk("NetworkedTransform", "Position", "[1,2,3]");
        Assert.Equal(new Float3(1, 2, 3), transforms.Get(thing).Position);
        SetOk("NetworkedTransform", "Rotation", "[0,0.7071068,0,0.7071068]");
        Assert.True(Near(transforms.Get(thing).Rotation.Y, 0.7071068));

        // An entity reference by guid, then cleared with null.
        SetOk("PathFollowComponent", "Spline",
            string.Create(CultureInfo.InvariantCulture, $"\"{trackId}\""));
        Assert.Equal(trackId, followers.Get(thing).Spline.Id);
        SetOk("PathFollowComponent", "Spline", "null");
        Assert.True(followers.Get(thing).Spline.IsNil);

        // A resource reference cleared with null.
        SetOk("mesh", "Mesh", "null");
        Assert.Equal(Guid.Empty, meshes.Get(thing).Mesh.Id);

        // An enum by number.
        SetOk("light", "Type", "1");
        Assert.Equal(LightType.Point, lights.Get(thing).Type);

        // Read only: replication owns the identity; refused, nothing changes.
        int before = commands.UndoIndex;
        got = Set("NetworkComponent", "Authority", "\"Client\"");
        Assert.False(got.Ok);
        Assert.StartsWith("field 'Authority' of 'NetworkComponent' is read-only", got.Error,
            StringComparison.Ordinal);
        Assert.Equal(NetworkAuthority.Server, networks.Get(thing).Authority);
        Assert.Equal(before, commands.UndoIndex);
    }

    /// component_set writes a whole list from an array, one undo step per call: references
    /// (a null among them), shrunk, entity references and colours; an element of the wrong
    /// shape refuses the whole call, and a list of a type it has no spelling for is refused.
    [Fact]
    public void ComponentSetWritesAListAsOneUndoStep()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneId))!;
        SceneEditContext edit = page.EditContext;
        Diligent.Scenes.Scene scene = edit.Scene;
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animations =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        InstancedMeshComponentManager instanced = scene.AddSystem<InstancedMeshComponentManager>();

        Guid riderId = edit.CreateEntity("Rider");
        Guid boardId = edit.CreateEntity("Board");
        EntityHandle rider = edit.Resolve(riderId);
        _ = meshes.Add(rider);
        _ = animations.Add(rider);
        _ = instanced.Add(rider);
        edit.Commands.Clear();

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        string pageGuid = sceneId.ToString("D");
        string riderGuid = riderId.ToString("D");
        Answer Set(string component, string property, string valueJson) =>
            Call(server, "component_set", string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"entity\":\"{riderGuid}\",\"component\":\"{component}\",\"property\":\"{property}\",\"value\":{valueJson}}}"));

        EditorCommandStack commands = edit.Commands;

        // Three slots, the middle one cleared; read back as entity_inspect shows the list.
        Guid red = Guid.NewGuid();
        Guid blue = Guid.NewGuid();
        Answer got = Set("mesh", "Materials", string.Create(CultureInfo.InvariantCulture,
            $"[\"{red}\", null, \"{blue}\"]"));
        Assert.True(got.Ok, got.Error);
        List<Ref<Material>> materials = meshes.Get(rider).Materials!;
        Assert.Equal(3, materials.Count);
        Assert.Equal(red, materials[0].Id);
        Assert.Equal(Guid.Empty, materials[1].Id);
        Assert.Equal(blue, materials[2].Id);
        Assert.Equal(3, got.Payload!.Get("value")!.Count);
        Assert.True(got.Payload.Get("value")!.At(1)!.IsNull);

        // Shrunk to one.
        got = Set("mesh", "Materials",
            string.Create(CultureInfo.InvariantCulture, $"[\"{blue}\"]"));
        Assert.True(got.Ok, got.Error);
        Assert.Single(meshes.Get(rider).Materials!);
        Assert.Equal(blue, meshes.Get(rider).Materials![0].Id);

        // Entity references, and colours.
        got = Set("SkeletalAnimationComponent", "MeshEntities",
            string.Create(CultureInfo.InvariantCulture, $"[\"{boardId}\", null]"));
        Assert.True(got.Ok, got.Error);
        List<EntityRef> targets = animations.Get(rider).MeshEntities!;
        Assert.Equal(2, targets.Count);
        Assert.Equal(boardId, targets[0].Id);
        Assert.True(targets[1].IsNil);

        // Each element its id, as a lone reference is (not an object of its Id field).
        Assert.Equal(boardId.ToString("D"), got.Payload!.Get("value")!.At(0)!.AsString());
        Assert.True(got.Payload.Get("value")!.At(1)!.IsNull);

        got = Set("InstancedMeshComponent", "Tints", "[[1,0,0,1],[0,0,1,0.5]]");
        Assert.True(got.Ok, got.Error);
        List<Color> tints = instanced.Get(rider).Tints!;
        Assert.Equal(2, tints.Count);
        Assert.Equal(new Color(1, 0, 0, 1), tints[0]);
        Assert.Equal(new Color(0, 0, 1, 0.5f), tints[1]);

        // Refused whole: a bad element after good ones changes nothing; a list of matrices has
        // no spelling here.
        int before = commands.UndoIndex;
        got = Set("SkeletalAnimationComponent", "MeshEntities",
            string.Create(CultureInfo.InvariantCulture, $"[\"{boardId}\", 7]"));
        Assert.False(got.Ok);
        Assert.StartsWith("field 'MeshEntities' of 'SkeletalAnimationComponent' is a list of "
            + "entity guids or nulls - element 1 has the wrong shape", got.Error,
            StringComparison.Ordinal);

        got = Set("InstancedMeshComponent", "Instances", "[]");
        Assert.False(got.Ok);
        Assert.StartsWith("field 'Instances' of 'InstancedMeshComponent' is a list of Float4x4",
            got.Error, StringComparison.Ordinal);
        Assert.Equal(before, commands.UndoIndex);
        Assert.Equal(2, animations.Get(rider).MeshEntities!.Count);

        // Four writes, four undo steps, each taking back exactly its own list.
        commands.Undo();
        Assert.Empty(instanced.Get(rider).Tints ?? []);
        Assert.Equal(2, animations.Get(rider).MeshEntities!.Count);
        commands.Undo();
        Assert.Empty(animations.Get(rider).MeshEntities ?? []);
        commands.Undo();
        Assert.Equal(3, meshes.Get(rider).Materials!.Count);
        Assert.Equal(red, meshes.Get(rider).Materials![0].Id);
        commands.Undo();
        Assert.Empty(meshes.Get(rider).Materials ?? []);
        Assert.False(commands.CanUndo);
    }

    /// A list of reflected objects (foot IK's legs): each element an object of the fields it
    /// sets, the rest at defaults, the list replaced whole in one undo step; entity_inspect reads
    /// the elements back by their fields.
    [Fact]
    public void ComponentSetWritesAListOfObjectsWhole()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneId))!;
        SceneEditContext edit = page.EditContext;
        FootIkComponentManager feet = edit.Scene.AddSystem<FootIkComponentManager>();
        Guid riderId = edit.CreateEntity("Rider");
        _ = feet.Add(edit.Resolve(riderId));
        edit.Commands.Clear();

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        string pageGuid = sceneId.ToString("D");
        string riderGuid = riderId.ToString("D");
        Answer Set(string valueJson) =>
            Call(server, "component_set", string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"entity\":\"{riderGuid}\",\"component\":\"foot_ik\",\"property\":\"Legs\",\"value\":{valueJson}}}"));

        int stackBefore = edit.Commands.UndoIndex;
        Answer got = Set(
            "[{\"StartBone\":\"UpperLeg.L\",\"MidBone\":\"LowerLeg.L\",\"EndBone\":\"Foot.L\"},"
            + "{\"StartBone\":\"UpperLeg.R\",\"MidBone\":\"LowerLeg.R\",\"EndBone\":\"Foot.R\","
            + "\"HingeAxis\":[1,0,0]}]");
        Assert.True(got.Ok, got.Error);

        List<FootIkLegBones> now = feet.Get(edit.Resolve(riderId)).Legs!;
        Assert.Equal(2, now.Count);
        Assert.Equal("LowerLeg.L", now[0].MidBone);
        Assert.Equal(0.0f, now[0].HingeAxis.X);
        Assert.Equal("Foot.R", now[1].EndBone);
        Assert.Equal(1.0f, now[1].HingeAxis.X);

        // Read back by their fields, as entity_inspect shows them.
        JsonValue value = got.Payload!.Get("value")!;
        Assert.Equal(2, value.Count);
        Assert.Equal("Foot.R", value.At(1)!.Get("EndBone")!.AsString());

        // A field the element lacks, or a shape a field cannot take, is refused and writes nothing.
        void Refused(string valueJson, string expected)
        {
            Answer answer = Set(valueJson);
            Assert.False(answer.Ok);
            Assert.StartsWith(expected, answer.Error, StringComparison.Ordinal);
        }

        Refused("[{\"Thigh\":\"UpperLeg.L\"}]",
            "element 0 of 'Legs' has no field 'Thigh' (its fields: StartBone");
        Refused("[{\"HingeAxis\":\"up\"}]", "element 0 of 'Legs': 'HingeAxis' takes [x, y, z]");
        Refused("[\"UpperLeg.L\"]", "element 0 of 'Legs' is not an object");
        Assert.Equal(2, feet.Get(edit.Resolve(riderId)).Legs!.Count);

        // The write was one step: one Undo takes it back to where the stack stood before it.
        edit.Commands.Undo();
        Assert.Empty(feet.Get(edit.Resolve(riderId)).Legs ?? []);
        Assert.Equal(stackBefore, edit.Commands.UndoIndex);
    }

    /// viewport_frame frames named entities or the selection, at once (no glide, so a
    /// screenshot after shows it), and returns the camera.
    [Fact]
    public void ViewportFrameFramesNamedEntitiesOrTheSelectionAtOnce()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        HeadlessScenePage page = (HeadlessScenePage)context.AdoptPage(
            new HeadlessScenePage("Bistro", Guid.NewGuid()))!;
        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);
        Assert.Equal(SceneMcpTools.SceneLiveToolCount, server.ToolCount);
        context.SetActivePage(page);

        Diligent.Scenes.Scene scene = page.EditContext.Scene;
        Guid table = scene.GetEntityId(scene.CreateEntity("Table"));
        Guid lamp = scene.GetEntityId(scene.CreateEntity("Lamp"));

        // No viewport: refused by name.
        Answer got = Call(server, "viewport_frame", "{\"entities\":[\"Table\"]}");
        Assert.False(got.Ok);
        Assert.StartsWith("page 'Bistro' has no viewport", got.Error, StringComparison.Ordinal);
        page.HasViewport = true;

        // Named entities: framed at once; the camera comes back.
        got = Call(server, "viewport_frame", "{\"entities\":[\"Table\",\"Lamp\"]}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal(2, page.Framed.Count);
        Assert.Equal(table, page.Framed[0]);
        Assert.Equal(lamp, page.Framed[1]);
        Assert.False(page.FramedEased);
        Assert.True(got.Payload!.Get("focusDistance")!.IsNumber);

        // No names: the selection; nothing selected: a refusal saying what to do.
        got = Call(server, "viewport_frame", "{}");
        Assert.False(got.Ok);
        Assert.StartsWith("nothing to frame", got.Error, StringComparison.Ordinal);

        page.EditContext.EntitySelection.Set(lamp);
        got = Call(server, "viewport_frame", "{}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal(lamp, Assert.Single(page.Framed));

        // A name the scene does not have.
        got = Call(server, "viewport_frame", "{\"entities\":[\"Sofa\"]}");
        Assert.False(got.Ok);
        Assert.StartsWith("no entity 'Sofa'", got.Error, StringComparison.Ordinal);
    }

    /// The viewport camera reads and moves in degrees (position, yaw, pitch, lookAt wins), and
    /// viewport_screenshot waits for the page's capture frame by frame.
    [Fact]
    public void TheViewportCameraAndScreenshotTools()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Bistro", sceneId))!;
        HeadlessScenePage headless = (HeadlessScenePage)context.AdoptPage(
            new HeadlessScenePage("Menu", Guid.NewGuid()))!;
        page.HasViewport = true;

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);
        string pageGuid = sceneId.ToString("D");

        // No viewport: every viewport tool refuses by name.
        context.SetActivePage(headless);
        Answer got = Call(server, "viewport_camera_get", "{}");
        Assert.False(got.Ok);
        Assert.StartsWith("page 'Menu' has no viewport", got.Error, StringComparison.Ordinal);
        Assert.False(Call(server, "viewport_camera_set", "{\"yawDegrees\":90}").Ok);

        Assert.Equal(LineState.Answered,
            Pump(server, "viewport_screenshot", "{}", out Answer? shot));
        Assert.NotNull(shot);
        Assert.False(shot.Ok);
        Assert.StartsWith("page 'Menu' has no viewport", shot.Error, StringComparison.Ordinal);

        // The pose reads in degrees from the camera's radians.
        page.Camera.Position = new Float3(1.0f, 2.0f, 3.0f);
        page.Camera.Yaw = 0.0f;
        page.Camera.Pitch = 0.0f;
        got = Call(server, "viewport_camera_get",
            string.Create(CultureInfo.InvariantCulture, $"{{\"page\":\"{pageGuid}\"}}"));
        Assert.True(got.Ok, got.Error);
        Assert.True(Near(got.Payload!.Get("position")!.At(2)!.AsNumber(), 3.0));
        Assert.True(Near(got.Payload.Get("yawDegrees")!.AsNumber(), 0.0));
        Assert.True(Near(got.Payload.Get("forward")!.At(2)!.AsNumber(), -1.0),
            "yaw 0 looks down -Z");

        // Set: position, then yaw and pitch in degrees; the pitch clamps short of the pole, at
        // the mouse look's own limit.
        got = Call(server, "viewport_camera_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"position\":[10,5,0],\"yawDegrees\":90,\"pitchDegrees\":-30}}"));
        Assert.True(got.Ok, got.Error);
        Assert.True(Near(page.Camera.Position.X, 10.0));
        Assert.True(Near(page.Camera.Yaw, System.Math.PI / 2));
        Assert.True(Near(page.Camera.Pitch, -30.0 * System.Math.PI / 180.0));
        Assert.True(Near(got.Payload!.Get("yawDegrees")!.AsNumber(), 90.0));

        Answer clamped = Call(server, "viewport_camera_set",
            string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"pitchDegrees\":-120}}"));
        Assert.True(clamped.Ok, clamped.Error);
        Assert.True(Near(page.Camera.Pitch, -EditorCamera.PitchLimit));

        // lookAt aims from the position and wins over yaw and pitch given beside it.
        got = Call(server, "viewport_camera_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"position\":[0,0,10],\"yawDegrees\":45,\"lookAt\":[0,0,0]}}"));
        Assert.True(got.Ok, got.Error);
        Assert.True(Near(page.Camera.Yaw, 0.0));
        Assert.True(Near(page.Camera.Pitch, 0.0));
        Assert.True(Near(page.Camera.FocusDistance, 10.0));
        Assert.True(Near(got.Payload!.Get("focusDistance")!.AsNumber(), 10.0));

        // Wrong shapes change nothing.
        got = Call(server, "viewport_camera_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"position\":[1,2],\"yawDegrees\":10}}"));
        Assert.False(got.Ok);
        Assert.StartsWith("`position` takes [x, y, z]", got.Error, StringComparison.Ordinal);
        Assert.True(Near(page.Camera.Yaw, 0.0));

        // Orthographic: on, and zoomed about the focus to a height (the focus 10 m ahead, at the
        // origin); a height of nought is refused; and off again.
        got = Call(server, "viewport_camera_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"orthographic\":true,\"orthoHeight\":6}}"));
        Assert.True(got.Ok, got.Error);
        Assert.True(page.Camera.Orthographic);
        Assert.True(Near(page.Camera.OrthoHeight, 6.0));
        Assert.True(got.Payload!.Get("orthographic")!.AsBool());
        Assert.True(Near(got.Payload.Get("orthoHeight")!.AsNumber(), 6.0));

        Float3 focus = page.Camera.Position + (page.Camera.Forward * page.Camera.FocusDistance);
        Assert.True(Near(focus.Z, 0.0), "zoomed about the focus");

        Assert.False(Call(server, "viewport_camera_set",
            string.Create(CultureInfo.InvariantCulture,
                $"{{\"page\":\"{pageGuid}\",\"orthoHeight\":0}}")).Ok);

        got = Call(server, "viewport_camera_set", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"orthographic\":false}}"));
        Assert.True(got.Ok, got.Error);
        Assert.False(page.Camera.Orthographic);

        // A path outside the folders the host allows: refused, nothing asked of the page.
        got = Call(server, "viewport_screenshot", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"path\":\"/mcp_outside_folder/bistro.png\"}}"));
        Assert.False(got.Ok);
        Assert.Contains("outside the folders this host allows", got.Error,
            StringComparison.Ordinal);
        Assert.Equal(0, page.CaptureRequests);

        // The screenshot: the first pump brings the page to front and asks for the capture,
        // then the call is re-entered each pump until the page reports the frame written.
        context.SetActivePage(headless);
        string shotArgs = string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"path\":\"shots/bistro.png\"}}");
        Assert.Equal(LineState.NotFinished,
            Pump(server, "viewport_screenshot", shotArgs, out Answer? answer));
        Assert.Equal(page, context.ActivePage);
        Assert.Equal(1, page.CaptureRequests);
        Assert.Equal(ViewportCaptureState.Pending, page.Capture.State);
        Assert.Equal("shots/bistro.png", page.Capture.Path);

        Assert.Equal(LineState.NotFinished,
            Pump(server, "viewport_screenshot", shotArgs, out answer));
        Assert.Equal(1, page.CaptureRequests);

        page.CompleteCapture(1280, 720);
        Assert.Equal(LineState.Answered,
            Pump(server, "viewport_screenshot", shotArgs, out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("shots/bistro.png", answer.Payload!.Get("path")!.AsString());
        Assert.Equal(1280.0, answer.Payload.Get("width")!.AsNumber());
        Assert.Equal(720.0, answer.Payload.Get("height")!.AsNumber());

        // A failed capture is an error naming the log; a new call starts a new request.
        string againArgs = string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{pageGuid}\",\"path\":\"shots/again.png\"}}");
        Assert.Equal(LineState.NotFinished,
            Pump(server, "viewport_screenshot", againArgs, out answer));
        Assert.Equal(2, page.CaptureRequests);

        page.FailCapture();
        Assert.Equal(LineState.Answered,
            Pump(server, "viewport_screenshot", againArgs, out answer));
        Assert.NotNull(answer);
        Assert.False(answer.Ok);
        Assert.StartsWith("the capture of page 'Bistro' failed", answer.Error,
            StringComparison.Ordinal);
    }

    /// viewport_run plays a timeline into a page's viewport, its screenshots taken as their times
    /// come; a wrong entry, a duration out of range and a page with no viewport are refused.
    [Fact]
    public void ViewportRunPlaysATimelineIntoAPagesViewport()
    {
        PhysicsAsLoaded.Enable();
        EditorContext context = new EditorContext();
        Guid sceneId = Guid.NewGuid();
        HeadlessScenePage page =
            (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage("Meadow", sceneId))!;
        string sceneGuid = sceneId.ToString("D");
        page.HasViewport = true;
        context.SetActivePage(page);

        McpServer server = new McpServer();
        SceneMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        string args = string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneGuid}\",\"duration\":1,\"input\":[{{\"at\":0.1,\"mouseMove\":[100,50]}},{{\"at\":0.2,\"mouseButton\":\"Left\"}}],\"screenshots\":[0.5],\"screenshotDir\":\"shots\"}}");

        // Begun: the page holds the playtest's devices, and the call waits on its clock.
        Assert.Equal(LineState.NotFinished,
            Pump(server, "viewport_run", args, out Answer? answer));
        Assert.NotNull(page.Scripted);

        page.AdvanceRun(0.3);
        Assert.Equal(LineState.NotFinished, Pump(server, "viewport_run", args, out answer));
        Assert.True(Near(page.Scripted!.Mouse!.X, 100));
        Assert.True(page.Scripted.Mouse.IsButtonDown(Diligent.Shell.MouseButton.Left));

        // Its screenshot's time came: asked for, waited on, kept.
        page.AdvanceRun(0.6);
        Assert.Equal(LineState.NotFinished, Pump(server, "viewport_run", args, out answer));
        Assert.Equal(1, page.CaptureRequests);
        Assert.StartsWith("shots", page.Capture.Path, StringComparison.Ordinal);
        Assert.Equal(LineState.NotFinished, Pump(server, "viewport_run", args, out answer));

        page.CompleteCapture(800, 600);
        Assert.Equal(LineState.NotFinished, Pump(server, "viewport_run", args, out answer));

        // Its time up: what is held let go, the answer.
        page.AdvanceRun(1.0);
        Assert.Equal(LineState.Answered, Pump(server, "viewport_run", args, out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.True(page.RunEnded);
        Assert.Equal(2.0, answer.Payload!.Get("inputs")!.AsNumber());
        Assert.Equal(800.0, answer.Payload.Get("width")!.AsNumber());

        JsonValue shots = answer.Payload.Get("screenshots")!;
        Assert.Equal(1, shots.Count);
        Assert.True(Near(shots.At(0)!.Get("at")!.AsNumber(), 0.6));

        // Refused: a wrong entry, a duration out of range, a page with no viewport.
        Answer got = Call(server, "viewport_run", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneGuid}\",\"duration\":1,\"input\":[{{\"at\":0.1,\"key\":\"Nope\"}}]}}"));
        Assert.False(got.Ok);
        Assert.StartsWith("input[0]: no key 'Nope'", got.Error, StringComparison.Ordinal);

        Assert.False(Call(server, "viewport_run", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneGuid}\",\"duration\":0}}")).Ok);

        got = Call(server, "viewport_run", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneGuid}\",\"duration\":1,\"screenshots\":[0.5],\"screenshotDir\":\"/mcp_outside_folder\"}}"));
        Assert.False(got.Ok);
        Assert.Contains("outside the folders this host allows", got.Error,
            StringComparison.Ordinal);

        page.HasViewport = false;
        Assert.False(Call(server, "viewport_run", string.Create(CultureInfo.InvariantCulture,
            $"{{\"page\":\"{sceneGuid}\",\"duration\":1}}")).Ok);
    }

    private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-4;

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
        Assert.Equal(LineState.Answered, Pump(server, tool, argumentsJson, out Answer? answer));
        Assert.NotNull(answer);
        return answer;
    }

    /// One pump of a tool that may ask to be re-entered: the line state, and the answer when
    /// there is one (null while not finished).
    private static LineState Pump(McpServer server, string tool, string argumentsJson,
        out Answer? outAnswer)
    {
        outAnswer = null;

        JsonValue parameters = JsonValue.MakeObject();
        parameters.Set("name", JsonValue.MakeString(tool));
        parameters.Set("arguments", JsonValue.Parse(argumentsJson));

        JsonValue request = JsonValue.MakeObject();
        request.Set("jsonrpc", JsonValue.MakeString("2.0"));
        request.Set("id", JsonValue.MakeNumber(1));
        request.Set("method", JsonValue.MakeString("tools/call"));
        request.Set("params", parameters);

        LineState state = server.HandleLine(request.ToString(), out string reply);
        if (state != LineState.Answered)
        {
            return state;
        }

        JsonValue response = JsonValue.Parse(reply);
        JsonValue? result = response.Get("result");
        Assert.NotNull(result);

        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")?.At(0)?.Get("text")?.AsString() ?? string.Empty;
        outAnswer = new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };
        return state;
    }

    /// A page that IS a scene page to the rest of the editor: a headless scene and its edit
    /// context, the simulate state as a flag. No UI, no viewport.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
        Justification = "A test page's scene lives as long as the page; the suite drops both.")]
    private sealed class HeadlessScenePage : EditorPage, ISceneEditorPage
    {
        private readonly string m_title;
        private readonly Diligent.Scenes.Scene m_scene = new Diligent.Scenes.Scene("headless");
        private readonly SceneEditContext m_edit;
        private bool m_simulating;

        /// A viewport is pretended when HasViewport: the camera is real, the capture advances
        /// when the test says the frame rendered (CompleteCapture, FailCapture).
        public bool HasViewport;

        public int CaptureRequests;

        /// A playtest of the pretended viewport: the test moves its clock (AdvanceRun).
        public double ScriptedTime;

        public bool RunEnded;

        public bool FramedEased = true;

        internal HeadlessScenePage(string title, Guid asset)
        {
            m_title = title;
            InstanceId = asset;
            m_edit = new SceneEditContext(m_scene, Commands);
        }

        public EditorCamera Camera { get; } = new EditorCamera();

        public ViewportCapture Capture { get; } = new ViewportCapture();

        /// The playtest's devices while one runs.
        public Diligent.Input.ScriptedInputSource? Scripted { get; private set; }

        /// Records what was framed; the real page measures and moves the camera.
        public List<Guid> Framed { get; } = [];

        public override string Title => m_title;

        public SceneEditContext EditContext => m_edit;

        public bool IsSimulating => m_simulating;

        public bool IsPaused => false;

        public ViewportToolManager? ViewportTools => null;

        public GizmoController? Gizmos => null;

        public bool CameraOwnsInput => false;

        public EditorCamera? ViewportCamera => HasViewport ? Camera : null;

        public ViewportCapture LastViewportCapture => Capture;

        public double ScriptedInputTime => (Scripted != null) ? ScriptedTime : -1.0;

        public Float2 ViewportPixels => new Float2(800.0f, 600.0f);

        public bool MarkersShown => true;

        public bool AnimationPanelShown => false;

        public bool SequencePanelShown => false;

        public override Result Save() => Result.Ok;

        public void StartSimulation() => m_simulating = true;

        public void StopSimulation() => m_simulating = false;

        public void PauseSimulation(bool paused)
        {
        }

        public bool FrameEntities(ReadOnlySpan<Guid> entities, bool ease)
        {
            Framed.Clear();
            foreach (Guid id in entities)
            {
                Framed.Add(id);
            }

            FramedEased = ease;
            return HasViewport && !entities.IsEmpty;
        }

        public Result RequestProjectThumbnail() => Result.Fail(ErrorCode.NotSupported);

        public Result RequestViewportCapture(string path)
        {
            if (!HasViewport)
            {
                return Result.Fail(ErrorCode.NotSupported);
            }

            Capture.State = ViewportCaptureState.Pending;
            Capture.Path = path;
            CaptureRequests++;
            return Result.Ok;
        }

        public void CompleteCapture(uint width, uint height)
        {
            Capture.State = ViewportCaptureState.Written;
            Capture.Width = width;
            Capture.Height = height;
        }

        public void FailCapture() => Capture.State = ViewportCaptureState.Failed;

        public bool BeginScriptedInput(Diligent.Input.ScriptedInputSource source)
        {
            if (!HasViewport)
            {
                return false;
            }

            Scripted = source;
            ScriptedTime = 0;
            RunEnded = false;
            return true;
        }

        public void EndScriptedInput() => RunEnded = true;

        /// The playtest's clock, as the page's run would move it.
        public void AdvanceRun(double to)
        {
            ScriptedTime = to;
            Scripted!.Advance(to);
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

    /// A page that is not a scene page: the tools refuse it by name.
    private sealed class PlainPage : EditorPage
    {
        internal PlainPage(Guid asset) => InstanceId = asset;

        public override string Title => "a material";

        public override Result Save() => Result.Ok;
    }

    /// A Game tab as the scene tools see it: its id, whether it runs, its scene, and nothing of
    /// play in editor.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
        Justification = "A test page's scene lives as long as the page; the suite drops both.")]
    private sealed class HeadlessGameScenePage : EditorPage, IGameScenePage
    {
        private readonly string m_id;

        public bool Running = true;

        internal HeadlessGameScenePage(string id) => m_id = id;

        public Diligent.Scenes.Scene Level { get; } = new Diligent.Scenes.Scene("Level1");

        public override string Title => "Game";

        public string PieId => m_id;

        public bool IsRunning => Running;

        public Diligent.Scenes.Scene? RunningScene => Running ? Level : null;

        public override Result Save() => Result.Ok;
    }
}
