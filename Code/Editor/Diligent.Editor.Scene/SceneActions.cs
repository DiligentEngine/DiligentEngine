using System;
using System.Collections.Generic;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// The ids, in one place: the toolbar and the hierarchy name what they show by these.
public static class SceneActionIds
{
    public const string SimulateStart = "scene.simulate.start";
    public const string SimulatePause = "scene.simulate.pause";
    public const string SimulateStop = "scene.simulate.stop";
    public const string GizmoSelect = "scene.gizmo.select";
    public const string GizmoTranslate = "scene.gizmo.translate";
    public const string GizmoRotate = "scene.gizmo.rotate";
    public const string GizmoScale = "scene.gizmo.scale";
    public const string GizmoWorldSpace = "scene.gizmo.worldSpace";
    public const string GizmoVertexSnap = "scene.gizmo.vertexSnap";
    public const string GizmoSnap = "scene.gizmo.snap";
    public const string Markers = "scene.view.markers";
    public const string FrameSelection = "scene.view.frameSelection";
    public const string Orthographic = "scene.view.orthographic";
    public const string AnimationPanel = "scene.view.animationPanel";
    public const string SequencePanel = "scene.view.sequencePanel";
    public const string SetProjectThumbnail = "scene.view.setProjectThumbnail";
    public const string EntityCreate = "scene.entity.create";
    public const string EntityCreateChild = "scene.entity.createChild";
    public const string EntityDuplicate = "scene.entity.duplicate";
    public const string EntityDelete = "scene.entity.delete";
    public const string EntityCopy = "scene.entity.copy";
    public const string EntityPaste = "scene.entity.paste";
    public const string EntityPasteAsChild = "scene.entity.pasteAsChild";
    public const string EntityCreatePrefab = "scene.entity.createPrefab";
    public const string EntitySpawnPrefab = "scene.entity.spawnPrefab";
    public const string EntitySpawnPrefabAsChild = "scene.entity.spawnPrefabAsChild";
    public const string PrefabApply = "scene.prefab.apply";
    public const string PrefabRevert = "scene.prefab.revert";
}

/// The scene editor's actions, declared once (Register, from SceneEditor.Register) and served
/// everywhere from the registry: the Scene menu and the chords come from these declarations, the
/// scene page's toolbar and the hierarchy's context menus execute through them, and the MCP action
/// bridge reads them. Every action binds through the interface the subject page publishes (`page as
/// ISceneEditorPage`): disabled on any other page, acting on THAT page's simulation, gizmo, markers
/// or entity selection. The entity actions act on the selection's primary, what the hierarchy's
/// right-click selected, what the viewport picked, so they are nullary like every action.
public static class SceneActions
{
    /// Declares the scene editor's actions on the context's registry. `context` is captured for the
    /// cross-page entity clipboard.
    public static void Register(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorActionRegistry actions = context.Actions;

        // ---- Simulate: snapshot, run, restore ----
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.SimulateStart, "Simulate",
            "Run the scene here from a snapshot, the edits locked meanwhile (Stop restores it; "
            + "Play is the Game tab's)", "Scene/Simulate/Start", 100)
        {
            Enabled = static page => (page is ISceneEditorPage scene) && !scene.IsSimulating,
            Execute = static page => ((ISceneEditorPage)page!).StartSimulation(),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.SimulatePause, "Pause",
            "Hold the running Simulate; again resumes it", "Scene/Simulate/Pause", 101)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => (page is ISceneEditorPage scene) && scene.IsSimulating,
            Checked = static page => (page is ISceneEditorPage scene) && scene.IsPaused,
            Execute = static page =>
            {
                ISceneEditorPage scene = (ISceneEditorPage)page!;
                scene.PauseSimulation(!scene.IsPaused);
            },
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.SimulateStop, "Stop",
            "Stop the Simulate and restore the snapshot", "Scene/Simulate/Stop", 102)
        {
            Enabled = static page => (page is ISceneEditorPage scene) && scene.IsSimulating,
            Execute = static page => ((ISceneEditorPage)page!).StopSimulation(),
        });

        // ---- Gizmo: Select and the transform modes as one choice, the space as a toggle ----

        // No handles: a click picks, a drag boxes, and nothing moves by accident.
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.GizmoSelect, "Select",
            "Pick and box select with no handles (W, E or R brings them back)",
            "Scene/Gizmo/Select", 99)
        {
            Kind = EditorActionKind.Toggle,
            Shortcut = EditorShortcut.Of("q"),
            Enabled = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && !scene.CameraOwnsInput,
            Checked = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && !scene.Gizmos.HandlesShown,
            Execute = static page => ((ISceneEditorPage)page!).Gizmos!.SetHandlesShown(false),
        });

        GizmoModeAction(actions, SceneActionIds.GizmoTranslate, "Translate",
            "Move the selection with the gizmo", "Scene/Gizmo/Translate", 100, GizmoMode.Translate,
            "w");
        GizmoModeAction(actions, SceneActionIds.GizmoRotate, "Rotate",
            "Rotate the selection with the gizmo", "Scene/Gizmo/Rotate", 101, GizmoMode.Rotate,
            "e");
        GizmoModeAction(actions, SceneActionIds.GizmoScale, "Scale",
            "Scale the selection with the gizmo", "Scene/Gizmo/Scale", 102, GizmoMode.Scale, "r");

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.GizmoWorldSpace,
            "World Space",
            "The gizmo's axes in world space (off: the selection's local space; X over the view)",
            "Scene/Gizmo/World Space", 200)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null),
            Checked = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && (scene.Gizmos.Space == GizmoSpace.World),
            Execute = static page =>
            {
                GizmoController gizmos = ((ISceneEditorPage)page!).Gizmos!;
                gizmos.SetSpace((gizmos.Space == GizmoSpace.World)
                    ? GizmoSpace.Local
                    : GizmoSpace.World);
            },
        });

        // Every move drag snaps the pivot onto the vertex under the cursor while on; holding V does
        // it for one drag.
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.GizmoVertexSnap,
            "Vertex Snap",
            "Moving with the gizmo puts the selection's pivot on the vertex under the cursor "
            + "(hold V for one drag)", "Scene/Gizmo/Vertex Snap", 201)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null),
            Checked = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && scene.Gizmos.VertexSnapMode,
            Execute = static page =>
            {
                GizmoController gizmos = ((ISceneEditorPage)page!).Gizmos!;
                gizmos.VertexSnapMode = !gizmos.VertexSnapMode;
            },
        });

        // Every drag snaps to the increments while on; Ctrl does it for one drag.
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.GizmoSnap, "Snap",
            "Every gizmo drag snaps to the increments (hold Ctrl for one drag)",
            "Scene/Gizmo/Snap", 202)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null),
            Checked = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && scene.Gizmos.SnapMode,
            Execute = static page =>
            {
                GizmoController gizmos = ((ISceneEditorPage)page!).Gizmos!;
                gizmos.SnapMode = !gizmos.SnapMode;
            },
        });

        // ---- View ----
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.FrameSelection,
            "Frame Selection",
            "Move the viewport camera so the selected entities fill the view, orbiting about them",
            "Scene/Frame Selection", 290)
        {
            Shortcut = EditorShortcut.Of("f"),

            // The camera is the page's view, not the scene.
            ReadOnly = true,
            Enabled = static page => (page is ISceneEditorPage scene)
                && (scene.ViewportCamera != null) && !scene.EditContext.EntitySelection.IsEmpty
                && !scene.CameraOwnsInput,
            Execute = static page =>
            {
                ISceneEditorPage scene = (ISceneEditorPage)page!;
                _ = scene.FrameEntities([.. scene.EditContext.EntitySelection.Items], true);
            },
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.Orthographic,
            "Orthographic",
            "Draw the viewport without perspective, every view ray parallel: what is in view stays",
            "Scene/Orthographic", 291)
        {
            Kind = EditorActionKind.Toggle,
            Shortcut = EditorShortcut.Of("numpad5"),
            AlternateShortcut = EditorShortcut.Of("o"),

            // The camera is the page's view, not the scene.
            ReadOnly = true,
            Enabled = static page => (page is ISceneEditorPage scene)
                && (scene.ViewportCamera != null) && !scene.CameraOwnsInput,
            Checked = static page => (page is ISceneEditorPage scene)
                && (scene.ViewportCamera != null) && scene.ViewportCamera.Orthographic,
            Execute = static page =>
            {
                EditorCamera camera = ((ISceneEditorPage)page!).ViewportCamera!;
                camera.SetOrthographic(!camera.Orthographic);
            },
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.Markers, "Entity Markers",
            "Show every entity's marker in the viewport, not only the selected ones",
            "Scene/Entity Markers", 300)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => page is ISceneEditorPage,
            Checked = static page => (page is ISceneEditorPage scene) && scene.MarkersShown,
            Execute = static page =>
            {
                ISceneEditorPage scene = (ISceneEditorPage)page!;
                scene.SetMarkersShown(!scene.MarkersShown);
            },
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.AnimationPanel, "Animation",
            "Show the property animation panel under the viewport", "Scene/Animation Panel", 301)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => page is ISceneEditorPage,
            Checked = static page => (page is ISceneEditorPage scene) && scene.AnimationPanelShown,
            Execute = static page =>
            {
                ISceneEditorPage scene = (ISceneEditorPage)page!;
                scene.SetAnimationPanelShown(!scene.AnimationPanelShown);
            },
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.SequencePanel, "Sequence",
            "Show the sequence panel under the viewport: cutscene timelines", "Scene/Sequence Panel",
            302)
        {
            Kind = EditorActionKind.Toggle,
            Enabled = static page => page is ISceneEditorPage,
            Checked = static page => (page is ISceneEditorPage scene) && scene.SequencePanelShown,
            Execute = static page =>
            {
                ISceneEditorPage scene = (ISceneEditorPage)page!;
                scene.SetSequencePanelShown(!scene.SequencePanelShown);
            },
        });

        // The launcher's picture of the project: this view, now (it is otherwise taken when the
        // default scene opens without one and when it is saved).
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.SetProjectThumbnail,
            "Set as Project Thumbnail",
            "Use this view as the picture the project launcher shows the project by",
            "Scene/Set as Project Thumbnail", 295)
        {
            // A picture of the scene, not an edit of it.
            ReadOnly = true,
            Enabled = page => (page is ISceneEditorPage) && (context.Project != null),
            Execute = page =>
            {
                if (((ISceneEditorPage)page!).RequestProjectThumbnail().IsOk)
                {
                    context.SetStatus("The launcher will show this view for the project.");
                }
            },
        });

        // ---- Entities, over the selection's primary; edits are locked while simulating ----
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityCreate,
            "Create Entity", "A new entity at the scene root", "Scene/Entity/Create Entity", 100)
        {
            Enabled = static page => EditablePage(page) != null,
            Execute = static page => _ = EditablePage(page)!.EditContext.CreateEntity("Entity"),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityCreateChild,
            "Create Child", "A new entity under the selected one", "Scene/Entity/Create Child", 101)
        {
            Enabled = static page => PrimaryOf(page) != Guid.Empty,
            Execute = static page =>
                _ = EditablePage(page)!.EditContext.CreateEntity("Entity", PrimaryOf(page)),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityDuplicate,
            "Duplicate", "Duplicate the selected entities' subtrees beside them",
            "Scene/Entity/Duplicate", 200)
        {
            Shortcut = EditorShortcut.Of("ctrl-d"),
            Enabled = static page => PrimaryOf(page) != Guid.Empty,
            Execute = static page => EditablePage(page)!.EditContext.DuplicateSelection(),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityDelete, "Delete",
            "Delete the selected entities and their subtrees", "Scene/Entity/Delete", 201)
        {
            Shortcut = EditorShortcut.Of("delete"),
            Enabled = static page => PrimaryOf(page) != Guid.Empty,
            Execute = static page => EditablePage(page)!.EditContext.DestroySelection(),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityCopy, "Copy",
            "Copy the selected entity's subtree to the editor's clipboard", "Scene/Entity/Copy",
            300)
        {
            Enabled = static page => PrimaryOf(page) != Guid.Empty,
            Execute = page =>
            {
                List<byte> blob = [];
                SceneEditContext edit = EditablePage(page)!.EditContext;
                Guid primary = PrimaryOf(page);
                edit.CopyEntity(primary, blob);
                if (blob.Count > 0)
                {
                    EntityHandle handle = edit.Scene.FindEntity(primary);
                    string name = handle.IsAssigned ? edit.Scene.GetEntityName(handle) : "";
                    context.CopyToEditorClipboard("entities", [.. blob], $"entity '{name}'");
                }
            },
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityPaste, "Paste",
            "Paste the clipboard's entities at the scene root", "Scene/Entity/Paste", 301)
        {
            Enabled = page => (EditablePage(page) != null)
                && !context.ClipboardData("entities").IsEmpty,
            Execute = page => _ = EditablePage(page)!.EditContext.PasteEntities(
                context.ClipboardData("entities")),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityPasteAsChild,
            "Paste as Child", "Paste the clipboard's entities under the selected one",
            "Scene/Entity/Paste as Child", 302)
        {
            Enabled = page => (PrimaryOf(page) != Guid.Empty)
                && !context.ClipboardData("entities").IsEmpty,
            Execute = page => _ = EditablePage(page)!.EditContext.PasteEntities(
                context.ClipboardData("entities"), PrimaryOf(page)),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntityCreatePrefab,
            "Create Prefab from Selection",
            "A prefab asset from the selected entity's subtree, the subtree its first instance",
            "Scene/Entity/Create Prefab from Selection", 400)
        {
            Enabled = static page => PrimaryOf(page) != Guid.Empty,
            Execute = static page => EditablePage(page)!.CreatePrefabFromEntity(PrimaryOf(page)),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntitySpawnPrefab,
            "Spawn Prefab...", "Pick a prefab and spawn an instance at the scene root",
            "Scene/Entity/Spawn Prefab...", 401)
        {
            Enabled = static page => EditablePage(page) != null,
            Execute = static page => EditablePage(page)!.PickAndSpawnPrefab(Guid.Empty),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.EntitySpawnPrefabAsChild,
            "Spawn Prefab as Child", "Pick a prefab and spawn an instance under the selected entity",
            "Scene/Entity/Spawn Prefab as Child", 402)
        {
            Enabled = static page => PrimaryOf(page) != Guid.Empty,
            Execute = static page => EditablePage(page)!.PickAndSpawnPrefab(PrimaryOf(page)),
        });

        // ---- Prefab instances, from any member of one ----
        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.PrefabApply,
            "Apply to Prefab", "Write the selected instance's changes back to its prefab asset",
            "Scene/Prefab/Apply to Prefab", 100)
        {
            Enabled = static page => InstanceRootOf(page) != Guid.Empty,
            Execute = static page => EditablePage(page)!.ApplyInstanceToPrefab(
                InstanceRootOf(page)),
        });

        _ = actions.Register(new EditorActionDeclaration(SceneActionIds.PrefabRevert,
            "Revert Instance", "Discard the selected instance's changes, back to its prefab",
            "Scene/Prefab/Revert Instance", 101)
        {
            Enabled = static page => InstanceRootOf(page) != Guid.Empty,
            Execute = static page => EditablePage(page)!.RevertInstance(InstanceRootOf(page)),
        });
    }

    /// The scene page behind the subject, when it is one and is not simulating (edits are locked
    /// meanwhile); the entity actions bind through this.
    private static ISceneEditorPage? EditablePage(EditorPage? page) =>
        ((page is ISceneEditorPage scene) && !scene.IsSimulating) ? scene : null;

    /// The primary selected entity of an editable page; nil when none.
    private static Guid PrimaryOf(EditorPage? page)
    {
        ISceneEditorPage? scene = EditablePage(page);
        if ((scene == null) || scene.EditContext.EntitySelection.IsEmpty)
        {
            return Guid.Empty;
        }

        return scene.EditContext.EntitySelection.Primary;
    }

    /// The prefab instance root the primary selection belongs to; nil when it is no member of one
    /// (reachable from any member, acting on the whole owning instance).
    private static Guid InstanceRootOf(EditorPage? page)
    {
        ISceneEditorPage? scene = EditablePage(page);
        Guid primary = PrimaryOf(page);
        if ((scene == null) || (primary == Guid.Empty))
        {
            return Guid.Empty;
        }

        return PrefabOverrides.FindMember(scene.EditContext.Scene, primary,
            out PrefabMemberInfo member)
            ? (member.State?.RootEntityId ?? Guid.Empty)
            : Guid.Empty;
    }

    private static void GizmoModeAction(EditorActionRegistry actions, string id, string label,
        string description, string menuPath, int order, GizmoMode mode, string key) =>
        _ = actions.Register(new EditorActionDeclaration(id, label, description, menuPath, order)
        {
            Kind = EditorActionKind.Toggle,
            Shortcut = EditorShortcut.Of(key),

            // Not while the camera flies: W is the camera's then, and a mode switch mid-flight
            // would surprise.
            Enabled = static page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && !scene.CameraOwnsInput,
            Checked = page => (page is ISceneEditorPage scene) && (scene.Gizmos != null)
                && scene.Gizmos.HandlesShown && (scene.Gizmos.Mode == mode),

            Execute = page => ((ISceneEditorPage)page!).Gizmos!.SetMode(mode),
        });
}
