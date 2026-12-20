using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Editor.PropertyAnimation;
using Diligent.Editor.Sequence;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Engine.Sequencing;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Profiling;
using Diligent.PropertyAnimation.Pipeline;
using Diligent.Render;
using Diligent.Run;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Sequencing.Pipeline;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Scene;

// SceneEditorPage: the scene (and prefab) document editor, on the GUI from markup
// (Data/Editor/Scene.xml). Each page owns its own live scene, in its own scene manager (several
// pages are open at once; everything scene scoped is per page), and is made of parts: its viewport
// (the renderer drawing the scene into it, the camera, picking, the capture), its overlays,
// Simulate, the prefab flows and the view state kept per scene, each a class of its own. The page
// holds them together: it loads the scene, edits it through its edit context and its tools, saves
// it, follows a change made elsewhere, and says on the page when the scene did not load (and then
// refuses to save over it). Its bar (SceneBar: Save, Undo, Redo and the editing controls) acts on
// this page; its hierarchy is the scene's tree in its left pane, its inspector the selection's
// components in its right.

/// What a page asks of the editor. Borrowed but the markup loader, the services' own.
public sealed class SceneEditorPageServices
{
    public IApplicationHost? Host;

    /// What draws its viewport (null: none, a test).
    public GuiHost? Gui;

    /// The page's markup by its path under the data root.
    public Func<string, Node?>? LoadMarkup;

    /// The asset picker and the rest an asset slot asks (null: no picking, a test).
    public ResourceRefServices? Refs;

    /// The type icons the hierarchy and the inspector show by (null: none).
    public EditorIcons? Icons;

    /// Opens the picker for a request (the inspector's Add Component). Null: no picking, a test.
    public System.Action<PickerRequest>? Pick;

    /// Opens Create Asset (a title, a suggested name, a group to start; null: the top), told the
    /// group and the name chosen (the animation panel's New Clip). Null: none, a test.
    public System.Action<string, string, Group?, System.Action<Group, string>>? CreateAsset;

    /// The live runs, which the page's run joins so the subsystems keeping per run state (the GUI's
    /// screens, audio) hear it. Null: none, a test.
    public RunRegistry? Runs;
}

[SuppressMessage("Reliability", "CA1001",
    Justification = "A page's parts go in OnClose, as the Beef's destructor dropped them.")]
public sealed class SceneEditorPage : UIEditorPage, ISceneEditorPage
{
    public const string MarkupPath = "Editor/Scene.xml";

    private readonly EditorContext m_context;
    private readonly SceneEditorPageServices m_services;

    /// The page's run and its Simulate.
    private readonly SceneSimulation m_simulation = new SceneSimulation("Scene");

    /// This page's own scene group, in the page's run.
    private readonly SceneManager m_sceneManager = new SceneManager();

    private readonly SceneOverlays m_overlays = new SceneOverlays();
    private readonly ViewportToolManager m_viewportTools = new ViewportToolManager();
    private readonly GizmoRendererRegistry m_componentGizmos = new GizmoRendererRegistry();
    private readonly ViewDebugView m_debugView = new ViewDebugView();
    private readonly SceneViewport m_viewport;

    /// The context's (registry and tick).
    private readonly SceneSubsystem? m_scenes;

    private string m_title;

    /// The scene manager's.
    private Diligent.Scenes.Scene? m_scene;

    private bool m_loadFailed;
    private readonly bool m_isPrefab;

    /// Every edit, as this page's commands.
    private SceneEditContext? m_editContext;

    private PrefabFlows? m_prefabs;
    private SceneHierarchyView? m_hierarchy;
    private SceneInspectorView? m_inspector;

    /// An entity slot's pick, made the first time.
    private EntityPickerWindow? m_entityPicker;

    /// Under the viewport (null: no markup); a clip of its own, never the scene's history.
    private PropertyAnimationPanel? m_animation;

    /// Held: out of the splitter while hidden, nothing else holds it.
    private Node? m_animationPane;
    private bool m_animationShown;

    /// Takes a clip's open into the panel while the page is on screen; 0: none.
    private ulong m_openClipInterceptor;

    /// Under the viewport beside the animation panel (null: no markup); a sequence of its own,
    /// never the scene's history.
    private SequencePanel? m_sequence;
    private Node? m_sequencePane;
    private bool m_sequenceShown;
    private ulong m_openSequenceInterceptor;

    /// What the tools and their panels were made with.
    private ViewportToolHostContext m_toolHost = new ViewportToolHostContext();

    /// The manager's default tool.
    private SelectTransformTool? m_selectTool;

    /// The viewport's post show flags and debug view (not saved).
    private ViewPostOverride m_postOverride = new ViewPostOverride();

    /// The project's quality level the viewport previews; nil: the editor's own (not saved).
    private Guid m_qualityLevel;

    private Node m_content;
    private SceneBar? m_bar;
    private SceneHud? m_hud;

    /// The HUD's bottom end: what a camera sees.
    private SceneCameraPreview? m_cameraPreview;

    // The viewport tools on the bar, the active one's panel.
    private SceneTools? m_tools;
    private MessageBox? m_confirm;

    // The launcher's picture of the project: the default scene's view, taken once it settled when
    // there is none yet, and on every save of it.
    private bool m_thumbnailChecked;
    private float m_thumbnailWait;

    // A scene with no saved view is shown whole once its content has loaded (its bounds known),
    // unless the camera was moved meanwhile: where it opened, to tell.
    private bool m_frameWholePending;
    private Float3 m_openedEye = Float3.Zero;
    private float m_openedYaw;
    private float m_openedPitch;

    /// Takes `services`; `context` borrowed.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    public SceneEditorPage(EditorContext context, SceneEditorPageServices services,
        Instance instance)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(instance);

        m_context = context;
        m_services = services;
        m_title = instance.Name;

        // The id now, before the view state is read: the per scene prefs are keyed by it.
        InstanceId = instance.Id;
        m_isPrefab = AssetTypeNames.Matches(instance.TypeName, "PrefabDocument");

        SceneViewportServices view = new SceneViewportServices();
        IApplicationHost? host = m_services.Host;
        if (host != null)
        {
            m_scenes = host.Subsystems.GetSubsystem<SceneSubsystem>();
            view.Render = host.Subsystems.GetSubsystem<RenderSubsystem>();
            view.GameGui = host.Subsystems.GetSubsystem<Diligent.Engine.GUI.GuiSubsystem>();
        }

        m_viewport = new SceneViewport(view);
        m_content = new Panel();
        Build(instance);
    }

    // === UIEditorPage ===

    public override Node Content => m_content;

    public override string Title => m_title;

    // === ISceneEditorPage ===

    public SceneEditContext EditContext => m_editContext!;

    public bool IsSimulating => m_simulation.IsRunning;

    public bool IsPaused => m_simulation.IsPaused;

    public GizmoController? Gizmos => m_selectTool?.Gizmos;

    public bool CameraOwnsInput => m_viewport.CameraOwnsInput;

    public bool MarkersShown => m_overlays.Settings.ShowMarkers;

    /// The property animation panel under the viewport: a clip of its own, never the scene's
    /// history or its unsaved mark.
    public bool AnimationPanelShown => m_animationShown;

    public PropertyAnimationPanel? AnimationPanel => m_animation;

    /// The sequence panel under the viewport: a sequence of its own, never the scene's history or
    /// its unsaved mark. Selecting an entity never opens it: its toggle, the Scene menu or a
    /// sequence component's Edit Sequence does.
    public bool SequencePanelShown => m_sequenceShown;

    public SequencePanel? SequencePanelView => m_sequence;

    public EditorCamera? ViewportCamera => m_viewport.Camera;

    public ViewportCapture LastViewportCapture => m_viewport.LastCapture;

    public ViewportToolManager? ViewportTools => m_viewportTools;

    public double ScriptedInputTime => m_viewport.ScriptedTime;

    public Float2 ViewportPixels =>
        new Float2(m_viewport.View.RenderWidth, m_viewport.View.RenderHeight);

    // === For tests ===

    /// The page's live scene. NAMED ScenePtr in the Beef, where it was one.
    public Diligent.Scenes.Scene? LiveScene => m_scene;

    /// Whether the scene failed to load (and what the page says).
    public bool LoadFailed => m_loadFailed;

    public bool IsPrefab => m_isPrefab;

    public SceneOverlays Overlays => m_overlays;

    public SceneViewport Viewport => m_viewport;

    public SceneHierarchyView? Hierarchy => m_hierarchy;

    /// Its bar: the editing controls bound to the page's actions.
    public SceneBar? Bar => m_bar;

    /// Its HUD over the viewport.
    public SceneHud? Hud => m_hud;

    /// Its camera preview at the HUD's bottom end.
    public SceneCameraPreview? CameraPreview => m_cameraPreview;

    /// Its viewport tools on the bar, and the active one's panel.
    public SceneTools? ToolsView => m_tools;

    public SceneInspectorView? Inspector => m_inspector;

    public EntityPickerWindow? EntityPicker => m_entityPicker;

    public MessageBox? OpenConfirm => ((m_confirm != null) && m_confirm.IsOpen)
        ? m_confirm
        : null;

    /// The component gizmos this page draws: the built-in ones and every provider's.
    public GizmoRendererRegistry ComponentGizmos => m_componentGizmos;

    /// Whether its content is shown in the window now (its tab the one in front).
    public bool IsOnScreen => (m_content.RootNode is SceneRoot) && m_content.IsTreeVisible;

    /// The quality level the viewport is drawn at: the one its HUD chose while the project lists it
    /// and it resolves (BORROWED: the resource's); null draws it at the editor's own.
    public RenderQualitySettings? PreviewedQuality
    {
        get
        {
            EditorProject? project = m_context.Project;
            Resource.ResourceManager? resources = m_context.Resources;
            if ((m_qualityLevel == Guid.Empty) || (project == null) || (resources == null)
                || !project.Settings.IsQualityLevel(m_qualityLevel))
            {
                return null;
            }

            return resources.Bind<RenderQualityLevel>(m_qualityLevel).Get?.Values;
        }
    }

    private bool IsProjectDefaultScene
    {
        get
        {
            EditorProject? project = m_context.Project;
            return (project != null) && (InstanceId != Guid.Empty)
                && (project.Settings.DefaultSceneId == InstanceId);
        }
    }

    public Result RequestViewportCapture(string path) => m_viewport.RequestCapture(path, false);

    public bool BeginScriptedInput(Input.ScriptedInputSource source)
    {
        m_viewport.BeginScripted(source);
        return true;
    }

    public void EndScriptedInput() => m_viewport.EndScripted();

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab's capture reads a scene by reflection; the editor is not trimmed.")]
    public void CreatePrefabFromEntity(Guid entity) => m_prefabs?.CreateFromEntity(entity);

    public void PickAndSpawnPrefab(Guid parent) => m_prefabs?.PickAndSpawn(parent);

    public void ApplyInstanceToPrefab(Guid root) => m_prefabs?.Apply(root);

    public void RevertInstance(Guid root) => m_prefabs?.Revert(root);

    /// Opens the entity picker over the page's GUI for `request` (made the first time); false with
    /// no markup, no edit context, or the page in no GUI.
    public bool PickEntity(EntityPickRequest request)
    {
        if ((m_editContext == null) || (m_content.RootNode is not SceneRoot root)
            || (m_services.LoadMarkup == null))
        {
            return false;
        }

        if (m_entityPicker == null)
        {
            EntityPickerServices services = new EntityPickerServices
            {
                Icons = m_services.Icons,
                SceneIcon = m_isPrefab
                    ? "Editor/Icons/Types/PrefabDocument.svg"
                    : "Editor/Icons/Types/SceneDocument.svg",
                SceneName = () => m_title,
            };

            m_entityPicker = new EntityPickerWindow(m_editContext, services,
                m_services.LoadMarkup(EntityPickerWindow.MarkupPath));
        }

        return m_entityPicker.Open(root, request);
    }

    /// The panel shown editing the clip `clip` (empty: the one it has) and animating `entity`
    /// (empty: the one it binds), an unsaved clip asked about first (an animator's Edit Clip).
    public void EditAnimationClip(Guid clip, Guid entity)
    {
        if (m_animation == null)
        {
            return;
        }

        SetAnimationPanelShown(true);
        if (clip != Guid.Empty)
        {
            m_animation.RequestEditClip(clip, entity);
        }
        else if (entity != Guid.Empty)
        {
            m_animation.BindEntity(entity);
        }
    }

    /// The panel shown editing `sequence` (empty: the one it has), its cast filled from the sequence
    /// component on `owner` (empty: as it is), an unsaved sequence asked about first (a sequence
    /// component's Edit Sequence).
    public void EditSequence(Guid sequence, Guid owner)
    {
        if (m_sequence == null)
        {
            return;
        }

        SetSequencePanelShown(true);
        if (sequence == Guid.Empty)
        {
            return;
        }

        // The owner's sequence component gives the cast: each part's entity, or the owner itself.
        List<SequencePanelCast> cast = [];
        SequenceComponentManager? components = m_scene?.GetSystem<SequenceComponentManager>();
        EntityHandle handle = ((owner == Guid.Empty) || (m_scene == null))
            ? EntityHandle.Invalid
            : m_scene.FindEntity(owner);
        if ((ComponentFieldAccess.Box(components, handle) is SequenceComponent component)
            && (component.Cast != null))
        {
            foreach (SequenceCastEntry entry in component.Cast)
            {
                cast.Add(new SequencePanelCast(entry.Name,
                    entry.Self ? owner : entry.Entity.Id));
            }
        }

        m_sequence.RequestEditSequence(sequence, [.. cast]);
    }

    public bool PreviewSequence(Guid sequence, ReadOnlySpan<string> parts,
        ReadOnlySpan<Guid> entities, float time, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outError);

        if (m_sequence == null)
        {
            _ = outError.Append("this page has no sequence panel");
            return false;
        }

        if (m_sequence.Document.IsDirty && (m_sequence.Document.SequenceId != sequence))
        {
            _ = outError.Append($"the sequence panel holds unsaved edits to "
                + $"'{m_sequence.Document.Name}': save or discard them first");
            return false;
        }

        SetSequencePanelShown(true);

        List<SequencePanelCast> cast = [];
        for (int i = 0; (i < parts.Length) && (i < entities.Length); i++)
        {
            cast.Add(new SequencePanelCast(parts[i], entities[i]));
        }

        m_sequence.RequestEditSequence(sequence, [.. cast]);
        if (m_sequence.Document.SequenceId != sequence)
        {
            _ = outError.Append("no sequence with that guid in the project");
            return false;
        }

        m_sequence.Pause();
        m_sequence.Scrub(System.Math.Max(0.0f, time));
        return true;
    }

    /// The clip its animation panel edits, while unsaved: asked about beside the scene.
    public override void ListUnsavedBesides(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        if ((m_animation != null) && m_animation.Document.IsDirty)
        {
            outNames.Add($"The clip '{m_animation.Document.Name}'");
        }

        if ((m_sequence != null) && m_sequence.Document.IsDirty)
        {
            outNames.Add($"The sequence '{m_sequence.Document.Name}'");
        }
    }

    public override Result SaveBesides()
    {
        Result saved = ((m_animation != null) && m_animation.Document.IsDirty)
            ? m_animation.Save()
            : Result.Ok;
        if ((m_sequence != null) && m_sequence.Document.IsDirty)
        {
            Result sequenceSaved = m_sequence.Save();
            if (saved.IsOk)
            {
                saved = sequenceSaved;
            }
        }

        return saved;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    public override void OnUpdate(IApplicationHost host, float dt)
    {
        // The steps below each have their own scope: a large scene shows which costs.
        using IDisposable updateScope = GlobalProfiler.ProfileScope("ScenePage.Update");

        // A capture recorded last frame: the GPU finished the copy.
        m_viewport.CompleteCapture(host);

        // A scene with no saved view opens showing it whole once nothing is left loading, so its
        // bounds are whole; a camera the user has moved by then stays where they put it.
        if (m_frameWholePending && (m_scene != null)
            && ((m_context.Resources == null) || (m_context.Resources.PendingCount == 0)))
        {
            m_frameWholePending = false;
            EditorCamera camera = m_viewport.Camera;
            if ((camera.Position == m_openedEye) && (camera.Yaw == m_openedYaw)
                && (camera.Pitch == m_openedPitch))
            {
                // The bounds are world bounds.
                m_scene.UpdateTransforms();
                if (SceneLoading.SceneWorldBounds(m_scene, out AABB bounds))
                {
                    _ = SceneViewState.FrameWhole(bounds, camera);
                }
            }
        }

        // A project with no launcher picture gets one from its default scene, once the view has
        // been up a moment with nothing left loading (content pops in asynchronously).
        if (!m_thumbnailChecked && IsProjectDefaultScene)
        {
            m_thumbnailWait += dt;
            bool settled = (m_context.Resources == null)
                || (m_context.Resources.PendingCount == 0);
            if ((m_thumbnailWait > 1.5f) && settled && m_viewport.IsShown)
            {
                m_thumbnailChecked = true;
                if (!FileSystem.FileExists(
                    ProjectScaffold.ThumbnailPath(m_context.Project!.Directory)))
                {
                    _ = RequestProjectThumbnail();
                }
            }
        }

        if ((m_animation != null) && m_animationShown)
        {
            m_animation.Update(dt, m_simulation.IsRunning);
        }

        if ((m_sequence != null) && m_sequenceShown)
        {
            m_sequence.Update(dt, m_simulation.IsRunning);
        }

        // A playtest's frame (viewport_run), before the view's input is read.
        m_viewport.AdvanceScripted(dt);

        // A modal tool (a brush) owns Shift + wheel to size itself, so the camera leaves that wheel
        // to it; the bare wheel stays the camera's under a brush too.
        bool modalTool = (m_viewportTools.ActiveTool != null)
            && (m_viewportTools.ActiveTool != m_selectTool);

        // Its Shift read with the pointer: the brush's panel, just used, may have the keys.
        bool active = m_viewport.UpdateCamera(dt, !(modalTool && m_viewport.ShiftHeld));
        if (active && m_viewport.ZoomedThisFrame && (m_hud != null))
        {
            m_hud.Zoomed();
        }

        if (m_editContext != null)
        {
            using IDisposable toolScope = GlobalProfiler.ProfileScope("ScenePage.Tools");
            UpdateTools(active, dt);
        }

        // The page's run: its bus drained once a frame (events a Simulate tick emitted last frame
        // arrive now).
        //
        // THE BEEF ALSO ADVANCED ITS SCRIPT HOST'S CLOCK here, which the script runtime needed; a
        // behaviour runs on its scene's system in this port, so the scene's own tick is its clock.
        SimulationRun run = m_simulation.Run;
        using (IDisposable runScope = GlobalProfiler.ProfileScope("ScenePage.Run"))
        {
            run.DrainEvents();
        }

        // Clicking into a simulating viewport makes its run the one heard, as with a Game tab.
        if (m_simulation.IsRunning && (m_services.Runs != null) && m_viewport.IsFocused
            && !ReferenceEquals(m_services.Runs.Focused, run))
        {
            m_services.Runs.SetFocused(run);
        }

        // The overlays into this viewport's own debug list (the lists clear each frame, so they are
        // drawn again every frame); none on the frame a project picture is captured.
        DebugDraw? dd = m_viewport.Overlay;
        if ((dd != null) && (m_scene != null) && !m_viewport.CleanCaptureFrame)
        {
            SceneOverlayFrame frame = new SceneOverlayFrame
            {
                Scene = m_scene,
                Selection = m_editContext?.EntitySelection,
                Camera = m_viewport.Camera,
                Width = m_viewport.View.RenderWidth,
                Height = m_viewport.View.RenderHeight,
                Tools = m_viewportTools,
                ComponentGizmos = m_componentGizmos,
            };

            if ((m_animation != null) && m_animationShown && m_animation.Preview.IsPosing)
            {
                frame.Previewed = m_animation.Preview.PosedEntity;
            }

            using IDisposable overlayScope = GlobalProfiler.ProfileScope("ScenePage.Overlays");
            m_overlays.Draw(dd, frame);
        }

        if (m_tools != null)
        {
            using IDisposable toolsSync = GlobalProfiler.ProfileScope("ScenePage.ToolsSync");
            m_tools.Sync();
        }

        if (m_hud != null)
        {
            using IDisposable hudScope = GlobalProfiler.ProfileScope("ScenePage.Hud");
            m_hud.Update(dt, m_viewport.View.RenderHeight);
        }

        if (m_cameraPreview != null)
        {
            using IDisposable previewScope =
                GlobalProfiler.ProfileScope("ScenePage.CameraPreview");
            m_cameraPreview.Update();
        }

        if (m_hierarchy != null)
        {
            using IDisposable treeScope = GlobalProfiler.ProfileScope("ScenePage.Hierarchy");

            // The scene changed: built again.
            m_hierarchy.Refresh();
        }

        if (m_inspector != null)
        {
            using IDisposable inspectorScope =
                GlobalProfiler.ProfileScope("ScenePage.Inspector");

            // The selection or its components changed: built again; else its values.
            m_inspector.Refresh();
        }

        // A move snapping by the grid's cell takes the cell where the camera is now.
        GizmoController? gizmos = Gizmos;
        if ((gizmos != null) && gizmos.MoveSnapsToGrid)
        {
            gizmos.Gizmo.TranslateSnap =
                m_overlays.CurrentGridSpacing(m_viewport.Camera).Spacing;
        }

        if (m_bar != null)
        {
            using IDisposable barScope = GlobalProfiler.ProfileScope("ScenePage.Bar");
            m_bar.Sync();
        }
    }

    /// Inside the app's one renderer bracket, before the GUI draws.
    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if (m_scene == null)
        {
            return;
        }

        m_viewport.SetQualityLevel(PreviewedQuality);
        m_viewport.Render(ref frame, m_scene, m_postOverride,
            m_viewport.CleanCaptureFrame ? null : m_debugView);
        m_cameraPreview?.Render(ref frame);
    }

    /// A Simulate's screens over its view, as a Game tab shows its run's, and a requested capture,
    /// once the renderer composed the frame.
    public override void OnAfterSceneRender(IApplicationHost host, ref FrameContext frame) =>
        m_viewport.AfterRender(host, ref frame,
            m_simulation.IsRunning ? m_simulation.Run : null);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    public override void OnClose()
    {
        if (m_openClipInterceptor != 0)
        {
            m_context.RemoveOpenAssetInterceptor(m_openClipInterceptor);
            m_openClipInterceptor = 0;
        }

        if (m_openSequenceInterceptor != 0)
        {
            m_context.RemoveOpenAssetInterceptor(m_openSequenceInterceptor);
            m_openSequenceInterceptor = 0;
        }

        // What the panels' previews posed goes back while the scene is here.
        m_animation?.StopPreview();
        m_animation = null;
        m_sequence?.StopPreview();
        m_sequence = null;

        // Each lets the scene's tree, the selection and its sources go before the scene does.
        m_entityPicker?.Detach();
        m_entityPicker = null;
        m_cameraPreview = null;
        m_inspector?.Detach();
        m_inspector = null;
        m_hierarchy?.Detach();
        m_hierarchy = null;

        // Where the scene was left: the camera, the selection, the panes, for the next open.
        if (m_scene != null)
        {
            SaveViewState();
        }

        // A tool's panel goes before the scene it shows.
        m_tools?.Detach();
        m_tools = null;
        m_viewport.Close(m_services.Host);
        if (m_scene != null)
        {
            // A Simulate under way ends here: the scene stops and the run's session with it, so
            // what its behaviours showed and played goes now, not when the page is dropped.
            m_simulation.Abandon(m_scene);

            // Aware subsystems are told OnSceneDestroyed.
            m_sceneManager.DestroyScene(m_scene);
            m_scene = null;
        }

        m_scenes?.UnregisterManager(m_sceneManager);

        // The run goes with the page. THE BEEF ALSO TOOK ITS `GuiFacade` OFF and ended the GUI's
        // run scripts by hand; the GUI subsystem listens to the runs here, so a run's screen tier
        // goes with its session on its own.
        m_simulation.Close();
    }

    /// Saves the scene, or the prefab once it has one root and does not hold itself; a saved prefab
    /// rebuilds its instances in every other open scene, and its loaded resource reloads. A scene
    /// that did not load is never saved over. During Simulate it writes the scene as it was when
    /// Simulate started: what the run changed is not an edit.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene's save writes its components by reflection. The editor is not trimmed.")]
    public override Result Save()
    {
        if ((m_scene == null) || (m_context.Project == null))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        Instance? instance = m_context.Project.SourceDb.GetInstance(InstanceId);
        if (instance == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // A scene that did not load is empty here: saving would write that over its source.
        if (m_loadFailed)
        {
            m_context.Notify(NoticeKind.Warning,
                $"'{m_title}' did not load, so it is not saved over: the Console says why.");
            return Result.Fail(ErrorCode.NotSupported);
        }

        // During Simulate the scene holds what the run did to it; the scene the edits made is the
        // one Simulate started from, rebuilt aside from its snapshot.
        bool simulating = IsSimulating;
        Diligent.Scenes.Scene source = m_scene;
        if (simulating)
        {
            source = m_sceneManager.CreateScene(m_scene.Name, false);
            source.SetSimulationEnabled(false);

            Result restored = m_simulation.RestoreStartInto(source);
            if (restored.IsError)
            {
                m_sceneManager.DestroyScene(source);
                m_context.Notify(NoticeKind.Error,
                    $"'{m_title}' was not saved: the scene Simulate started from could not be "
                    + "rebuilt. Stop Simulate and save again.");
                return restored;
            }
        }

        Result saved = SaveSceneFrom(source, instance);
        if (simulating)
        {
            m_sceneManager.DestroyScene(source);
        }

        if (saved.IsError)
        {
            return saved;
        }

        ClearDirty();

        bool isPrefab = AssetTypeNames.Matches(instance.TypeName, "PrefabDocument");
        GlobalLogger.Log(LogLevel.Information,
            $"Editor: saved {(isPrefab ? "prefab" : "scene")} '{m_title}'");

        // The launcher's picture of the project follows its default scene as it is saved (a running
        // Simulate would picture the run, not the scene).
        if (!isPrefab && !simulating && IsProjectDefaultScene)
        {
            _ = RequestProjectThumbnail();
        }

        // The template changed: its instances in every other open scene rebuild, their overrides
        // kept.
        if (isPrefab && (m_prefabs != null))
        {
            m_prefabs.RebuildOtherInstances(instance);
        }

        // And the loaded prefab reads it again, so the next spawn of a running game is the saved
        // one. A page's own save is not an outside change (the watcher skips it), so nothing else
        // would tell it.
        if (isPrefab)
        {
            m_context.ReloadAuthoredResource(InstanceId);
        }

        return saved;
    }

    public override void OnSavedAs(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        base.OnSavedAs(instance);
        m_title = instance.Name;

        // SavePrefab stamps the document's name from the scene, so the fork gets its own.
        m_scene?.SetName(instance.Name);
        m_simulation.Run.SetName(instance.Name);
    }

    /// The asset changed under this page (apply to prefab from another page): read again, its
    /// history gone; unsaved edits are never clobbered, the page warns instead.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    public override void OnAssetExternallyModified()
    {
        if ((m_scene == null) || (m_context.Project == null))
        {
            return;
        }

        if (IsDirty)
        {
            m_context.Notify(NoticeKind.Warning,
                $"'{m_title}' changed on disk but has unsaved edits here - not refreshed.");
            return;
        }

        if (IsSimulating)
        {
            m_context.Notify(NoticeKind.Warning,
                $"'{m_title}' changed on disk while it simulates - stop Simulate and reload it "
                + "to see the change.");
            return;
        }

        _ = ReloadFromSource();
    }

    /// Stops Simulate first: its run is not an edit, and it locks the history.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    public override bool DiscardChanges()
    {
        StopSimulation();
        return base.DiscardChanges();
    }

    /// Reads the scene again from its asset, dropping the history. False while Simulate runs (its
    /// stop would put the old scene back).
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    public override bool ReloadFromSource()
    {
        if ((m_scene == null) || (m_context.Project == null) || IsSimulating)
        {
            return false;
        }

        Instance? instance = m_context.Project.SourceDb.GetInstance(InstanceId);
        if (instance == null)
        {
            return false;
        }

        // The same entities come back from the stream; the history predates the reload and would
        // replay onto the old content, so it goes.
        while (m_scene.FirstRoot.IsAssigned)
        {
            m_scene.DestroyEntity(m_scene.FirstRoot);
        }

        m_scene.ClearPrefabInstances();
        m_editContext!.EntitySelection.Clear();
        Commands.Clear();

        Result loaded = SceneLoading.LoadEditorScene(m_context, instance, m_scene);
        m_loadFailed = loaded.IsError && (loaded.Error != ErrorCode.NotFound);

        UIWidget? state = Find<UIWidget>("scene-state");
        if (state != null)
        {
            state.Displayed = m_loadFailed;
        }

        ClearDirty();
        return true;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene snapshot reads its components by reflection. The editor is not trimmed.")]
    public void StartSimulation()
    {
        // The scene as it is, not as the panels posed it, is what the run starts from and what its
        // end puts back.
        StopPreviews();
        if ((m_scene == null) || !m_simulation.Start(m_scene, Commands))
        {
            return;
        }

        // The page Simulate was pressed in is the run heard, as the tab Play was pressed in is.
        m_services.Runs?.SetFocused(m_simulation.Run);

        // Modal edit tools (terrain sculpt) share runtime state with the simulation (the collider):
        // back to the default select tool for the run.
        m_viewportTools.ActivateDefault();
    }

    public void PauseSimulation(bool paused)
    {
        if (m_scene != null)
        {
            m_simulation.Pause(m_scene, paused);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene snapshot reads its components by reflection. The editor is not trimmed.")]
    public void StopSimulation()
    {
        if (m_scene != null)
        {
            m_simulation.Stop(m_scene, Commands, m_context.Resources);
        }
    }

    public void SetMarkersShown(bool shown)
    {
        m_overlays.Settings.ShowMarkers = shown;
        SaveViewState();
    }

    public void SetAnimationPanelShown(bool shown)
    {
        if ((m_animation == null) || (m_animationPane == null) || (shown == m_animationShown)
            || (Find<Splitter>("scene-center") == null))
        {
            return;
        }

        m_animationShown = shown;
        if (!shown)
        {
            // What it posed goes back with it.
            m_animation.StopPreview();
        }

        ShowPaneUnderViewport(m_animationPane, shown);
    }

    public void SetSequencePanelShown(bool shown)
    {
        if ((m_sequence == null) || (m_sequencePane == null) || (shown == m_sequenceShown)
            || (Find<Splitter>("scene-center") == null))
        {
            return;
        }

        m_sequenceShown = shown;
        if (!shown)
        {
            // What it posed goes back with it.
            m_sequence.StopPreview();
        }

        ShowPaneUnderViewport(m_sequencePane, shown);
    }

    public bool FrameEntities(ReadOnlySpan<Guid> entities, bool ease) =>
        (m_scene != null) && m_viewport.Frame(m_scene, entities, ease);

    public Result RequestProjectThumbnail()
    {
        if (m_context.Project == null)
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        string path = ProjectScaffold.ThumbnailPath(m_context.Project.Directory);
        FileSystem.CreateDirectory(CorePath.Parent(path).ToString());
        return m_viewport.RequestCapture(path, true);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene page reads its scene's components by reflection. The editor is not trimmed.")]
    private void Build(Instance instance)
    {
        EditorContext context = m_context;
        IApplicationHost? host = m_services.Host;

        // The page's run: its scenes belong to it, and the runs it joins tell the subsystems that
        // keep per run state (the GUI's screens, audio) when a Simulate starts and stops.
        SimulationRun run = m_simulation.Run;
        run.SetName(m_title);

        // It leaves the registry as it is dropped, with the page.
        m_services.Runs?.Add(run);

        // Its own live scene in its own scene manager, registered with the subsystem so it ticks.
        if (m_scenes != null)
        {
            m_scenes.RegisterManager(m_sceneManager);

            // The run is set before the scene is made, so systems binding as it is assembled see it
            // and its bus (its behaviours bind to the run's host); OnUpdate drains the run's bus
            // once a frame.
            m_sceneManager.SetSceneRun(run);
            m_scene = m_sceneManager.CreateScene(instance.Name);

            // Edit mode is frozen; Simulate unfreezes it.
            m_scene.SetSimulationEnabled(false);

            Result loaded = SceneLoading.LoadEditorScene(context, instance, m_scene);
            if (loaded.IsOk)
            {
                GlobalLogger.Log(LogLevel.Information, $"Editor: opened scene '{m_title}'");
            }
            else if (loaded.Error == ErrorCode.NotFound)
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Editor: new scene '{m_title}' (no scene stream yet)");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error, $"Editor: scene '{m_title}' failed to load");
                m_loadFailed = true;
            }
        }

        if (m_scene != null)
        {
            m_editContext = new SceneEditContext(m_scene, Commands);
            m_editContext.SetResources(context.Resources);

            // A settings edit that lands in a profile (the block's source is a profile) is written
            // to the profile's asset by the save flow, like any live asset edit.
            SceneEditContext profileEdit = m_editContext;

            // The profile's write goes with this page's save.
            EditorCommandStack owner = Commands;
            m_editContext.OnSettingsProfileEdited = (type, profile) =>
            {
                SceneSystem? system = profileEdit.FindSystemBySettingsType(type);
                if (system != null)
                {
                    SettingsProfiles.QueueEdit(context, owner, system, profile);
                }
            };

            m_editContext.SetPrefabResolver(SceneLoading.ProjectPrefabResolver(context));
            BuildTools(context);
            BuiltinGizmoRenderers.Register(m_componentGizmos);

            // A plugin's components' gizmos.
            GizmoRendererProviders.AddTo(m_componentGizmos);

            PrefabFlowServices flows = new PrefabFlowServices
            {
                Context = context,
                Edit = m_editContext,
                Scenes = m_scenes,
                PageAsset = () => InstanceId,
                Confirm = Confirm,
                Later = Later,
            };

            ResourceRefServices? refs = m_services.Refs;
            if (refs?.Pick != null)
            {
                flows.PickAsset = (types, chosen) => refs.Pick(types, Guid.Empty, chosen);
            }

            m_prefabs = new PrefabFlows(flows);
        }

        // The page from its markup: the bar over the hierarchy, the viewport and the inspector.
        Node? content = m_services.LoadMarkup?.Invoke(MarkupPath);
        if (content != null)
        {
            m_content = content;
        }

        Node? viewportPane = Find<Node>("scene-viewport");
        _ = (viewportPane ?? m_content).AddChildAt(m_viewport.View, 0);
        m_viewport.HostIn(m_services.Gui);
        if (m_editContext != null)
        {
            BuildHud(context, viewportPane);
        }

        m_bar = new SceneBar(context.Actions, this, id => Find<ButtonBase>(id),
            Find<Label>("scene-simulate-state"), () => Gizmos);

        // A prefab is marked as one: the same page edits both.
        UIWidget? kind = Find<UIWidget>("scene-kind");
        if (kind != null)
        {
            kind.Displayed = m_isPrefab;
        }

        // A scene that did not load says so where it would show, not only in the log.
        UIWidget? state = Find<UIWidget>("scene-state");
        if (state != null)
        {
            state.Displayed = m_loadFailed || (m_scene == null);
        }

        if (m_scene == null)
        {
            Label? text = Find<Label>("scene-state-text");
            if (text != null)
            {
                text.Text = "The editor has no scenes to show it in.";
            }
        }

        BuildHierarchy(context);
        BuildInspector(context);
        BuildAnimationPanel(context);
        BuildSequencePanel(context);
        m_overlays.Settings = SceneViewState.LoadOverlays(context.ProjectEditorSettings,
            InstanceId, m_overlays.Settings);
        RestoreViewState();
    }

    private void BuildHud(EditorContext context, Node? viewportPane)
    {
        // The HUD over the viewport: the chips, the stats and the view gizmo, the tool's status.
        SceneHudServices hud = new SceneHudServices
        {
            Context = context,
            Edit = m_editContext,
            Camera = m_viewport.Camera,
            Overlays = m_overlays,
            Post = () => m_postOverride,
            SetPost = post => m_postOverride = post,
            DebugView = m_debugView,
            Tools = m_viewportTools,
            SelectTool = m_selectTool,
            Gizmos = () => Gizmos,
            OverlaysChanged = SaveViewState,
            QualityLevel = () => m_qualityLevel,
            SetQualityLevel = level => m_qualityLevel = level,
            QualityLevels = outLevels => m_context.Project?.QualityLevels(outLevels),
        };

        RenderSubsystem? renderer = m_viewport.Renderer;
        if (renderer != null)
        {
            hud.DebugResources = rows => renderer.GetDebugResources(rows);
        }

        if (m_services.Pick != null)
        {
            hud.Pick = request => m_services.Pick!(request);
        }

        m_hud = new SceneHud(hud, id => Find<Node>(id));

        // The camera preview at the HUD's bottom end: the selected or pinned camera's view.
        if (viewportPane != null)
        {
            SceneCameraPreviewServices preview = new SceneCameraPreviewServices
            {
                Edit = m_editContext,
                Icons = m_services.Icons,
                Render = m_viewport.Renderer,
            };

            m_cameraPreview = new SceneCameraPreview(preview, viewportPane);
            m_cameraPreview.HostIn(m_services.Gui);
        }

        // The viewport tools on the bar, and the active one's panel over the view.
        m_tools = new SceneTools(new SceneToolsServices
        {
            Context = context,
            Page = this,
            Tools = m_viewportTools,
            HostContext = m_toolHost,
            BarEnd = Find<Node>("scene-tools-end"),
            Pane = Find<Node>("scene-viewport"),
            Zone = Find<Node>("hud-top-start"),
            PlaceChanged = SaveViewState,
        });
    }

    // The hierarchy in its pane: the scene's tree, the page's selection.
    private void BuildHierarchy(EditorContext context)
    {
        Node? pane = (m_editContext != null) ? Find<Node>("scene-hierarchy") : null;
        if (pane == null)
        {
            return;
        }

        m_hierarchy = new SceneHierarchyView(m_editContext!, new SceneHierarchyServices
        {
            Context = context,
            Page = this,
            Icons = m_services.Icons,
            SceneIcon = m_isPrefab
                ? "Editor/Icons/Types/PrefabDocument.svg"
                : "Editor/Icons/Types/SceneDocument.svg",
            SceneName = () => m_title,
            Frame = entity => _ = FrameEntities([entity], true),
            SpawnPrefab = SpawnPrefabInstance,
        }, pane);
    }

    // The inspector in its pane: the selection's entities and components.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The inspector reads its objects' fields by reflection. The editor is not trimmed.")]
    private void BuildInspector(EditorContext context)
    {
        Node? pane = (m_editContext != null) ? Find<Node>("scene-inspector") : null;
        if (pane == null)
        {
            return;
        }

        SceneInspectorServices inspector = new SceneInspectorServices
        {
            Context = context,
            Page = this,
            Icons = m_services.Icons,
            Refs = m_services.Refs,
            Resources = context.Resources,
            PickEntity = request => _ = PickEntity(request),
            Simulating = () => m_simulation.IsRunning,
            SceneSelected = () => (m_hierarchy != null) && m_hierarchy.SceneSelected,
            SceneIcon = m_isPrefab
                ? "Editor/Icons/Types/PrefabDocument.svg"
                : "Editor/Icons/Types/SceneDocument.svg",
            SceneName = () => m_title,
        };

        if (m_services.Pick != null)
        {
            inspector.Pick = request => m_services.Pick!(request);
        }

        m_inspector = new SceneInspectorView(m_editContext!, inspector, pane);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab's spawn reads a scene by reflection; the editor is not trimmed.")]
    private bool SpawnPrefabInstance(Guid prefab, Guid parent) =>
        (m_prefabs != null) && m_prefabs.Spawn(prefab, parent);

    private void BuildAnimationPanel(EditorContext context)
    {
        // Under the viewport, its pane out of the splitter until shown (a pane that goes gives its
        // share to the viewport).
        Node? pane = Find<Node>("scene-animation");
        if ((pane == null) || (m_scene == null) || (m_editContext == null)
            || (m_services.LoadMarkup == null))
        {
            return;
        }

        Node? content = m_services.LoadMarkup(PropertyAnimationPanel.MarkupPath);
        if (content == null)
        {
            return;
        }

        _ = pane.AddChild(content);
        m_animation = new PropertyAnimationPanel(context, m_scene, content)
        {
            SelectedEntity = () => m_editContext.EntitySelection.IsEmpty
                ? Guid.Empty
                : m_editContext.EntitySelection.Primary,
            GuardUnsaved = AskAboutClip,

            // Hidden: what it posed goes back, its clip stays open in it (unsaved or not) for next
            // time.
            RequestClose = () => Later(() => SetAnimationPanelShown(false)),

            // New: the clip named and placed in Create Asset (Animations and the entity's name to
            // start), then opened; an animator on the entity with no clip yet plays it.
            RequestNewClip = () => AskAboutClip(NewClip),

            // Pick: the page's entity picker, the bound entity lit.
            RequestPickEntity = (current, chosen) => _ = PickEntity(new EntityPickRequest
            {
                Current = current,
                Chosen = chosen,
            }),
        };

        ResourceRefServices? refs = m_services.Refs;
        if (refs?.Pick != null)
        {
            m_animation.RequestOpenClip = () => refs.Pick(["PropertyAnimationClipAsset"],
                m_animation!.Document.ClipId, picked =>
                {
                    if (picked != Guid.Empty)
                    {
                        m_animation.RequestEditClip(picked, Guid.Empty);
                    }
                });
        }

        // A clip opened from the browser or a slot while this page is on screen: into the panel,
        // shown, bound to the selected entity (the old page's), not a page of its own.
        m_openClipInterceptor = m_context.AddOpenAssetInterceptor(opened =>
        {
            if (!AssetTypeNames.Matches(opened.TypeName, "PropertyAnimationClipAsset")
                || !IsOnScreen)
            {
                return false;
            }

            SetAnimationPanelShown(true);

            Selection<Guid> selection = m_editContext.EntitySelection;
            m_animation!.RequestEditClip(opened.Id,
                selection.IsEmpty ? Guid.Empty : selection.Primary);
            return true;
        });

        m_animationPane = pane;

        // Hidden until shown.
        pane.Parent?.RemoveChild(pane);
    }

    private void BuildSequencePanel(EditorContext context)
    {
        // Under the viewport beside the animation panel, its pane out of the splitter until shown.
        Node? pane = Find<Node>("scene-sequence");
        if ((pane == null) || (m_scene == null) || (m_editContext == null)
            || (m_services.LoadMarkup == null))
        {
            return;
        }

        Node? content = m_services.LoadMarkup(SequencePanel.MarkupPath);
        if (content == null)
        {
            return;
        }

        _ = pane.AddChild(content);
        m_sequence = new SequencePanel(context, m_scene, content, m_services.Refs)
        {
            SelectedEntity = () => m_editContext.EntitySelection.IsEmpty
                ? Guid.Empty
                : m_editContext.EntitySelection.Primary,
            GuardUnsaved = AskAboutSequence,

            // Hidden: what it posed goes back, its sequence stays open in it for next time.
            RequestClose = () => Later(() => SetSequencePanelShown(false)),
            RequestNewSequence = () => AskAboutSequence(NewSequence),
        };

        ResourceRefServices? refs = m_services.Refs;
        if (refs?.Pick != null)
        {
            m_sequence.RequestOpenSequence = () => refs.Pick(["SequenceAsset"],
                m_sequence!.Document.SequenceId, picked =>
                {
                    if (picked != Guid.Empty)
                    {
                        m_sequence.RequestEditSequence(picked, default);
                    }
                });
        }

        // A sequence opened from the browser or a slot while this page is on screen: into the
        // panel, shown, not a page of its own.
        m_openSequenceInterceptor = m_context.AddOpenAssetInterceptor(opened =>
        {
            if (!AssetTypeNames.Matches(opened.TypeName, "SequenceAsset") || !IsOnScreen)
            {
                return false;
            }

            SetSequencePanelShown(true);
            m_sequence!.RequestEditSequence(opened.Id, default);
            return true;
        });

        m_sequencePane = pane;

        // Hidden until shown.
        pane.Parent?.RemoveChild(pane);
    }

    // New Sequence: named and placed (Create Asset, starting in Sequences), then opened.
    private void NewSequence()
    {
        Group? top = m_context.Project?.SourceDb.RootGroup;
        if (top == null)
        {
            return;
        }

        Group? sequences = null;
        foreach (Group child in top.Groups)
        {
            if (child.Name == "Sequences")
            {
                sequences = child;
            }
        }

        string suggested = (sequences ?? top).UniqueInstanceName("Sequence");

        void Make(Group group, string name)
        {
            Instance? made = SequenceCreators.CreateSequence(group, name);
            if (made == null)
            {
                m_context.Notify(NoticeKind.Warning,
                    "The sequence could not be made; the Console says why.");
                return;
            }

            _ = m_sequence!.LoadSequence(made.Id);
        }

        if (m_services.CreateAsset != null)
        {
            m_services.CreateAsset("New Sequence", suggested, sequences, Make);
            return;
        }

        // No dialog (a test): Sequences, as suggested.
        sequences ??= top.CreateGroup("Sequences");
        if (sequences != null)
        {
            Make(sequences, suggested);
        }
    }

    // New Clip: named and placed (Create Asset), opened, given to the entity's animator when it has
    // none.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A component's reference is written by reflection. The editor is not trimmed.")]
    private void NewClip()
    {
        Group? top = m_context.Project?.SourceDb.RootGroup;
        if ((top == null) || (m_animation == null) || (m_scene == null))
        {
            return;
        }

        Group? animations = null;
        foreach (Group child in top.Groups)
        {
            if (child.Name == "Animations")
            {
                animations = child;
            }
        }

        Guid entity = m_animation.BoundEntity;
        EntityHandle handle = (entity == Guid.Empty)
            ? EntityHandle.Invalid
            : m_scene.FindEntity(entity);

        // A name not taken where it starts.
        string start = handle.IsAssigned
            ? $"{m_scene.GetEntityName(handle)} Clip"
            : "Clip";
        string suggested = (animations ?? top).UniqueInstanceName(start);

        void Make(Group group, string name)
        {
            Instance? made = PropertyAnimationCreators.CreateClip(group, name);
            if (made == null)
            {
                m_context.Notify(NoticeKind.Warning,
                    "The clip could not be made; the Console says why.");
                return;
            }

            _ = m_animation!.LoadClip(made.Id);
            GiveClipToAnimator(entity, made.Id);
        }

        if (m_services.CreateAsset != null)
        {
            m_services.CreateAsset("New Clip", suggested, animations, Make);
            return;
        }

        // No dialog (a test): Animations, as suggested.
        animations ??= top.CreateGroup("Animations");
        if (animations != null)
        {
            // Made unique there.
            Make(animations, suggested);
        }
    }

    // Only an animator with no clip takes it: one that plays another keeps it (this is another
    // clip).
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A component's reference is written by reflection. The editor is not trimmed.")]
    private void GiveClipToAnimator(Guid entity, Guid clip)
    {
        PropertyAnimatorComponentManager? animators =
            m_scene?.GetSystem<PropertyAnimatorComponentManager>();
        EntityHandle handle = ((entity == Guid.Empty) || (m_scene == null))
            ? EntityHandle.Invalid
            : m_scene.FindEntity(entity);
        if ((ComponentFieldAccess.Box(animators, handle)
                is not PropertyAnimatorComponent animator)
            || (animator.Clip.Id != Guid.Empty))
        {
            return;
        }

        m_editContext!.SetComponentResourceRef(entity, typeof(PropertyAnimatorComponent), "Clip",
            clip, m_context.Resources);
    }

    private void BuildTools(EditorContext context)
    {
        // The default.
        m_selectTool = (SelectTransformTool)m_viewportTools.Add(
            new SelectTransformTool(m_editContext!))!;

        // The GPU pick over this page's viewport.
        m_selectTool.SetPicker(m_viewport.Picker);
        m_toolHost.Scene = m_scene;
        m_toolHost.Commands = Commands;
        m_toolHost.EntitySelection = m_editContext!.EntitySelection;
        m_toolHost.Picker = m_viewport.Picker;

        // A tool that edits a cooked product live (terrain sculpt) registers its write back to the
        // source on the context; the save flow drains it.
        m_toolHost.AssetEdits = context;
        m_toolHost.EditorContext = context;
        ViewportToolProviderRegistry.CreateAll(m_viewportTools, m_toolHost);
    }

    /// The viewport tools' frame of input (picking lives in the select tool). Runs every frame so
    /// the active tool follows selections and undo while the mouse is elsewhere (the pointer then
    /// flagged invalid). The page keeps the camera's policy: no buttons and no keyboard for the
    /// tools while the camera has the mouse; Simulate is editing locked.
    private void UpdateTools(bool viewportActive, float deltaSeconds)
    {
        EditorCamera camera = m_viewport.Camera;
        ViewportToolInput input = new ViewportToolInput
        {
            DeltaSeconds = deltaSeconds,

            // The draw eye: under orthographic what lies behind the eye's own plane is in view too,
            // and the gizmo's size and the marquee take a depth from here (the eye in perspective).
            CameraPosition = camera.DrawEye,
            CameraForward = camera.Forward,
            CameraUp = camera.Up,
            FovY = camera.FovY,
            OrthoHeight = camera.Orthographic ? camera.OrthoHeight : 0.0f,

            // Simulate: edits are refused (the select tool's read only gizmo); selecting still
            // works.
            EditingLocked = m_simulation.IsRunning,
        };

        bool hasRay = m_viewport.MouseRay(out GizmoRay ray);
        input.PointerValid = viewportActive && hasRay;
        if (hasRay)
        {
            input.Ray = new ViewportRay
            {
                Origin = ray.Origin,
                Direction = ray.Direction,
            };
        }

        input.PointerOver = m_viewport.IsHovered;
        if (!input.PointerValid)
        {
            _ = m_viewportTools.Update(input);
            return;
        }

        Shell.IMouse? mouse = m_viewport.Mouse;
        Shell.IKeyboard? keyboard = m_viewport.Keyboard;
        if (mouse == null)
        {
            _ = m_viewportTools.Update(input);
            return;
        }

        // The pointer's pixel and the view's size: the GPU pick's input, in the render target's
        // space.
        input.PointerX = (int)mouse.X;
        input.PointerY = (int)mouse.Y;
        input.ViewportWidth = m_viewport.View.RenderWidth;
        input.ViewportHeight = m_viewport.View.RenderHeight;

        bool cameraOwnsMouse = m_viewport.CameraOwnsInput;
        if (!cameraOwnsMouse)
        {
            input.LeftPressed = mouse.IsButtonPressed(Shell.MouseButton.Left);
            input.LeftDown = mouse.IsButtonDown(Shell.MouseButton.Left);
        }

        // A release always reaches the tool, so a gesture can finish when a modifier goes down mid
        // drag.
        input.LeftReleased = mouse.IsButtonReleased(Shell.MouseButton.Left)
            || !mouse.IsButtonDown(Shell.MouseButton.Left);
        if (keyboard != null)
        {
            input.Ctrl = keyboard.IsKeyDown(Shell.KeyCode.LeftCtrl)
                || keyboard.IsKeyDown(Shell.KeyCode.RightCtrl);
        }

        // With the pointer, focused or not (a brush's Shift + wheel).
        input.Shift = m_viewport.ShiftHeld;
        input.WheelDelta = mouse.ScrollY;

        // The tools' keys (the select tool's W/E/R/X) belong to the camera while it owns the input.
        input.Keyboard = cameraOwnsMouse ? null : keyboard;
        _ = m_viewportTools.Update(input);
    }

    /// Writes `source` (the page's scene, or the one Simulate started from) to `instance`, as a
    /// scene or a prefab.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene's save writes its components by reflection. The editor is not trimmed.")]
    private Result SaveSceneFrom(Diligent.Scenes.Scene source, Instance instance)
    {
        bool isPrefab = AssetTypeNames.Matches(instance.TypeName, "PrefabDocument");
        if (isPrefab)
        {
            string refused = PrefabFlows.SaveRefusal(source, InstanceId);
            if (refused.Length > 0)
            {
                m_context.Notify(NoticeKind.Warning, refused);
                return Result.Fail(ErrorCode.InvalidArgument);
            }
        }

        // What the animation and sequence panels posed is not the scene's: saved as it is, posed
        // again after.
        bool posed = ReferenceEquals(source, m_scene);
        if (posed)
        {
            StopPreviews();
        }

        Result saved = isPrefab
            ? SceneStorage.SavePrefab(source, instance)
            : SceneStorage.SaveScene(source, instance);
        if (posed)
        {
            Repose();
        }

        return saved;
    }

    // What the panels posed is not the scene's: put back (a save, a simulation), posed again after.
    private void StopPreviews()
    {
        m_animation?.StopPreview();
        m_sequence?.StopPreview();
    }

    private void Repose()
    {
        m_animation?.Repose();
        if ((m_sequence != null) && m_sequenceShown)
        {
            m_sequence.Repose();
        }
    }

    // A pane under the viewport shown or hidden, the viewport keeping two thirds and the panes
    // shown sharing the rest.
    private void ShowPaneUnderViewport(Node pane, bool shown)
    {
        Splitter? center = Find<Splitter>("scene-center");
        if (center == null)
        {
            return;
        }

        if (shown)
        {
            _ = center.AddChild(pane);
        }
        else
        {
            center.RemoveChild(pane);
        }

        int panes = (m_animationShown ? 1 : 0) + (m_sequenceShown ? 1 : 0);
        if (panes == 0)
        {
            return;
        }

        List<float> weights = [0.68f];
        for (int i = 0; i < panes; i++)
        {
            weights.Add(0.32f / panes);
        }

        center.SetWeights([.. weights]);
    }

    // The page's prompt for the panel's unsaved clip: Save, Discard (as saved) or Cancel; `proceed`
    // runs after Save or Discard.
    private void AskAboutClip(System.Action proceed)
    {
        if ((m_animation == null) || !m_animation.Document.IsDirty)
        {
            proceed();
            return;
        }

        Node? root = m_content.RootNode;
        if (root == null)
        {
            // Nothing to ask over: the clip stays.
            return;
        }

        MessageBox question = NewQuestion();
        question.Configure("Unsaved clip",
            $"The clip '{m_animation.Document.Name}' has unsaved changes.",
            MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Discard", "discard", DialogRole.Destructive);
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Save", "save", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            string answer = question.ResultName;
            if ((answer == "save") && !m_animation.Save().IsOk)
            {
                // It said why.
                return;
            }

            if ((answer == "save") || (answer == "discard"))
            {
                proceed();
            }
        });

        question.OpenModal(root);
    }

    // The page's prompt for the panel's unsaved sequence: Save, Discard (as saved) or Cancel;
    // `proceed` runs after Save or Discard.
    private void AskAboutSequence(System.Action proceed)
    {
        if ((m_sequence == null) || !m_sequence.Document.IsDirty)
        {
            proceed();
            return;
        }

        Node? root = m_content.RootNode;
        if (root == null)
        {
            // Nothing to ask over: the sequence stays.
            return;
        }

        MessageBox question = NewQuestion();
        question.Configure("Unsaved sequence",
            $"The sequence '{m_sequence.Document.Name}' has unsaved changes.",
            MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Discard", "discard", DialogRole.Destructive);
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Save", "save", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            string answer = question.ResultName;
            if ((answer == "save") && !m_sequence.Save().IsOk)
            {
                // It said why.
                return;
            }

            if ((answer == "save") || (answer == "discard"))
            {
                proceed();
            }
        });

        question.OpenModal(root);
    }

    /// Asks `text` under `title`; `yes` runs when the user takes `verb`.
    private void Confirm(string title, string text, string verb, System.Action yes)
    {
        Node? root = m_content.RootNode;
        if (root == null)
        {
            return;
        }

        MessageBox question = NewQuestion();
        question.Configure(title, text, MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton(verb, "yes", DialogRole.Destructive);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            if (question.ResultName == "yes")
            {
                yes();
            }
        });

        question.OpenModal(root);
    }

    // The question a new one replaces closed; the new one is m_confirm.
    private MessageBox NewQuestion()
    {
        if ((m_confirm != null) && m_confirm.IsOpen)
        {
            m_confirm.Close();
        }

        m_confirm = new MessageBox();
        return m_confirm;
    }

    /// Runs `work` after the event that asked for it: on the GUI's mutation queue, or now with no
    /// GUI around the page.
    private void Later(System.Action work)
    {
        MutationQueue? queue = m_content.MutationQueue;
        if (queue != null)
        {
            queue.Enqueue(work);
            return;
        }

        work();
    }

    /// The whole pref (overlays, camera, selection, panes), so saving one never brings back
    /// another's default.
    private void SaveViewState()
    {
        ScenePaneWeights? panes = null;
        Splitter? body = Find<Splitter>("scene-body");
        if (body != null)
        {
            List<float> weights = [];
            body.GetWeights(weights);
            if (weights.Count == 3)
            {
                panes = new ScenePaneWeights(weights[0], weights[1], weights[2]);
            }
        }

        Guid[] selection = (m_editContext != null)
            ? [.. m_editContext.EntitySelection.Items]
            : [];
        if (SceneViewState.Save(m_context.ProjectEditorSettings, InstanceId,
            m_overlays.Settings, m_viewport.Camera, panes, selection, m_tools?.Place))
        {
            m_context.RequestProjectEditorSettingsSave();

            // The scene's thumbnail is taken from this view: the next one asked for takes the new
            // one.
            m_context.Thumbnails?.Invalidate(InstanceId);
        }
    }

    /// The panes, the camera and the selection as this scene was left; with no camera saved, the
    /// scene is shown whole once its content has loaded (OnUpdate).
    private void RestoreViewState()
    {
        SceneViewPref? pref = SceneViewPrefs.Find(m_context.ProjectEditorSettings, InstanceId);
        if ((pref != null) && pref.HasSplits)
        {
            Splitter? body = Find<Splitter>("scene-body");
            if (body != null)
            {
                ScenePaneWeights panes = SceneViewState.WeightsFromSplits(
                    pref.Splits.Hierarchy, pref.Splits.Inspector);
                body.SetWeights([panes.Hierarchy, panes.Viewport, panes.Inspector]);
            }
        }

        if ((pref != null) && (m_tools != null))
        {
            m_tools.SetPlace(pref.HasToolPanelPlace ? pref.ToolPanelPlace : null);
        }

        if (!SceneViewState.RestoreCamera(pref, m_viewport.Camera))
        {
            // Never saved by a page: shown whole once its content has loaded (OnUpdate).
            EditorCamera camera = m_viewport.Camera;
            m_frameWholePending = true;
            m_openedEye = camera.Position;
            m_openedYaw = camera.Yaw;
            m_openedPitch = camera.Pitch;
            return;
        }

        if ((m_editContext != null) && (m_scene != null))
        {
            List<Guid> live = [];
            SceneViewState.LiveSelection(pref, m_scene, live);
            if (live.Count > 0)
            {
                m_editContext.EntitySelection.Set([.. live]);
            }
        }
    }

    /// The page's widget with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node
    {
        List<Node> pending = [m_content];
        while (pending.Count > 0)
        {
            Node node = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            if ((node is UIWidget widget) && (widget.Id == id))
            {
                return node as T;
            }

            for (int i = 0; i < node.ChildCount; i++)
            {
                pending.Add(node.GetChildAt(i)!);
            }
        }

        return null;
    }
}
