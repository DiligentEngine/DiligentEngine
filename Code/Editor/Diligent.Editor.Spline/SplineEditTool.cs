using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Engine.Spline;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Shell;
using Diligent.Spline;

using static Diligent.Core.Math;

namespace Diligent.Editor.Spline;

/// One undo step of the spline tool: the whole point table and the closed flag before and after,
/// re-applied to the entity's component by guid.
public sealed class SplineEditCommand : EditorCommand
{
    /// Borrowed.
    private readonly Scene m_scene;
    private readonly Guid m_entity;
    private readonly List<SplinePoint> m_before = [];
    private readonly bool m_beforeClosed;
    private readonly List<SplinePoint> m_after = [];
    private readonly bool m_afterClosed;

    public SplineEditCommand(Scene scene, Guid entity, IEnumerable<SplinePoint> before,
        bool beforeClosed, IEnumerable<SplinePoint> after, bool afterClosed)
    {
        m_scene = scene;
        m_entity = entity;
        m_before.AddRange(before);
        m_beforeClosed = beforeClosed;
        m_after.AddRange(after);
        m_afterClosed = afterClosed;
    }

    public override string TypeId => "spline.edit";

    public override bool Execute() => Apply(m_after, m_afterClosed);

    public override void Undo() => _ = Apply(m_before, m_beforeClosed);

    private bool Apply(List<SplinePoint> points, bool closed)
    {
        SplineComponentManager? manager = m_scene.GetSystem<SplineComponentManager>();
        if (manager == null)
        {
            return false;
        }

        ref SplineComponent component = ref manager.Edit(m_scene.FindEntity(m_entity));
        if (Unsafe.IsNullRef(ref component) || (component.Curve == null))
        {
            return false;
        }

        component.Curve.Points.Clear();
        component.Curve.Points.AddRange(points);
        component.Curve.Closed = closed;
        component.Curve.UpdateAutoHandles();
        component.Curve.RebuildArcLength();
        return true;
    }
}

/// The spline viewport tool, available while a selected entity carries a spline: drag a point or, on
/// the selected point, a tangent handle (Shift breaks the pair), Ctrl-click a segment to insert,
/// Ctrl-click off a curve with no segment to place a point, Delete or X over a point to remove. Every
/// edit is one command holding the whole point table. The scene, commands and selection are BORROWED
/// from the host.
///
/// THE COMPONENT IS REACHED BY REF, with `Unsafe.IsNullRef` where the Beef held a
/// `SplineComponent*`; the curve inside it is a reference either way, so the edits read the same.
public sealed class SplineEditTool : IViewportTool
{
    /// Screen constant pick radius per unit of distance.
    private const float PickScale = 0.02f;

    private readonly Scene? m_scene;
    private readonly EditorCommandStack? m_commands;
    private readonly Selection<Guid>? m_selection;
    private readonly List<SplinePoint> m_snapshotPoints = [];

    private Guid m_entity;
    private Float4x4 m_world = Float4x4.Identity();
    private int m_hoverPoint = -1;
    private bool m_dragging;
    private int m_dragPoint = -1;

    /// -1 the point itself, 0 the in handle, 1 the out handle.
    private int m_dragHandle = -1;
    private int m_selectedPoint = -1;
    private int m_hoverHandle = -1;
    private Float3 m_dragPlaneOrigin = Float3.Zero;
    private Float3 m_dragPlaneNormal = new Float3(0, 0, 1);
    private bool m_hasInsertPreview;
    private float m_insertT;
    private Float3 m_insertLocal = Float3.Zero;

    /// Ctrl over an empty curve: the next point's spot.
    private bool m_hasPlacePreview;
    private Float3 m_placeLocal = Float3.Zero;
    private bool m_snapshotClosed;

    public SplineEditTool(in ViewportToolHostContext context)
    {
        m_scene = context.Scene;
        m_commands = context.Commands;
        m_selection = context.EntitySelection;
    }

    public string Id => "spline.edit";

    /// As its refusal names it.
    public string DisplayName => "Edit Spline";

    public string Icon => "Editor/Icons/Types/SplineComponent.svg";

    public bool IsAvailable => HasTarget();

    public string UnavailableReason =>
        "Edit Spline needs a selected entity with a Spline component.";

    public string StatusText =>
        "drag point/handle (Shift: break pair) | Ctrl+click segment: insert | Del/X: remove";

    public int HoverPoint => m_hoverPoint;

    public int SelectedPoint => m_selectedPoint;

    public bool IsDragging => m_dragging;

    public bool HasInsertPreview => m_hasInsertPreview;

    /// Ctrl over a curve with no segment: a click appends here.
    public bool HasPlacePreview => m_hasPlacePreview;

    public void OnActivate()
    {
    }

    public void OnDeactivate() => EndDrag(true);

    public bool Update(in ViewportToolInput input)
    {
        m_hoverPoint = -1;
        m_hasInsertPreview = false;
        m_hasPlacePreview = false;
        SplineCurve? curve = TargetCurve(out Guid entity);
        if ((curve == null) || (m_scene == null))
        {
            EndDrag(true);
            return false;
        }

        m_entity = entity;
        m_world = m_scene.GetWorldMatrix(m_scene.FindEntity(m_entity));
        if (!input.PointerValid)
        {
            EndDrag(true);
            return m_dragging;
        }

        m_hoverHandle = -1;
        float bestDistance = float.MaxValue;
        if ((m_selectedPoint >= 0) && (m_selectedPoint < curve.Points.Count))
        {
            SplinePoint selected = curve.Points[m_selectedPoint];
            Float3[] ends =
            [
                TransformPoint(selected.Position + selected.InHandle, m_world),
                TransformPoint(selected.Position + selected.OutHandle, m_world),
            ];
            for (int h = 0; h < 2; h++)
            {
                float along = 0.0f;
                float d = RayPointDistance(input.Ray, ends[h], ref along);
                if ((d < along * PickScale) && (d < bestDistance))
                {
                    bestDistance = d;
                    m_hoverHandle = h;
                }
            }
        }

        if (m_hoverHandle < 0)
        {
            for (int i = 0; i < curve.Points.Count; i++)
            {
                Float3 world = TransformPoint(curve.Points[i].Position, m_world);
                float along = 0.0f;
                float d = RayPointDistance(input.Ray, world, ref along);
                if ((d < along * PickScale) && (d < bestDistance))
                {
                    bestDistance = d;
                    m_hoverPoint = i;
                }
            }
        }

        if (input.Ctrl && (m_hoverPoint < 0) && (curve.SegmentCount > 0))
        {
            FindRayClosest(curve, input.Ray);
        }

        // Place preview: a curve with no segment yet (a component added bare, or cut down to one
        // point) takes its points from Ctrl-clicks, on the camera-facing plane through the entity
        // (through its last point once it has one), so a spline can be built from nothing.
        if (input.Ctrl && (m_hoverPoint < 0) && (curve.SegmentCount == 0) && !m_dragging)
        {
            Float3 through = (curve.Points.Count == 0)
                ? TransformPoint(Float3.Zero, m_world)
                : TransformPoint(curve.Points[^1].Position, m_world);
            Float3 normal = input.CameraForward * -1.0f;
            float denominator = Dot(input.Ray.Direction, normal);
            if (Abs(denominator) > 0.0001f)
            {
                float t = Dot(through - input.Ray.Origin, normal) / denominator;
                if (t > 0.0f)
                {
                    Float3 world = input.Ray.Origin + (input.Ray.Direction * t);
                    m_placeLocal = TransformPoint(world, Inverse(m_world));
                    m_hasPlacePreview = true;
                }
            }
        }

        if (m_dragging)
        {
            if (input.EditingLocked || !input.LeftDown)
            {
                EndDrag(!input.EditingLocked);
                return true;
            }

            float denominator = Dot(input.Ray.Direction, m_dragPlaneNormal);
            if ((Abs(denominator) > 0.0001f) && (m_dragPoint < curve.Points.Count))
            {
                float t = Dot(m_dragPlaneOrigin - input.Ray.Origin, m_dragPlaneNormal)
                    / denominator;
                if (t > 0.0f)
                {
                    Float3 world = input.Ray.Origin + (input.Ray.Direction * t);
                    Float3 local = TransformPoint(world, Inverse(m_world));
                    SplinePoint point = curve.Points[m_dragPoint];
                    if (m_dragHandle < 0)
                    {
                        point.Position = local;
                    }
                    else
                    {
                        if (point.Mode == SplineHandleMode.Auto)
                        {
                            point.Mode = SplineHandleMode.Smooth;
                        }

                        if (input.Shift)
                        {
                            point.Mode = SplineHandleMode.Broken;
                        }

                        Float3 dragged = local - point.Position;
                        Float3 other = (m_dragHandle == 0) ? point.OutHandle : point.InHandle;
                        if (point.Mode == SplineHandleMode.Smooth)
                        {
                            float draggedLength = Length(dragged);
                            if (draggedLength > 0.0001f)
                            {
                                other = dragged * (-Length(other) / draggedLength);
                            }
                        }

                        if (m_dragHandle == 0)
                        {
                            point.InHandle = dragged;
                            point.OutHandle = other;
                        }
                        else
                        {
                            point.OutHandle = dragged;
                            point.InHandle = other;
                        }
                    }

                    curve.Points[m_dragPoint] = point;
                    curve.UpdateAutoHandles();
                    curve.RebuildArcLength();
                }
            }

            return true;
        }

        if (input.EditingLocked)
        {
            return m_hoverPoint >= 0;
        }

        if ((m_hoverPoint >= 0) && (input.Keyboard != null)
            && (input.Keyboard.IsKeyPressed(KeyCode.Delete) || input.Keyboard.IsKeyPressed(KeyCode.X))
            && (curve.Points.Count > 2))
        {
            BeginSnapshot(curve);
            curve.Points.RemoveAt(m_hoverPoint);
            curve.UpdateAutoHandles();
            curve.RebuildArcLength();
            CommitSnapshot(curve);
            m_hoverPoint = -1;
            m_selectedPoint = -1;
            return true;
        }

        if (input.LeftPressed && input.PointerOver)
        {
            if ((m_hoverHandle >= 0) && (m_selectedPoint >= 0))
            {
                SplinePoint selected = curve.Points[m_selectedPoint];
                BeginSnapshot(curve);
                m_dragging = true;
                m_dragPoint = m_selectedPoint;
                m_dragHandle = m_hoverHandle;
                m_dragPlaneOrigin = TransformPoint(
                    selected.Position
                    + ((m_hoverHandle == 0) ? selected.InHandle : selected.OutHandle),
                    m_world);
                m_dragPlaneNormal = input.CameraForward * -1.0f;
                return true;
            }

            if (m_hoverPoint >= 0)
            {
                BeginSnapshot(curve);
                m_dragging = true;
                m_dragPoint = m_hoverPoint;
                m_dragHandle = -1;
                m_selectedPoint = m_hoverPoint;
                m_dragPlaneOrigin = TransformPoint(curve.Points[m_dragPoint].Position, m_world);
                m_dragPlaneNormal = input.CameraForward * -1.0f;
                return true;
            }

            if (input.Ctrl && m_hasPlacePreview)
            {
                // Append (one undo step each): the first two clicks make the curve a curve, after
                // which Ctrl-click inserts on the segment under the pointer.
                BeginSnapshot(curve);
                curve.Points.Add(new SplinePoint(m_placeLocal));
                curve.UpdateAutoHandles();
                curve.RebuildArcLength();
                CommitSnapshot(curve);
                m_selectedPoint = curve.Points.Count - 1;
                m_hasPlacePreview = false;
                return true;
            }

            if (input.Ctrl && m_hasInsertPreview)
            {
                BeginSnapshot(curve);
                SplinePoint point = new SplinePoint();
                point.Position = m_insertLocal;
                int after = (int)m_insertT + 1;
                curve.Points.Insert(System.Math.Min(after, curve.Points.Count), point);
                curve.UpdateAutoHandles();
                curve.RebuildArcLength();
                CommitSnapshot(curve);
                return true;
            }
        }

        return m_hoverPoint >= 0;
    }

    public void Draw(DebugDraw drawList)
    {
        ArgumentNullException.ThrowIfNull(drawList);
        SplineCurve? curve = TargetCurve(out _);
        if (curve == null)
        {
            return;
        }

        Color curveColor = new Color(0.35f, 0.85f, 1.0f, 1.0f);
        Color pointColor = new Color(1.0f, 0.85f, 0.2f, 1.0f);
        Color hoverColor = new Color(1.0f, 0.4f, 0.2f, 1.0f);
        uint segments = curve.SegmentCount;
        if (segments > 0)
        {
            uint steps = segments * SplineCurve.SamplesPerSegment;
            Float3 previous = TransformPoint(curve.Evaluate(0.0f), m_world);
            for (uint i = 1; i <= steps; i++)
            {
                float t = curve.MaxT * i / steps;
                Float3 position = TransformPoint(curve.Evaluate(t), m_world);
                drawList.DrawLine(previous, position, curveColor);
                previous = position;
            }
        }

        for (int i = 0; i < curve.Points.Count; i++)
        {
            Float3 world = TransformPoint(curve.Points[i].Position, m_world);
            bool hovered = i == m_hoverPoint;
            drawList.DrawWireSphere(world, hovered ? 0.14f : 0.1f,
                hovered ? hoverColor : pointColor);
        }

        if ((m_selectedPoint >= 0) && (m_selectedPoint < curve.Points.Count))
        {
            SplinePoint selected = curve.Points[m_selectedPoint];
            Float3 anchor = TransformPoint(selected.Position, m_world);
            Color handleColor = new Color(0.75f, 0.6f, 1.0f, 1.0f);
            Float3[] ends =
            [
                TransformPoint(selected.Position + selected.InHandle, m_world),
                TransformPoint(selected.Position + selected.OutHandle, m_world),
            ];
            for (int h = 0; h < 2; h++)
            {
                drawList.DrawLine(anchor, ends[h], handleColor);
                drawList.DrawWireSphere(ends[h], (m_hoverHandle == h) ? 0.09f : 0.06f,
                    (m_hoverHandle == h) ? hoverColor : handleColor, 10);
            }
        }

        if (m_hasInsertPreview)
        {
            drawList.DrawWireSphere(TransformPoint(m_insertLocal, m_world), 0.08f,
                new Color(0.4f, 1.0f, 0.4f, 1.0f));
        }

        if (m_hasPlacePreview)
        {
            drawList.DrawWireSphere(TransformPoint(m_placeLocal, m_world), 0.08f,
                new Color(0.6f, 1.0f, 0.6f, 1.0f));
        }
    }

    private static float RayPointDistance(in ViewportRay ray, Float3 point, ref float outAlong)
    {
        Float3 toPoint = point - ray.Origin;
        outAlong = Max(Dot(toPoint, ray.Direction), 0.0f);
        return Length(toPoint - (ray.Direction * outAlong));
    }

    /// The curve of the first selected entity carrying a spline, and that entity's guid.
    private SplineCurve? TargetCurve(out Guid outEntity)
    {
        outEntity = Guid.Empty;
        if ((m_scene == null) || (m_selection == null) || m_selection.IsEmpty)
        {
            return null;
        }

        SplineComponentManager? manager = m_scene.GetSystem<SplineComponentManager>();
        if (manager == null)
        {
            return null;
        }

        foreach (Guid id in m_selection.Items)
        {
            ref SplineComponent component = ref manager.Edit(m_scene.FindEntity(id));
            if (!Unsafe.IsNullRef(ref component) && (component.Curve != null))
            {
                outEntity = id;
                return component.Curve;
            }
        }

        return null;
    }

    private bool HasTarget() => TargetCurve(out _) != null;

    /// The closest sampled curve point under the ray, the insert preview.
    private void FindRayClosest(SplineCurve curve, in ViewportRay ray)
    {
        uint steps = curve.SegmentCount * SplineCurve.SamplesPerSegment;
        float bestDistance = float.MaxValue;
        for (uint i = 0; i <= steps; i++)
        {
            float t = curve.MaxT * i / steps;
            Float3 world = TransformPoint(curve.Evaluate(t), m_world);
            float along = 0.0f;
            float d = RayPointDistance(ray, world, ref along);
            if ((d < along * PickScale) && (d < bestDistance))
            {
                bestDistance = d;
                m_insertT = t;
                m_insertLocal = curve.Evaluate(t);
                m_hasInsertPreview = true;
            }
        }
    }

    private void BeginSnapshot(SplineCurve curve)
    {
        m_snapshotPoints.Clear();
        m_snapshotPoints.AddRange(curve.Points);
        m_snapshotClosed = curve.Closed;
    }

    private void CommitSnapshot(SplineCurve curve)
    {
        if (m_commands == null)
        {
            return;
        }

        _ = m_commands.Execute(new SplineEditCommand(m_scene!, m_entity, m_snapshotPoints,
            m_snapshotClosed, curve.Points, curve.Closed));
    }

    /// Closes a drag out: committed as one step, or reverted to the snapshot.
    private void EndDrag(bool commit)
    {
        if (!m_dragging)
        {
            return;
        }

        m_dragging = false;
        SplineCurve? curve = TargetCurve(out _);
        if (curve == null)
        {
            return;
        }

        if (commit)
        {
            CommitSnapshot(curve);
        }
        else
        {
            curve.Points.Clear();
            curve.Points.AddRange(m_snapshotPoints);
            curve.Closed = m_snapshotClosed;
            curve.UpdateAutoHandles();
            curve.RebuildArcLength();
        }
    }
}

/// Adds the spline tool to every viewport tool set.
public sealed class SplineViewportToolProvider : IViewportToolProvider
{
    public void CreateTools(ViewportToolManager manager, in ViewportToolHostContext context) =>
        manager.Add(new SplineEditTool(context));
}

/// The spline editor's composition: its viewport tool provider, registered once for the process.
public static class SplineEditor
{
    private static SplineViewportToolProvider? s_provider;

    public static void RegisterViewportTools()
    {
        if (s_provider != null)
        {
            return;
        }

        s_provider = new SplineViewportToolProvider();
        ViewportToolProviderRegistry.Register(s_provider);
    }
}
