using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Editor.ViewportTools;
using Diligent.GUI;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Scene.Tests;

/// The scene editor's actions over a headless scene page beside a page that is not one: every
/// action disabled off a scene page; simulate start, pause and stop with their enabled and checked
/// states; the markers toggle; the gizmo toggles disabled without a gizmo and while the camera
/// flies; the entity actions over the selection's primary (create, create child, duplicate, delete,
/// copy and paste through the editor's clipboard), locked while simulating; the prefab flows and
/// the instance actions reaching the page; the hierarchy's menu items from the same declarations.
public class SceneActionsTests
{
    [Fact]
    public void DisabledOffAScenePageAndSimulateMarkersAndGizmoOverThePagesState()
    {
        EditorContext context = new EditorContext();
        SceneActions.Register(context);

        EditorActionRegistry actions = context.Actions;
        Assert.Equal("Scene/Simulate/Start", actions.Find(SceneActionIds.SimulateStart)!.MenuPath);
        Assert.Equal("Simulate", actions.Find(SceneActionIds.SimulateStart)!.Label);
        Assert.Equal(EditorActionKind.Toggle,
            actions.Find(SceneActionIds.GizmoTranslate)!.Kind);
        Assert.Equal("w", actions.Shortcut(SceneActionIds.GizmoTranslate).Keys());
        Assert.Equal("delete", actions.Shortcut(SceneActionIds.EntityDelete).Keys());
        Assert.Equal("e", actions.Shortcut(SceneActionIds.GizmoRotate).Keys());
        Assert.Equal("r", actions.Shortcut(SceneActionIds.GizmoScale).Keys());
        Assert.Equal("ctrl-d", actions.Shortcut(SceneActionIds.EntityDuplicate).Keys());

        EditorPage plain = context.AdoptPage(new PlainPage())!;
        HeadlessScenePage page = (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage())!;

        // Off a scene page, or with no subject, every scene action is disabled.
        foreach (EditorActionDeclaration action in actions.Actions)
        {
            Assert.False(actions.IsEnabled(action.Id, plain), action.Id);
            Assert.False(actions.IsEnabled(action.Id, null), action.Id);
        }

        // Simulate: start enables pause and stop; pause is a toggle over the page's pause state.
        Assert.True(actions.IsEnabled(SceneActionIds.SimulateStart, page));
        Assert.False(actions.IsEnabled(SceneActionIds.SimulatePause, page));
        Assert.False(actions.IsEnabled(SceneActionIds.SimulateStop, page));
        Assert.True(actions.Execute(SceneActionIds.SimulateStart, page).IsOk);
        Assert.True(page.Simulating);
        Assert.False(actions.IsEnabled(SceneActionIds.SimulateStart, page));
        Assert.True(actions.IsEnabled(SceneActionIds.SimulatePause, page));
        Assert.False(actions.IsChecked(SceneActionIds.SimulatePause, page));
        Assert.True(actions.Execute(SceneActionIds.SimulatePause, page).IsOk);
        Assert.True(page.Paused);
        Assert.True(actions.IsChecked(SceneActionIds.SimulatePause, page));
        Assert.True(actions.Execute(SceneActionIds.SimulatePause, page).IsOk);
        Assert.False(page.Paused);
        Assert.True(actions.Execute(SceneActionIds.SimulateStop, page).IsOk);
        Assert.False(page.Simulating);

        Result stopped = actions.Execute(SceneActionIds.SimulateStop, page);
        Assert.True(stopped.IsError);
        Assert.Equal(ErrorCode.NotSupported, stopped.Error);

        // Markers: a toggle over the page's flag, off to start.
        Assert.False(actions.IsChecked(SceneActionIds.Markers, page));
        Assert.True(actions.Execute(SceneActionIds.Markers, page).IsOk);
        Assert.True(page.Markers);
        Assert.True(actions.IsChecked(SceneActionIds.Markers, page));

        // The animation panel: a toggle over the page's bottom panel, off to start.
        Assert.False(actions.IsChecked(SceneActionIds.AnimationPanel, page));
        Assert.True(actions.Execute(SceneActionIds.AnimationPanel, page).IsOk);
        Assert.True(page.Animation);
        Assert.True(actions.IsChecked(SceneActionIds.AnimationPanel, page));
        Assert.True(actions.Execute(SceneActionIds.AnimationPanel, page).IsOk);
        Assert.False(page.Animation);

        // Gizmo: disabled without a gizmo (a headless page); with one, the mode toggles are
        // exclusive and the space toggle flips.
        Assert.False(actions.IsEnabled(SceneActionIds.GizmoTranslate, page));
        Assert.False(actions.IsEnabled(SceneActionIds.GizmoWorldSpace, page));

        GizmoController gizmos = new GizmoController(page.EditContext);
        page.GizmosSeen = gizmos;
        Assert.True(actions.IsEnabled(SceneActionIds.GizmoTranslate, page));
        Assert.True(actions.Execute(SceneActionIds.GizmoRotate, page).IsOk);
        Assert.Equal(GizmoMode.Rotate, gizmos.Mode);
        Assert.True(actions.IsChecked(SceneActionIds.GizmoRotate, page));
        Assert.False(actions.IsChecked(SceneActionIds.GizmoTranslate, page));

        bool worldBefore = gizmos.Space == GizmoSpace.World;
        Assert.Equal(worldBefore, actions.IsChecked(SceneActionIds.GizmoWorldSpace, page));
        Assert.True(actions.Execute(SceneActionIds.GizmoWorldSpace, page).IsOk);
        Assert.NotEqual(worldBefore, actions.IsChecked(SceneActionIds.GizmoWorldSpace, page));

        // Vertex snap: a toggle over the gizmo's mode, off to start.
        Assert.Equal("Scene/Gizmo/Vertex Snap",
            actions.Find(SceneActionIds.GizmoVertexSnap)!.MenuPath);
        Assert.False(actions.IsChecked(SceneActionIds.GizmoVertexSnap, page));
        Assert.True(actions.Execute(SceneActionIds.GizmoVertexSnap, page).IsOk);
        Assert.True(gizmos.VertexSnapMode);
        Assert.True(actions.IsChecked(SceneActionIds.GizmoVertexSnap, page));
        Assert.True(actions.Execute(SceneActionIds.GizmoVertexSnap, page).IsOk);
        Assert.False(gizmos.VertexSnapMode);

        // While the camera flies, W is the camera's: the mode chords refuse and the mode stays.
        page.Flying = true;
        Assert.False(actions.IsEnabled(SceneActionIds.GizmoTranslate, page));

        Result refused = actions.Execute(SceneActionIds.GizmoTranslate, page);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.NotSupported, refused.Error);
        Assert.Equal(GizmoMode.Rotate, gizmos.Mode);
        page.Flying = false;
        Assert.True(actions.Execute(SceneActionIds.GizmoTranslate, page).IsOk);
        Assert.Equal(GizmoMode.Translate, gizmos.Mode);
        page.GizmosSeen = null;
    }

    /// F frames the selection, eased, on a page with a viewport, and not while the camera flies
    /// (its keys are its own then).
    [Fact]
    public void FFramesTheSelectionEasedOnAPageWithAViewport()
    {
        EditorContext context = new EditorContext();
        SceneActions.Register(context);

        EditorActionRegistry actions = context.Actions;
        Assert.Equal("Scene/Frame Selection", actions.Find(SceneActionIds.FrameSelection)!.MenuPath);
        Assert.Equal("f", actions.Shortcut(SceneActionIds.FrameSelection).Keys());

        HeadlessScenePage page = (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage())!;

        // No viewport, or nothing selected: nothing to frame.
        Assert.False(actions.IsEnabled(SceneActionIds.FrameSelection, page));
        page.HasViewport = true;
        Assert.False(actions.IsEnabled(SceneActionIds.FrameSelection, page));

        Guid a = Guid.NewGuid();
        Guid b = Guid.NewGuid();
        page.EditContext.EntitySelection.Set(a);
        page.EditContext.EntitySelection.Add(b);
        Assert.True(actions.IsEnabled(SceneActionIds.FrameSelection, page));

        page.Flying = true;
        Assert.False(actions.IsEnabled(SceneActionIds.FrameSelection, page));
        page.Flying = false;

        Assert.True(actions.Execute(SceneActionIds.FrameSelection, page).IsOk);
        Assert.Equal(2, page.Framed.Count);
        Assert.Equal(a, page.Framed[0]);
        Assert.Equal(b, page.Framed[1]);
        Assert.True(page.FramedEased);
    }

    /// Numpad 5 or O switches the viewport between perspective and orthographic, keeping what is in
    /// view, on a page with a viewport and not while the camera flies.
    [Fact]
    public void Numpad5OrOSwitchesTheViewportBetweenPerspectiveAndOrthographic()
    {
        EditorContext context = new EditorContext();
        SceneActions.Register(context);

        EditorActionRegistry actions = context.Actions;
        Assert.Equal("Scene/Orthographic", actions.Find(SceneActionIds.Orthographic)!.MenuPath);
        Assert.Equal("numpad5", actions.Shortcut(SceneActionIds.Orthographic).Keys());
        Assert.Equal("o", actions.AlternateShortcut(SceneActionIds.Orthographic).Keys());

        HeadlessScenePage page = (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage())!;
        Assert.False(actions.IsEnabled(SceneActionIds.Orthographic, page), "no viewport");
        page.HasViewport = true;
        Assert.True(actions.IsEnabled(SceneActionIds.Orthographic, page));
        Assert.False(actions.IsChecked(SceneActionIds.Orthographic, page));

        EditorCamera camera = page.ViewportCamera!;
        Float3 eye = camera.Position;
        Assert.True(actions.Execute(SceneActionIds.Orthographic, page).IsOk);
        Assert.True(camera.Orthographic);
        Assert.True(actions.IsChecked(SceneActionIds.Orthographic, page));
        Assert.Equal(eye, camera.Position);
        Assert.True(actions.Execute(SceneActionIds.Orthographic, page).IsOk);
        Assert.False(camera.Orthographic);

        // While the camera flies, its keys are its own.
        page.Flying = true;
        Assert.False(actions.IsEnabled(SceneActionIds.Orthographic, page));
    }

    [Fact]
    public void TheEntityActionsActOnThePrimaryLockWhileSimulatingAndReachThePrefabFlows()
    {
        EditorContext context = new EditorContext();
        SceneActions.Register(context);

        EditorActionRegistry actions = context.Actions;
        HeadlessScenePage page = (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage())!;
        SceneEditContext edit = page.EditContext;

        // No selection: create at the root is the one entity action on; the rest need a primary.
        Assert.True(actions.IsEnabled(SceneActionIds.EntityCreate, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntityCreateChild, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntityDuplicate, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntityDelete, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntityCopy, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntityCreatePrefab, page));
        Assert.True(actions.IsEnabled(SceneActionIds.EntitySpawnPrefab, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntitySpawnPrefabAsChild, page));
        Assert.False(actions.IsEnabled(SceneActionIds.PrefabApply, page));
        Assert.True(actions.Execute(SceneActionIds.EntityCreate, page).IsOk);
        Assert.Equal(1u, edit.Scene.EntityCount);

        // CreateEntity selects what it made: the primary is the new root.
        Assert.False(edit.EntitySelection.IsEmpty);
        Guid root = edit.EntitySelection.Primary;
        Assert.True(actions.IsEnabled(SceneActionIds.EntityCreateChild, page));
        Assert.True(actions.Execute(SceneActionIds.EntityCreateChild, page).IsOk);
        Assert.Equal(2u, edit.Scene.EntityCount);

        Guid child = edit.EntitySelection.Primary;
        Assert.Equal(edit.Resolve(root), edit.Scene.GetParent(edit.Resolve(child)));

        // Duplicate the root's subtree beside it.
        edit.EntitySelection.Set(root);
        Assert.True(actions.Execute(SceneActionIds.EntityDuplicate, page).IsOk);
        Assert.Equal(4u, edit.Scene.EntityCount);

        // Copy and paste ride the editor's clipboard: paste at the root and as a child.
        Assert.False(actions.IsEnabled(SceneActionIds.EntityPaste, page));
        edit.EntitySelection.Set(child);
        Assert.True(actions.Execute(SceneActionIds.EntityCopy, page).IsOk);
        Assert.False(context.ClipboardData("entities").IsEmpty);
        Assert.True(actions.IsEnabled(SceneActionIds.EntityPaste, page));
        Assert.True(actions.Execute(SceneActionIds.EntityPaste, page).IsOk);
        Assert.Equal(5u, edit.Scene.EntityCount);
        edit.EntitySelection.Set(root);
        Assert.True(actions.Execute(SceneActionIds.EntityPasteAsChild, page).IsOk);
        Assert.Equal(6u, edit.Scene.EntityCount);

        // The prefab flows reach the page with the primary (or its parent role). A paste selects
        // what it pasted, so the root is selected again first.
        edit.EntitySelection.Set(root);
        Assert.True(actions.Execute(SceneActionIds.EntityCreatePrefab, page).IsOk);
        Assert.Equal(root, page.PrefabFrom);
        Assert.True(actions.Execute(SceneActionIds.EntitySpawnPrefabAsChild, page).IsOk);
        Assert.Equal(root, page.SpawnParent);
        Assert.True(actions.Execute(SceneActionIds.EntitySpawnPrefab, page).IsOk);
        Assert.Equal(Guid.Empty, page.SpawnParent);
        Assert.Equal(2, page.Spawns);

        // A plain entity is no prefab instance member: the instance actions stay off.
        Assert.False(actions.IsEnabled(SceneActionIds.PrefabApply, page));
        Assert.False(actions.IsEnabled(SceneActionIds.PrefabRevert, page));

        // Delete removes the primary's subtree: the root and its two children go.
        edit.EntitySelection.Set(root);
        Assert.True(actions.Execute(SceneActionIds.EntityDelete, page).IsOk);
        Assert.Equal(3u, edit.Scene.EntityCount);

        // Simulating locks every edit: the entity actions are off, the simulate ones on.
        Assert.True(actions.Execute(SceneActionIds.SimulateStart, page).IsOk);
        Assert.False(actions.IsEnabled(SceneActionIds.EntityCreate, page));
        Assert.False(actions.IsEnabled(SceneActionIds.EntitySpawnPrefab, page));
        Assert.True(actions.IsEnabled(SceneActionIds.SimulateStop, page));

        Result locked = actions.Execute(SceneActionIds.EntityCreate, page);
        Assert.True(locked.IsError);
        Assert.Equal(ErrorCode.NotSupported, locked.Error);
        Assert.True(actions.Execute(SceneActionIds.SimulateStop, page).IsOk);
        Assert.True(actions.IsEnabled(SceneActionIds.EntityCreate, page));

        // The hierarchy builds its menu items from the same declarations over the page.
        Menu menu = new Menu();
        Assert.Equal(2, actions.AppendActionItems(menu, page, SceneActionIds.EntityCreate,
            SceneActionIds.EntityDelete, "nobody.home"));

        List<MenuItem> items = [];
        ItemsOf(menu, items);
        Assert.Equal(2, items.Count);
        Assert.Equal("Create Entity", items[0].Text);
        Assert.True(items[0].Enabled);
        Assert.Equal("Delete", items[1].Text);
        Assert.False(items[1].Enabled, "nothing selected after the delete");

        uint before = edit.Scene.EntityCount;
        _ = items[0].HandleActivate();
        Assert.Equal(before + 1, edit.Scene.EntityCount);
    }

    /// Set as Project Thumbnail asks the page for its clean thumbnail capture (the scene without
    /// the editor's overlays), and needs a project for the launcher to show it in.
    [Fact]
    public void SetAsProjectThumbnailAsksThePageForItsCleanCapture()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory,
            "scratch_scene_actions_thumbnail_project");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            SceneActions.Register(context);

            EditorActionRegistry actions = context.Actions;
            Assert.NotNull(actions.Find(SceneActionIds.SetProjectThumbnail));
            Assert.True(actions.Find(SceneActionIds.SetProjectThumbnail)!.ReadOnly);

            HeadlessScenePage page =
                (HeadlessScenePage)context.AdoptPage(new HeadlessScenePage())!;
            page.HasViewport = true;

            // No project: no launcher to show the picture.
            Assert.False(actions.IsEnabled(SceneActionIds.SetProjectThumbnail, page));

            // With one, the page takes the capture, not a plain viewport capture of what the
            // viewport shows.
            context.SetProject(project);
            Assert.True(actions.IsEnabled(SceneActionIds.SetProjectThumbnail, page));
            Assert.True(actions.Execute(SceneActionIds.SetProjectThumbnail, page).IsOk);
            Assert.Equal(1, page.ThumbnailRequests);
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A menu's items, in order (the rows AppendActionItems added).
    private static void ItemsOf(Node node, List<MenuItem> outItems)
    {
        if (node is MenuItem item)
        {
            outItems.Add(item);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            ItemsOf(node.GetChildAt(i)!, outItems);
        }
    }

    private sealed class PlainPage : EditorPage
    {
        public override string Title => "plain";

        public override Result Save() => Result.Ok;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
        Justification = "A test page's scene lives as long as the page; the suite drops both.")]
    private sealed class HeadlessScenePage : EditorPage, ISceneEditorPage
    {
        private readonly Diligent.Scenes.Scene m_scene = new Diligent.Scenes.Scene("headless");
        private readonly SceneEditContext m_edit;
        private readonly EditorCamera m_camera = new EditorCamera();
        private readonly ViewportCapture m_capture = new ViewportCapture();

        public bool Simulating;
        public bool Paused;

        /// A scene page's default.
        public bool Markers;

        public bool Flying;

        /// BORROWED; null is a page without a viewport.
        public GizmoController? GizmosSeen;

        public Guid PrefabFrom = Guid.Empty;
        public Guid SpawnParent = Guid.Empty;
        public int Spawns;
        public Guid Applied = Guid.Empty;
        public Guid Reverted = Guid.Empty;

        /// A viewport is pretended when HasViewport; FrameEntities records what it was asked.
        public bool HasViewport;

        public List<Guid> Framed { get; } = [];

        public bool FramedEased;

        /// The project thumbnails asked for: a viewport takes them, none refuses.
        public int ThumbnailRequests;

        public bool Animation;
        public bool Sequence;

        internal HeadlessScenePage() => m_edit = new SceneEditContext(m_scene, Commands);

        public override string Title => "Bistro";

        public SceneEditContext EditContext => m_edit;

        public bool IsSimulating => Simulating;

        public bool IsPaused => Paused;

        public ViewportToolManager? ViewportTools => null;

        public GizmoController? Gizmos => GizmosSeen;

        public bool CameraOwnsInput => Flying;

        public EditorCamera? ViewportCamera => HasViewport ? m_camera : null;

        public ViewportCapture LastViewportCapture => m_capture;

        public double ScriptedInputTime => -1.0;

        public Float2 ViewportPixels => Float2.Zero;

        public bool MarkersShown => Markers;

        public bool AnimationPanelShown => Animation;

        public bool SequencePanelShown => Sequence;

        public override Result Save() => Result.Ok;

        public void StartSimulation()
        {
            Simulating = true;
            Commands.IsLocked = true;
        }

        public void StopSimulation()
        {
            Simulating = false;
            Paused = false;
            Commands.IsLocked = false;
        }

        public void PauseSimulation(bool paused) => Paused = paused;

        public bool FrameEntities(ReadOnlySpan<Guid> entities, bool ease)
        {
            Framed.Clear();
            foreach (Guid id in entities)
            {
                Framed.Add(id);
            }

            FramedEased = ease;
            return !entities.IsEmpty;
        }

        public Result RequestViewportCapture(string path) =>
            Result.Fail(ErrorCode.NotSupported);

        public Result RequestProjectThumbnail()
        {
            if (!HasViewport)
            {
                return Result.Fail(ErrorCode.NotSupported);
            }

            ThumbnailRequests++;
            return Result.Ok;
        }

        /// THE BEEF DELETED the source it refused; a C# source is collected, so refusing it is
        /// all this does.
        public bool BeginScriptedInput(Diligent.Input.ScriptedInputSource source) => false;

        public void EndScriptedInput()
        {
        }

        public void SetMarkersShown(bool shown) => Markers = shown;

        public void SetAnimationPanelShown(bool shown) => Animation = shown;

        public void SetSequencePanelShown(bool shown) => Sequence = shown;

        public void EditSequence(Guid sequence, Guid owner)
        {
        }

        public bool PreviewSequence(Guid sequence, ReadOnlySpan<string> parts,
            ReadOnlySpan<Guid> entities, float time, System.Text.StringBuilder outError) => true;

        public void EditAnimationClip(Guid clip, Guid entity)
        {
        }

        public void CreatePrefabFromEntity(Guid entity) => PrefabFrom = entity;

        public void PickAndSpawnPrefab(Guid parent)
        {
            SpawnParent = parent;
            Spawns++;
        }

        public void ApplyInstanceToPrefab(Guid root) => Applied = root;

        public void RevertInstance(Guid root) => Reverted = root;
    }
}
