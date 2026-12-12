using System;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Json;

namespace Diligent.Editor.Scene;

/// Where a capture of the viewport stands.
public enum ViewportCaptureState : byte
{
    /// Nothing requested.
    Idle,

    /// Requested; not yet rendered and written.
    Pending,

    /// The PNG is at Path, Width by Height.
    Written,

    /// The copy or the write failed; log_read, category Screenshot, says why.
    Failed,
}

/// A capture of the viewport's rendered colour target to a PNG: requested through the page,
/// recorded on the next frame the viewport renders, written once the GPU has finished. A hidden
/// viewport (an inactive dock tab) never renders, so a request over one stays Pending until the
/// page comes to front.
public sealed class ViewportCapture
{
    public ViewportCaptureState State = ViewportCaptureState.Idle;
    public string Path = string.Empty;

    /// The written PNG: the pixels the viewport drew.
    public uint Width;
    public uint Height;

    /// The game's render resolution, when the view drew it scaled (a Game tab smaller than the
    /// resolution it plays at); nought when the written size is the render size.
    public uint RenderWidth;
    public uint RenderHeight;
}

/// What a scene (or prefab) page lets the rest of the editor act through, page by page: its
/// SceneEditContext (the live scene, the command stack, the entity selection) and the edit mode
/// Simulate control. A module holding an EditorPage reaches it with `page as ISceneEditorPage`,
/// knowing nothing of the page class.
///
/// This is the page level surface, the one the page gives its OWN tools. The framework level one,
/// ViewportToolHostContext, is what a domain's provider tools receive, limited to framework types;
/// it is not reachable from here on purpose. Simulation, the gizmo, the markers overlay and the
/// prefab flows are page concerns (they lock the command stack, drive the toolbar, open the page's
/// dialogs), so their control is part of this surface, not of the edit context; the scene editor's
/// actions bind through it.
public interface ISceneEditorPage
{
    /// This page's scene mutation mediator: its live scene, its command stack, its entity
    /// selection. Every edit goes through it as an undoable command.
    SceneEditContext EditContext { get; }

    /// Edit mode Simulate: snapshot, run the live scene, restore on stop. Start and stop are
    /// no-ops when already in that state; pause holds a running simulation.
    void StartSimulation();

    void StopSimulation();

    void PauseSimulation(bool paused);

    bool IsSimulating { get; }

    bool IsPaused { get; }

    /// The page's viewport tools (the select tool and the domains'); null on a page without a
    /// viewport. The tool actions toggle through it.
    ViewportToolManager? ViewportTools { get; }

    /// The select tool's gizmo (mode, space); null on a page without a viewport.
    GizmoController? Gizmos { get; }

    /// True while the viewport camera owns the pointer and keys (the right button or Alt held, or a
    /// capture): W flies the camera then, so the gizmo mode actions and their chords refuse.
    bool CameraOwnsInput { get; }

    /// The entity markers overlay: every entity's marker in the viewport, not only the selected
    /// ones.
    bool MarkersShown { get; }

    void SetMarkersShown(bool shown);

    /// The property animation panel under the viewport. Hidden, with no other tab open, the bottom
    /// dock takes no space at all.
    bool AnimationPanelShown { get; }

    void SetAnimationPanelShown(bool shown);

    /// The panel shown editing the clip `clip` (empty: the one it has) and animating `entity`
    /// (empty: the one it binds), an unsaved clip asked about first (an animator's Edit Clip).
    void EditAnimationClip(Guid clip, Guid entity);

    /// The sequence panel under the viewport, beside the animation panel. Selecting an entity never
    /// opens it: its toggle, the Scene menu or a sequence component's Edit Sequence does.
    bool SequencePanelShown { get; }

    void SetSequencePanelShown(bool shown);

    /// The panel shown editing `sequence` (empty: the one it has), its cast filled from the
    /// sequence component on `owner` (empty: as it is), an unsaved sequence asked about first.
    void EditSequence(Guid sequence, Guid owner);

    /// Shows the panel posing the scene with `sequence` at `time`, the part `parts[i]` played by
    /// `entities[i]` (an agent's look before viewport_screenshot). False, and why, when it cannot:
    /// no such sequence, or the panel holds unsaved edits to another.
    bool PreviewSequence(Guid sequence, ReadOnlySpan<string> parts, ReadOnlySpan<Guid> entities,
        float time, System.Text.StringBuilder outError);

    /// The viewport's free-fly camera: the pose the scene is looked at from, which an agent moves
    /// to look from somewhere specific; null on a page without a viewport.
    EditorCamera? ViewportCamera { get; }

    /// Frames entities in the viewport: the camera stands back along its view so the box holding
    /// them all, each with everything under it, fits, and pivots its orbit on its centre. The box
    /// is what the scene's systems measure (ISceneEntityBounds: meshes, colliders), or a small one
    /// at an entity's position when none does. Eases there when `ease`. False when no entity
    /// resolves or the page has no viewport.
    bool FrameEntities(ReadOnlySpan<Guid> entities, bool ease);

    /// Asks for the viewport's next rendered frame as a PNG at `path` (its directory must exist),
    /// replacing a pending request. NotSupported on a page without a viewport.
    Result RequestViewportCapture(string path);

    /// Captures the viewport as the project's launcher thumbnail (EditorProject.ThumbnailPath): the
    /// scene alone, without the editor's overlays (grid, markers, gizmos, readouts, debug view) in
    /// the captured frame. NotSupported without a viewport or a project.
    Result RequestProjectThumbnail();

    /// The latest request's state, as it advances frame by frame. BORROWED.
    ViewportCapture LastViewportCapture { get; }

    /// A playtest of the viewport (viewport_run): `source` stands for the devices over it from now
    /// (its mouse in the viewport's render pixels, its keys as if the viewport had the focus),
    /// advanced by each frame's time. Takes `source` either way (OWNED): false, and it is disposed,
    /// on a page without a viewport.
    bool BeginScriptedInput(Diligent.Input.ScriptedInputSource source);

    /// Ends it: what is held is let go for a frame, then the devices are the viewport's again.
    void EndScriptedInput();

    /// Seconds the playtest has run; negative when none does.
    double ScriptedInputTime { get; }

    /// The viewport's render size in pixels, the scripted mouse's space (0 x 0 without one).
    Float2 ViewportPixels { get; }

    /// The prefab flows the page owns (they open the page's dialogs and write assets): a prefab
    /// asset from an entity subtree; an instance spawned under `parent` (nil is the scene root)
    /// through the asset picker; an instance's deltas written back to its prefab; an instance's
    /// deltas discarded.
    void CreatePrefabFromEntity(Guid entity);

    void PickAndSpawnPrefab(Guid parent);

    void ApplyInstanceToPrefab(Guid root);

    void RevertInstance(Guid root);
}

/// A page running the game in a scene (a Game tab), as the scene tools read it: entity_inspect with
/// `pie` reads the scene of the one with that id. Play in editor implements it, through its
/// IPieInstancePage; a module reaches it with `page as IGameScenePage`.
public interface IGameScenePage
{
    /// The tab's id: `game-page` (GameScenePages.PrimaryPieId) for the primary, `game-page-1`,
    /// `game-page-2`, ... for the instances Play New Instance opens. The dock persists the tab
    /// under it too.
    string PieId { get; }

    /// A run is going.
    bool IsRunning { get; }

    /// The scene the run is in now; null when it has none.
    Diligent.Scenes.Scene? RunningScene { get; }
}

/// The open Game tabs, as the scene tools find them.
public static class GameScenePages
{
    /// The primary Game tab's id.
    public const string PrimaryPieId = "game-page";

    /// The open Game tab with this id, or null.
    public static IGameScenePage? Find(EditorContext context, string id)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (EditorPage page in context.OpenPages)
        {
            if ((page is IGameScenePage game) && (game.PieId == id))
            {
                return game;
            }
        }

        return null;
    }

    /// The Game tab a call's `pie` names (absent or empty: the primary); null, with the reason for
    /// the agent to read, when none is open.
    public static IGameScenePage? Resolve(EditorContext context, JsonValue? arguments,
        System.Text.StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outError);

        JsonValue? arg = arguments?.Get("pie");
        string id = ((arg != null) && arg.IsString && (arg.AsString().Length > 0))
            ? arg.AsString()
            : PrimaryPieId;

        IGameScenePage? game = Find(context, id);
        if (game != null)
        {
            return game;
        }

        if (id == PrimaryPieId)
        {
            _ = outError.Append("no Game tab is open (pie_start opens and runs one)");
        }
        else
        {
            _ = outError.Append($"no PIE instance '{id}' (pie_list names them)");
        }

        return null;
    }
}
