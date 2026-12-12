using System;
using System.Collections.Generic;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.Scene;

// The scene page's bar: Save, Undo and Redo; Select, Move, Rotate and Scale as one choice; the
// space, its icon the space it is in; Snap, every drag snapping while it is on, with its increments
// in its menu (they had no UI: Ctrl snapped by fixed steps); Vertex Snap; Simulate, Pause and Stop,
// the state named beside them while it runs (Simulate is named so, Play is the Game tab's); Frame;
// the property animation panel shown or not (the old bar's Animation). Each button is an action over
// the page (PageActionBar), so its tooltip says its keys and it is disabled where the action is (the
// transform choice while the camera owns the keys). The view's own controls are the HUD's chips, not
// the bar's.
public sealed class SceneBar
{
    public static readonly Increment[] MoveIncrements =
    [
        new Increment(0.1f, "0.1 m"), new Increment(0.25f, "0.25 m"),
        new Increment(0.5f, "0.5 m"), new Increment(1.0f, "1 m"), new Increment(2.0f, "2 m"),
        new Increment(0.0f, "The grid's cell"),
    ];

    public static readonly Increment[] RotateIncrements =
    [
        new Increment(5.0f, "5°"), new Increment(15.0f, "15°"),
        new Increment(45.0f, "45°"), new Increment(90.0f, "90°"),
    ];

    public static readonly Increment[] ScaleIncrements =
    [
        new Increment(0.1f, "0.1"), new Increment(0.25f, "0.25"), new Increment(0.5f, "0.5"),
    ];

    private readonly PageActionBar m_bar;

    /// Borrowed: it outlives its bar.
    private readonly EditorPage m_page;

    /// The page's: the label naming Simulate's state; null: none.
    private readonly Label? m_state;

    private readonly Func<GizmoController?> m_gizmos;

    // The page's, which outlives its bar.
    private readonly ButtonBase? m_space;

    // The menu's, which the button keeps.
    private readonly List<MenuItem> m_moveItems = [];
    private readonly List<MenuItem> m_rotateItems = [];
    private readonly List<MenuItem> m_scaleItems = [];

    private bool m_paused;
    private bool m_stateShown;
    private bool m_world = true;
    private bool m_spaceShown;

    /// The bar's buttons, by their markup ids (`scene-save` ... `scene-frame`), found by `find`;
    /// `state` the label naming Simulate's state (null: none); `gizmos` the page's controller, asked
    /// each time (the tool may come later). `actions`, `page` and `state` are borrowed and outlive
    /// it.
    public SceneBar(EditorActionRegistry actions, EditorPage page,
        Func<string, ButtonBase?> find, Label? state, Func<GizmoController?> gizmos)
    {
        ArgumentNullException.ThrowIfNull(find);

        m_bar = new PageActionBar(actions, page);
        m_page = page;
        m_state = state;
        m_gizmos = gizmos;
        m_bar.Bind(find("scene-save"), "file.save");
        m_bar.Bind(find("scene-undo"), "edit.undo");
        m_bar.Bind(find("scene-redo"), "edit.redo");
        m_bar.Bind(find("scene-discard"), "page.discardChanges");
        m_bar.Bind(find("scene-select"), SceneActionIds.GizmoSelect);
        m_bar.Bind(find("scene-move"), SceneActionIds.GizmoTranslate);
        m_bar.Bind(find("scene-rotate"), SceneActionIds.GizmoRotate);
        m_bar.Bind(find("scene-scale"), SceneActionIds.GizmoScale);
        m_space = find("scene-space");
        m_bar.Bind(m_space, SceneActionIds.GizmoWorldSpace);

        ButtonBase? snap = find("scene-snap");
        m_bar.Bind(snap, SceneActionIds.GizmoSnap);
        m_bar.Bind(find("scene-vertex-snap"), SceneActionIds.GizmoVertexSnap);
        m_bar.Bind(find("scene-simulate"), SceneActionIds.SimulateStart);
        m_bar.Bind(find("scene-pause"), SceneActionIds.SimulatePause);
        m_bar.Bind(find("scene-stop"), SceneActionIds.SimulateStop);
        m_bar.Bind(find("scene-frame"), SceneActionIds.FrameSelection);
        m_bar.Bind(find("scene-animation-panel"), SceneActionIds.AnimationPanel);
        m_bar.Bind(find("scene-sequence-panel"), SceneActionIds.SequencePanel);
        if (snap is ToolMenuButton menuButton)
        {
            BuildSnapMenu(menuButton.Menu);
        }

        // Hidden until it runs.
        SyncState();
    }

    public enum SnapKind : byte
    {
        Move,
        Rotate,
        Scale,
    }

    /// How many buttons are bound to actions.
    public int Bound => m_bar.Count;

    /// What the state label says ("Simulating", "Paused"); empty while it shows nothing.
    public string State => m_state?.Text ?? string.Empty;

    /// Once a frame: each button as its action is now over the page; the space's icon and the
    /// increments' checks as the gizmo has them.
    public void Sync()
    {
        m_bar.Sync();
        SyncState();

        GizmoController? gizmos = m_gizmos?.Invoke();
        if (gizmos == null)
        {
            return;
        }

        bool world = gizmos.Space == GizmoSpace.World;
        if ((m_space != null) && (!m_spaceShown || (world != m_world)))
        {
            m_space.Icon = world ? "Editor/Icons/world.svg" : "Editor/Icons/local.svg";
            m_world = world;
            m_spaceShown = true;
        }

        TransformGizmo gizmo = gizmos.Gizmo;
        Check(m_moveItems, MoveIncrements,
            gizmos.MoveSnapsToGrid ? 0.0f : gizmo.TranslateSnap);
        Check(m_rotateItems, RotateIncrements, gizmo.RotateSnapDegrees);
        Check(m_scaleItems, ScaleIncrements, gizmo.ScaleSnap);
    }

    /// Picks the `index`th increment of `kind`, as its menu item does.
    public void PickIncrement(SnapKind kind, int index)
    {
        GizmoController? gizmos = m_gizmos?.Invoke();
        if (gizmos == null)
        {
            return;
        }

        TransformGizmo gizmo = gizmos.Gizmo;
        switch (kind)
        {
            case SnapKind.Move:
                if ((index >= 0) && (index < MoveIncrements.Length))
                {
                    gizmos.MoveSnapsToGrid = MoveIncrements[index].Value == 0.0f;
                    if (MoveIncrements[index].Value > 0.0f)
                    {
                        gizmo.TranslateSnap = MoveIncrements[index].Value;
                    }
                }

                break;

            case SnapKind.Rotate:
                if ((index >= 0) && (index < RotateIncrements.Length))
                {
                    gizmo.RotateSnapDegrees = RotateIncrements[index].Value;
                }

                break;

            case SnapKind.Scale:
                if ((index >= 0) && (index < ScaleIncrements.Length))
                {
                    gizmo.ScaleSnap = ScaleIncrements[index].Value;
                }

                break;

            default:
                break;
        }

        Sync();
    }

    // The item whose increment is `value` checked, the others not (a value no item has checks
    // none).
    private static void Check(List<MenuItem> items, ReadOnlySpan<Increment> increments, float value)
    {
        for (int i = 0; i < System.Math.Min(items.Count, increments.Length); i++)
        {
            bool on = increments[i].Value == value;
            if (items[i].Checked != on)
            {
                items[i].SetCheckedSilently(on);
            }
        }
    }

    // Simulate's state beside its buttons: shown while it runs, the edits locked meanwhile. Its
    // place is kept while it shows nothing, and its width is the sheet's whatever it says, so the
    // buttons centred beside it never move as it starts, pauses or stops.
    private void SyncState()
    {
        if (m_state == null)
        {
            return;
        }

        ISceneEditorPage? scene = m_page as ISceneEditorPage;
        bool running = (scene != null) && scene.IsSimulating;
        bool paused = running && scene!.IsPaused;

        // Stopped, it says nothing and has no colour, keeping its place. Its visibility is the
        // bar's own (the bar shows each item it places), so it is never hidden here.
        if (!running)
        {
            if (m_stateShown)
            {
                m_state.Text = string.Empty;
                m_state.RemoveClass("playing");
                m_state.RemoveClass("paused");
                m_state.Tooltip = string.Empty;
                m_stateShown = false;
            }

            return;
        }

        if (m_stateShown && (paused == m_paused))
        {
            return;
        }

        m_state.Text = paused ? "Paused" : "Simulating";
        m_state.RemoveClass(paused ? "playing" : "paused");
        m_state.AddClass(paused ? "paused" : "playing");
        m_state.Tooltip =
            "The scene runs here; edits wait until Stop, which puts it back as it was";
        m_paused = paused;
        m_stateShown = true;
    }

    private void BuildSnapMenu(Menu menu)
    {
        AddIncrements(menu.AddSubMenu("Move"), SnapKind.Move, MoveIncrements, m_moveItems);
        AddIncrements(menu.AddSubMenu("Rotate"), SnapKind.Rotate, RotateIncrements, m_rotateItems);
        AddIncrements(menu.AddSubMenu("Scale"), SnapKind.Scale, ScaleIncrements, m_scaleItems);
    }

    private void AddIncrements(Menu menu, SnapKind kind, ReadOnlySpan<Increment> increments,
        List<MenuItem> outItems)
    {
        for (int i = 0; i < increments.Length; i++)
        {
            int index = i;
            outItems.Add(menu.AddCheckItem(increments[i].Label, false,
                on => PickIncrement(kind, index)));
        }
    }

    /// An increment the snap menu offers; 0 for a move: the grid's cell.
    public readonly struct Increment
    {
        public Increment(float value, string label)
        {
            Value = value;
            Label = label;
        }

        public float Value { get; }

        public string Label { get; }
    }
}
