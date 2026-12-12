using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// Drives a TransformGizmo over the primary selected entity and turns its drags into transform
/// commands. A drag session is ONE undo entry: the sets merge inside a locked group, so undo
/// returns to where the drag started.
///
/// The edit context is borrowed: the page owns it, and the controller dies with the page.
public sealed class GizmoController
{
    /// How far along the ray a snap target may be.
    private const float SnapReach = 10000.0f;

    private readonly SceneEditContext m_edit;
    private readonly TransformGizmo m_gizmo = new TransformGizmo();

    /// Every selection root (the primary first) the drag moves.
    private readonly List<DragTarget> m_dragTargets = [];

    private GizmoMode m_mode = GizmoMode.Translate;
    private GizmoSpace m_space = GizmoSpace.World;

    /// False while nothing is selected or the selection is behind the camera.
    private bool m_active;
    private bool m_inGroup;
    private bool m_handlesShown = true;

    /// The vertex the pivot is snapped to (vertex snap), world space.
    private Float3? m_snapTarget;

    public GizmoController(SceneEditContext edit) => m_edit = edit;

    public GizmoMode Mode => m_mode;

    public GizmoSpace Space => m_space;

    public TransformGizmo Gizmo => m_gizmo;

    public bool IsActive => m_active;

    /// Vertex snap for every translate drag while on (the toolbar's toggle), as holding V does for
    /// one.
    public bool VertexSnapMode { get; set; }

    /// Every drag snaps to the increments while on (the bar's Snap), as holding Ctrl does for one.
    public bool SnapMode { get; set; }

    /// A move snaps by the grid's cell where the camera is (the page sets the gizmo's TranslateSnap
    /// to it each frame) rather than by its own increment.
    public bool MoveSnapsToGrid { get; set; }

    /// Whether the handles show (off: Select, where a click only picks; the mode stays for when
    /// they show again).
    public bool HandlesShown => m_handlesShown;

    /// The vertex a vertex snapping drag holds the pivot on this frame (world); none when not
    /// snapping, or when the cursor is over no surface.
    public Float3? SnapTarget => m_snapTarget;

    public string StatusText
    {
        get
        {
            if (!m_handlesShown)
            {
                return "Select  (Q select, W/E/R transform, Ctrl+click toggle, drag to box "
                    + "select)";
            }

            return m_mode switch
            {
                GizmoMode.Translate => (m_space == GizmoSpace.World)
                    ? "Move [World]  (W/E/R mode, X space, Ctrl snap, V vertex snap)"
                    : "Move [Local]  (W/E/R mode, X space, Ctrl snap, V vertex snap)",
                GizmoMode.Rotate => (m_space == GizmoSpace.World)
                    ? "Rotate [World]  (W/E/R mode, X space, Ctrl snap)"
                    : "Rotate [Local]  (W/E/R mode, X space, Ctrl snap)",
                _ => "Scale [Local]  (W/E/R mode, X space, Ctrl snap)",
            };
        }
    }

    public void SetHandlesShown(bool shown)
    {
        if (!m_gizmo.IsDragging)
        {
            m_handlesShown = shown;
        }
    }

    /// Mode and space changes wait for a drag to finish, so the frame it measures against never
    /// changes under it. A mode is chosen to transform with it: its handles show.
    public void SetMode(GizmoMode mode)
    {
        if (!m_gizmo.IsDragging)
        {
            m_mode = mode;
            m_handlesShown = true;
        }
    }

    public void SetSpace(GizmoSpace space)
    {
        if (!m_gizmo.IsDragging)
        {
            m_space = space;
        }
    }

    /// Syncs the pose to the selection, hovers, and runs a drag. True when the pointer was
    /// consumed: hovering a handle, dragging, or closing a drag out.
    public bool Update(in GizmoFrameInput input)
    {
        if (!m_gizmo.IsDragging && input.PointerValid)
        {
            if (input.KeySelect)
            {
                SetHandlesShown(false);
            }

            if (input.KeyTranslate)
            {
                SetMode(GizmoMode.Translate);
            }

            if (input.KeyRotate)
            {
                SetMode(GizmoMode.Rotate);
            }

            if (input.KeyScale)
            {
                SetMode(GizmoMode.Scale);
            }

            if (input.KeyToggleSpace)
            {
                m_space = (m_space == GizmoSpace.World) ? GizmoSpace.Local : GizmoSpace.World;
            }
        }

        Selection<Guid> selection = m_edit.EntitySelection;
        Guid primary = selection.IsEmpty ? Guid.Empty : selection.Primary;
        EntityHandle entity = (selection.IsEmpty || !m_handlesShown)
            ? EntityHandle.Invalid
            : m_edit.Resolve(primary);
        if (!entity.IsAssigned)
        {
            AbortDrag();
            m_active = false;
            return false;
        }

        Diligent.Scenes.Scene scene = m_edit.Scene;
        m_gizmo.SetCamera(input.CameraPosition, input.CameraForward, input.OrthoHeight > 0.0f);

        Float4x4 world = scene.ComposeWorldMatrix(entity);
        m_gizmo.Position = new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);

        // The rotation frame is captured at BeginDrag; the handles must not drift mid drag.
        if (!m_gizmo.IsDragging)
        {
            m_gizmo.Orientation = Quaternion.Identity;
            if ((m_space == GizmoSpace.Local) || (m_mode == GizmoMode.Scale))
            {
                if (Decompose(world, out _, out Quaternion r, out _))
                {
                    m_gizmo.Orientation = r;
                }
            }
        }

        float scale = TransformGizmo.ScreenScale(input.CameraPosition, input.CameraForward,
            input.FovY, m_gizmo.Position, 0.3f, input.OrthoHeight);
        if (scale <= 0.0001f)
        {
            // At or behind the camera plane.
            AbortDrag();
            m_active = false;
            return false;
        }

        m_gizmo.Size = scale;
        m_active = true;

        if (m_gizmo.IsDragging)
        {
            if (!input.PointerValid)
            {
                // Pointer lost mid drag.
                FinishDrag();
                return true;
            }

            if (input.LeftDown)
            {
                UpdateDrag(input);
            }

            if (input.LeftReleased || !input.LeftDown)
            {
                FinishDrag();
            }

            return true;
        }

        if (!input.PointerValid)
        {
            m_gizmo.ClearHover();
            return false;
        }

        _ = m_gizmo.UpdateHover(input.Ray, m_mode);
        if (input.LeftPressed && (m_gizmo.Hovered != GizmoAxis.None)
            && m_gizmo.BeginDrag(input.Ray, m_mode))
        {
            // Every selection root moves (an entity under a selected one moves with it); parent
            // frames captured once, so world deltas convert into each parent's space.
            m_dragTargets.Clear();

            List<Guid> roots = [];
            m_edit.SelectionRoots(roots);
            foreach (Guid id in roots)
            {
                EntityHandle e = m_edit.Resolve(id);
                DragTarget target = new DragTarget(id, scene.GetLocalTransform(e));
                EntityHandle parent = scene.GetParent(e);
                if (parent.IsAssigned)
                {
                    Float4x4 parentWorld = scene.ComposeWorldMatrix(parent);
                    target.ParentInverseWorld = Inverse(parentWorld);
                    if (Decompose(parentWorld, out _, out Quaternion r, out _))
                    {
                        target.ParentRotation = r;
                    }
                }

                m_dragTargets.Add(target);
            }

            m_edit.Commands.BeginGroup("gizmo_drag");
            m_inGroup = true;
            return true;
        }

        return m_gizmo.Hovered != GizmoAxis.None;
    }

    public void Draw(DebugDraw dd)
    {
        ArgumentNullException.ThrowIfNull(dd);

        if (!m_active)
        {
            return;
        }

        m_gizmo.Draw(dd, m_mode);
        if (m_snapTarget.HasValue)
        {
            // The vertex the pivot sits on, seen through whatever is in front of it.
            Color mark = new Color(1.0f, 0.85f, 0.2f, 1.0f);
            dd.DrawWireSphereOverlay(m_snapTarget.Value, m_gizmo.Size * 0.05f, mark, 16);
            dd.DrawCross(m_snapTarget.Value, m_gizmo.Size * 0.08f, mark, true);
        }
    }

    /// A scale grown or shrunk in magnitude, its sign kept: a mirrored entity stays mirrored
    /// (clamping the value itself to 0.001 flipped it on the first frame of a drag).
    private static float Scaled(float start, float delta)
    {
        float sign = (start < 0.0f) ? -1.0f : 1.0f;
        return sign * System.Math.Max(System.Math.Abs(start) + delta, 0.001f);
    }

    /// The vertex under `ray` to snap the dragged entities onto: on any drawn surface but theirs
    /// and their descendants'.
    private Float3? FindSnapVertex(GizmoRay ray)
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;

        // Never onto what moves: the dragged entities and everything under them.
        bool Accept(EntityHandle candidate)
        {
            for (EntityHandle e = candidate; e.IsAssigned; e = scene.GetParent(e))
            {
                Guid id = scene.GetEntityId(e);
                foreach (DragTarget target in m_dragTargets)
                {
                    if (target.Entity == id)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        return scene.RaycastSurface(ray.Origin, Normalized(ray.Direction), SnapReach, Accept,
            out SceneSurfaceHit hit) ? hit.Vertex : null;
    }

    /// Applies the drag so far to every target as a local transform against its START: world deltas
    /// are brought into each parent's space, so a child of a rotated parent moves where the handle
    /// points, and each rotates and scales about its own pivot.
    private void UpdateDrag(in GizmoFrameInput input)
    {
        if ((m_dragTargets.Count == 0) || !m_edit.Resolve(m_dragTargets[0].Entity).IsAssigned)
        {
            AbortDrag();
            return;
        }

        bool snap = input.Snap || SnapMode;

        // The handle's delta, once per frame, applied to every target.
        Float3 worldDelta = new Float3(0.0f, 0.0f, 0.0f);
        Quaternion worldRotation = Quaternion.Identity;
        Float3 scaleDelta = new Float3(0.0f, 0.0f, 0.0f);
        switch (m_mode)
        {
            case GizmoMode.Translate:
                worldDelta = m_gizmo.UpdateTranslateDrag(input.Ray, snap);

                // Vertex snap: the primary's pivot ON the vertex under the cursor, whichever handle
                // is held, the others keeping their offsets; over no surface, the drag as it is.
                m_snapTarget = (input.VertexSnap || VertexSnapMode)
                    ? FindSnapVertex(input.Ray)
                    : null;
                if (m_snapTarget.HasValue)
                {
                    DragTarget primary = m_dragTargets[0];
                    Float4x4 parentWorld = Inverse(primary.ParentInverseWorld);
                    worldDelta = m_snapTarget.Value
                        - TransformPoint(primary.StartLocal.Position, parentWorld);
                }

                break;

            case GizmoMode.Rotate:
            {
                RotateDelta d = m_gizmo.UpdateRotateDrag(input.Ray, snap);
                worldRotation = Quaternion.FromAxisAngle(d.Axis, d.Angle);
                break;
            }

            case GizmoMode.Scale:
                scaleDelta = m_gizmo.UpdateScaleDrag(input.Ray, snap);
                break;

            default:
                break;
        }

        foreach (DragTarget target in m_dragTargets)
        {
            if (!m_edit.Resolve(target.Entity).IsAssigned)
            {
                continue;
            }

            Transform t = target.StartLocal;
            switch (m_mode)
            {
                case GizmoMode.Translate:
                    t.Position = target.StartLocal.Position
                        + TransformDirection(worldDelta, target.ParentInverseWorld);
                    break;

                case GizmoMode.Rotate:
                    // Each about its own pivot: the world delta conjugated into its parent's space.
                    t.Rotation = Normalized(Inverse(target.ParentRotation) * worldRotation
                        * target.ParentRotation * target.StartLocal.Rotation);
                    break;

                case GizmoMode.Scale:
                    t.Scale = new Float3(Scaled(target.StartLocal.Scale.X, scaleDelta.X),
                        Scaled(target.StartLocal.Scale.Y, scaleDelta.Y),
                        Scaled(target.StartLocal.Scale.Z, scaleDelta.Z));
                    break;

                default:
                    break;
            }

            m_edit.SetLocalTransform(target.Entity, t);
        }
    }

    private void FinishDrag()
    {
        m_gizmo.EndDrag();
        m_snapTarget = null;
        if (m_inGroup)
        {
            m_edit.Commands.EndGroup();

            // The next drag is its own undo entry.
            m_edit.Commands.LockGroup();
            m_inGroup = false;
        }

        m_dragTargets.Clear();
    }

    private void AbortDrag()
    {
        if (m_gizmo.IsDragging)
        {
            FinishDrag();
        }
    }

    /// A drag's target: a selection root as it was when the drag began, with its parent's frame, so
    /// world deltas convert into its parent's space.
    private struct DragTarget
    {
        public Guid Entity;
        public Transform StartLocal;
        public Float4x4 ParentInverseWorld = Float4x4.Identity();
        public Quaternion ParentRotation = Quaternion.Identity;

        public DragTarget(Guid entity, Transform startLocal)
        {
            Entity = entity;
            StartLocal = startLocal;
        }
    }
}
