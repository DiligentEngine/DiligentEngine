using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Editor.Scene;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Physics;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Physics;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Navigation.Tests;

/// What the navigation plugin's Editor part adds to the scene editor, and the counterpart that
/// takes each back as the plugin unloads: the zone's gizmo, the inspector's Bake Navigation, the
/// Navigation preferences and the navigation_bake tool.
///
/// ONE AT A TIME: the registries these cases register into are process wide, as the Beef's were.
[Collection("navigation-editor")]
public class NavigationEditorTests
{
    /// The zone's extents box, shown when the zone is selected; a scene page asks the providers
    /// for it, and a page opened after the plugin unloads draws none.
    [Fact]
    public void TheZonesGizmoDrawsItsBoxWhenSelectedAndGoesWithThePlugin()
    {
        GizmoRendererProviders.Unregister(NavigationEditorTools.AddGizmos);
        int providers = GizmoRendererProviders.Count;
        GizmoRendererProviders.Register(NavigationEditorTools.AddGizmos);
        Assert.Equal(providers + 1, GizmoRendererProviders.Count);

        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        GizmoRendererProviders.AddTo(registry);
        IGizmoRenderer? renderer = registry.Find(typeof(NavMeshZoneComponent));
        Assert.NotNull(renderer);
        Assert.False(renderer!.DrawWhenUnselected);

        using Scene scene = new Scene();
        NavMeshZoneComponentManager zones = scene.AddSystem<NavMeshZoneComponentManager>();
        EntityHandle e = scene.CreateEntity("Zone");
        zones.Add(e).Extents = new Float3(2, 1, 3);
        DebugDraw dd = new DebugDraw();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
        };
        registry.DrawEntity(e, false, ctx);
        Assert.False(dd.HasAnyDraws, "not unselected");
        registry.DrawEntity(e, true, ctx);

        // The box's twelve edges.
        Assert.Equal(24, dd.LineVertices.Length);

        GizmoRendererProviders.Unregister(NavigationEditorTools.AddGizmos);
        Assert.Equal(providers, GizmoRendererProviders.Count);
        GizmoRendererRegistry after = new GizmoRendererRegistry();
        GizmoRendererProviders.AddTo(after);
        Assert.Null(after.Find(typeof(NavMeshZoneComponent)));
    }

    /// A zone's section has a Bake Navigation action that says what it needs; it goes with the
    /// plugin.
    [Fact]
    public void AZoneHasABakeActionThatSaysWhatItNeedsAndItGoesWithThePlugin()
    {
        NavigationEditorTools.RemoveInspectorExtras();
        NavigationEditorTools.RegisterInspectorExtras();
        EditorContext context = new EditorContext();
        string said = string.Empty;
        context.OnNotice = (kind, message) => said = message;
        using Scene scene = new Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        GatheredExtras extras = new GatheredExtras(edit, context);
        InspectorExtrasRegistry.ForEach(typeof(NavMeshZoneComponent),
            provider => provider(extras));
        Assert.Single(extras.Labels);
        Assert.Equal("Bake Navigation", extras.Labels[0]);
        extras.Actions[0]();
        Assert.Equal("No project is open.", said);

        NavigationEditorTools.RemoveInspectorExtras();
        int left = 0;
        InspectorExtrasRegistry.ForEach(typeof(NavMeshZoneComponent), provider => ++left);
        Assert.Equal(0, left);
    }

    /// The preference section registers by name: left out, the user's saved section stays kept
    /// and the preference reads as its default.
    [Fact]
    public void ThePreferenceSectionIsRegistered()
    {
        Diligent.Core.Serialization.SerializableRegistry registry =
            new Diligent.Core.Serialization.SerializableRegistry();
        NavigationEditorSerializables.RegisterAll(registry);
        Assert.True(registry.IsRegistered(NavigationEditorSettings.StableTypeId));

        // The plugin's other parts' types are theirs to register.
        Assert.Equal(1, registry.Count);
    }

    /// The Navigation preferences tab comes with the plugin and goes with it, and the parallel
    /// bake reads the user's store when there is one.
    [Fact]
    public void ThePreferencesComeAndGoWithThePlugin()
    {
        EditorContext context = new EditorContext();
        NavigationEditorPreferences.Register(context);
        int found = 0;
        foreach (EditorSettingsContribution contribution in context.EditorSettingsContributions)
        {
            if (contribution.Category == "Navigation")
            {
                ++found;
            }
        }

        Assert.Equal(1, found);
        Assert.True(NavigationEditorPreferences.ParallelBakeEnabled(context),
            "the default with no store");

        NavigationEditorPreferences.Unregister(context);
        foreach (EditorSettingsContribution contribution in context.EditorSettingsContributions)
        {
            Assert.NotEqual("Navigation", contribution.Category);
        }
    }

    /// navigation_bake, the plugin's tool: the inspector's Bake Navigation for an agent. It bakes
    /// a page's zone into its asset and says why not: no project, no asset assigned, an entity
    /// that is no zone, a page that simulates.
    [Fact]
    public void NavigationBakeBakesAPagesZoneIntoItsAssetAndSaysWhyNot()
    {
        NavigationPipeline.RegisterAll();
        string dir = "scratch_navigation_bake_project";
        _ = RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            McpServer server = new McpServer();

            // Registered as the plugin's MCP services register it into a server they serve.
            List<string> registered = [];
            NavigationEditorTools.RegisterBakeTool(
                new PluginToolTarget(server, null!, registered), context);
            Assert.True(server.HasTool("navigation_bake"));
            Assert.Single(registered);

            // The test's scratch folder, as a host allows its own.
            server.Paths.AddFolder(CurrentDirectory);

            HeadlessScenePage page = new HeadlessScenePage("Block", Guid.NewGuid());
            _ = context.AdoptPage(page);
            context.SetActivePage(page);
            SceneEditContext edit = page.EditContext;
            Scene scene = edit.Scene;
            NavigationScene.AddNavigationSceneManagers(scene);
            RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();

            // A static ground slab and a zone over it.
            Guid groundId = edit.CreateEntity("Ground");
            EntityHandle ground = edit.Resolve(groundId);
            scene.SetLocalPosition(ground, new Float3(0, -0.5f, 0));
            ref RigidBodyComponent body = ref bodies.Add(ground);
            body.Motion = MotionKind.Static;
            body.HalfExtents = new Float3(10, 0.5f, 10);
            Guid zoneId = edit.CreateEntity("Zone");
            EntityHandle zoneEntity = edit.Resolve(zoneId);
            NavMeshZoneComponentManager zones = scene.GetSystem<NavMeshZoneComponentManager>()!;
            zones.Add(zoneEntity).Extents = new Float3(15, 10, 15);

            // No project: refused.
            Assert.False(Call(server, "navigation_bake", "{}").Ok);

            context.SetProject(project);

            // A zone with no asset: refused, saying what to do.
            Answer noAsset = Call(server, "navigation_bake", "{}");
            Assert.False(noAsset.Ok);
            Assert.Contains("Navigation Zone asset", noAsset.Error, StringComparison.Ordinal);

            // An entity that is not a zone: refused.
            Answer notAZone = Call(server, "navigation_bake", "{\"entity\":\"Ground\"}");
            Assert.False(notAZone.Ok);
            Assert.Contains("has no navigation zone component", notAZone.Error,
                StringComparison.Ordinal);

            // With the asset: baked, the scene's only zone found without naming it.
            Instance? asset = project!.SourceDb!.RootGroup.CreateInstance("BlockZone",
                "Navigation.NavigationZoneAsset");
            Assert.NotNull(asset);
            zones.Edit(zoneEntity).Zone.SetId(asset!.Id);

            Answer baked = Call(server, "navigation_bake", "{}");
            Assert.True(baked.Ok, baked.Error);
            Assert.True(baked.Payload!.Get("baked")?.AsBool());

            // The slab's box.
            Assert.Equal(12, baked.Payload.Get("triangles")?.AsInt());
            Assert.Equal(asset.Id.ToString("D"), baked.Payload.Get("asset")?.AsString());
            Assert.Equal(zoneId.ToString("D"), baked.Payload.Get("entity")?.AsString());

            NavigationZoneAsset stored =
                Assert.IsType<NavigationZoneAsset>(asset.ReadObject());
            Assert.True(NavigationZoneStorage.EnsureNavMeshLoaded(asset, stored).IsOk);
            Assert.NotEmpty(stored.NavMeshBlob);

            // Not while the page simulates.
            page.StartSimulation();
            Answer simulating = Call(server, "navigation_bake", "{\"entity\":\"Zone\"}");
            Assert.False(simulating.Ok);
            Assert.Contains("is simulating", simulating.Error, StringComparison.Ordinal);
            page.StopSimulation();
            context.SetProject(null);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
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

        Assert.Equal(LineState.Answered, server.HandleLine(request.ToString(), out string reply));
        JsonValue response = JsonValue.Parse(reply);
        JsonValue? result = response.Get("result");
        Assert.NotNull(result);

        bool ok = !(result!.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")?.At(0)?.Get("text")?.AsString() ?? string.Empty;
        return new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };
    }

    /// A tools/call's answer: the payload when it succeeded, or the error text.
    private sealed class Answer
    {
        internal bool Ok { get; init; }

        internal JsonValue? Payload { get; init; }

        internal string Error { get; init; } = string.Empty;
    }

    /// The extras the inspector's section shows, as labels, and the actions to press.
    private sealed class GatheredExtras : InspectorExtras
    {
        private readonly SceneEditContext m_edit;
        private readonly EditorContext m_context;

        internal GatheredExtras(SceneEditContext edit, EditorContext context)
        {
            m_edit = edit;
            m_context = context;
        }

        internal List<string> Labels { get; } = [];

        internal List<System.Action> Actions { get; } = [];

        public override SceneEditContext Edit => m_edit;

        public override EditorContext? Context => m_context;

        public override ReadOnlySpan<Guid> Entities => default;

        public override void AddNotice(string name,
            System.Action<System.Text.StringBuilder> message)
        {
        }

        public override void AddAction(string name, string label, string description,
            System.Action run)
        {
            Labels.Add(label);
            Actions.Add(run);
        }

        public override void AddSection(IPropertySource source, System.Action? refresh)
        {
        }
    }

    /// A page that IS a scene page to the rest of the editor: a headless scene and its edit
    /// context, the simulate state as a flag. No UI, no viewport. A copy of the scene suite's
    /// own, as the Beef's was: a private harness is not a published type.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
        Justification = "A test page's scene lives as long as the page; the suite drops both.")]
    private sealed class HeadlessScenePage : EditorPage, ISceneEditorPage
    {
        private readonly string m_title;
        private readonly Scene m_scene = new Scene("headless");
        private readonly SceneEditContext m_edit;
        private bool m_simulating;

        internal HeadlessScenePage(string title, Guid asset)
        {
            m_title = title;
            InstanceId = asset;
            m_edit = new SceneEditContext(m_scene, Commands);
        }

        public EditorCamera Camera { get; } = new EditorCamera();

        public ViewportCapture Capture { get; } = new ViewportCapture();

        public Diligent.Input.ScriptedInputSource? Scripted { get; private set; }

        public List<Guid> Framed { get; } = [];

        public override string Title => m_title;

        public SceneEditContext EditContext => m_edit;

        public bool IsSimulating => m_simulating;

        public bool IsPaused => false;

        public ViewportToolManager? ViewportTools => null;

        public GizmoController? Gizmos => null;

        public bool CameraOwnsInput => false;

        /// No viewport at all: the bake needs none, so every viewport answer is the refusal a
        /// headless page gives.
        public EditorCamera? ViewportCamera => null;

        public ViewportCapture LastViewportCapture => Capture;

        public double ScriptedInputTime => -1.0;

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

            return false;
        }

        public Result RequestProjectThumbnail() => Result.Fail(ErrorCode.NotSupported);

        public Result RequestViewportCapture(string path) => Result.Fail(ErrorCode.NotSupported);

        public void CompleteCapture(uint width, uint height)
        {
            Capture.State = ViewportCaptureState.Written;
            Capture.Width = width;
            Capture.Height = height;
        }

        public void FailCapture() => Capture.State = ViewportCaptureState.Failed;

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
