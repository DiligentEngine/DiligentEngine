using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The transform gizmo's geometry and interaction: hover picking, drags along an axis, on a plane,
/// about a ring or in the view plane, and the debug drawn handles.
///
/// Pure over a ray and a camera: it knows nothing of scenes or commands. The controller drives it
/// and turns its deltas into transform edits. Drawing lives in the partial alongside, where the
/// Beef had an extension file.
public partial class TransformGizmo
{
    public Float3 Position = Float3.Zero;
    public Quaternion Orientation = Quaternion.Identity;
    public float Size = 1.0f;

    public float TranslateSnap = 1.0f;
    public float RotateSnapDegrees = 15.0f;
    public float ScaleSnap = 0.25f;

    private Float3 m_cameraPos = Float3.Zero;
    private Float3 m_cameraForward = new Float3(0, 0, -1);

    /// Every view ray runs along m_cameraForward.
    private bool m_orthographic;

    private GizmoAxis m_hovered = GizmoAxis.None;
    private GizmoAxis m_selected = GizmoAxis.None;
    private bool m_dragging;

    private Float3 m_dragStartPosition = Float3.Zero;
    private Float3 m_dragStartHitPoint = Float3.Zero;
    private float m_dragStartAngle;
    private float m_currentAngleDelta;
    private Float3 m_dragRotationAxis = Float3.Zero;
    private Float3 m_dragRotationU = Float3.Zero;
    private Float3 m_dragRotationV = Float3.Zero;

    public GizmoAxis Hovered => m_hovered;

    public GizmoAxis Selected => m_selected;

    public bool IsDragging => m_dragging;

    /// The world size that keeps the gizmo a constant fraction of the view at `point`'s depth;
    /// under an orthographic view `orthoHeight` tall (above nought), half that height times the
    /// ratio, the same at every depth. Zero or negative at or behind the camera plane.
    public static float ScreenScale(Float3 cameraPos, Float3 cameraForward, float fovY,
        Float3 point, float ratio = 0.3f, float orthoHeight = 0.0f)
    {
        float depth = Dot(point - cameraPos, Normalized(cameraForward));

        // The same size at any depth.
        return (orthoHeight > 0.0f)
            ? ((depth > 0.0f) ? (0.5f * orthoHeight * ratio) : 0.0f)
            : (System.MathF.Tan(fovY * 0.5f) * depth * ratio);
    }

    // ---- ray geometry ----

    /// The closest distance between a ray and an axis segment of `axisLength` from its origin.
    public static float RayAxisDistance(GizmoRay ray, Float3 axisOrigin, Float3 axisDir,
        float axisLength)
    {
        Float3 d1 = ray.Direction;
        Float3 d2 = axisDir;
        Float3 r = ray.Origin - axisOrigin;
        float a = Dot(d1, d1);
        float b = Dot(d1, d2);
        float c = Dot(d2, d2);
        float d = Dot(d1, r);
        float e = Dot(d2, r);
        float denom = (a * c) - (b * b);

        float t1;
        float t2;
        if (System.Math.Abs(denom) < 0.0001f)
        {
            t1 = 0.0f;
            t2 = e / c;
        }
        else
        {
            t1 = ((b * e) - (c * d)) / denom;
            t2 = ((a * e) - (b * d)) / denom;
        }

        t2 = System.Math.Clamp(t2 / axisLength, 0.0f, 1.0f) * axisLength;
        t1 = System.Math.Max(t1, 0.0f);
        return Distance(ray.Origin + (d1 * t1), axisOrigin + (d2 * t2));
    }

    /// The distance from where the ray crosses a ring's plane to the ring itself, with the crossing
    /// point in `outHit`; float.MaxValue when the plane is behind the ray.
    public static float RayRingDistance(GizmoRay ray, Float3 center, Float3 normal, float radius,
        out Float3 outHit)
    {
        outHit = center;

        float denom = Dot(normal, ray.Direction);
        if (System.Math.Abs(denom) < 0.0001f)
        {
            // Edge on: measure from the ray's closest approach to the centre.
            float edgeT = System.Math.Max(Dot(center - ray.Origin, ray.Direction), 0.0f);
            Float3 offset = ray.Origin + (ray.Direction * edgeT) - center;
            float h = Dot(offset, normal);
            Float3 inPlane = offset - (normal * h);
            float dr = Length(inPlane) - radius;
            return System.MathF.Sqrt((h * h) + (dr * dr));
        }

        float t = Dot(normal, center - ray.Origin) / denom;
        if (t < 0.0f)
        {
            return float.MaxValue;
        }

        Float3 hit = ray.Origin + (ray.Direction * t);
        outHit = hit;
        return System.Math.Abs(Length(hit - center) - radius);
    }

    public static float RayPointDistance(GizmoRay ray, Float3 point)
    {
        float t = System.Math.Max(Dot(point - ray.Origin, ray.Direction), 0.0f);
        return Distance(ray.Origin + (ray.Direction * t), point);
    }

    /// The camera facts for grazing tests, quadrant flips, half ring culling and sizing. Under an
    /// orthographic view every view ray runs along `cameraForward`.
    public void SetCamera(Float3 cameraPosition, Float3 cameraForward, bool orthographic = false)
    {
        m_cameraPos = cameraPosition;
        m_cameraForward = Normalized(cameraForward);
        m_orthographic = orthographic;
    }

    /// The world direction of an axis, or of a plane's normal, in the gizmo's orientation.
    public Float3 AxisDirection(GizmoAxis axis) => axis switch
    {
        GizmoAxis.X or GizmoAxis.PlaneX => RotateVector(Orientation, new Float3(1, 0, 0)),
        GizmoAxis.Y or GizmoAxis.PlaneY => RotateVector(Orientation, new Float3(0, 1, 0)),
        GizmoAxis.Z or GizmoAxis.PlaneZ => RotateVector(Orientation, new Float3(0, 0, 1)),
        _ => Float3.Zero,
    };

    /// An axis seen end-on, or a plane seen edge-on, cannot be dragged and is faded.
    public bool IsAxisEnabled(GizmoAxis axis, GizmoMode mode)
    {
        Float3 viewDir = ViewDir;
        switch (axis)
        {
            case GizmoAxis.X:
            case GizmoAxis.Y:
            case GizmoAxis.Z:
                // Rings stay pickable.
                return (mode == GizmoMode.Rotate)
                    || ((1.0f - System.Math.Abs(Dot(AxisDirection(axis), viewDir))) > 0.01f);

            case GizmoAxis.PlaneX:
            case GizmoAxis.PlaneY:
            case GizmoAxis.PlaneZ:
                return System.Math.Abs(Dot(AxisDirection(axis), viewDir)) > 0.05f;

            default:
                return true;
        }
    }

    /// Picks the handle under the ray: planes beat axes, the centre beats both, and among equals
    /// the nearest wins. Unchanged during a drag.
    public GizmoAxis UpdateHover(GizmoRay ray, GizmoMode mode)
    {
        if (m_dragging)
        {
            return m_hovered;
        }

        m_hovered = GizmoAxis.None;

        HoverCandidate best = new HoverCandidate();

        // Inflated against the drawn ribbon.
        float axisThreshold = Size * 0.12f;
        GizmoAxis[] axes = [GizmoAxis.X, GizmoAxis.Y, GizmoAxis.Z];
        if (mode == GizmoMode.Rotate)
        {
            float radius = Size * 0.8f;
            foreach (GizmoAxis a in axes)
            {
                float d = RayRingDistance(ray, Position, AxisDirection(a), radius,
                    out Float3 hit);

                // The back half of a ring is culled from drawing, so it is not pickable.
                if ((d < float.MaxValue) && (Dot(hit - Position, ViewDir) > 0.0f))
                {
                    continue;
                }

                Consider(ref best, a, 0, d, axisThreshold);
            }

            float dv = RayRingDistance(ray, Position, m_cameraForward, Size * 1.0f, out _);
            Consider(ref best, GizmoAxis.View, 1, dv, axisThreshold);
            return m_hovered;
        }

        foreach (GizmoAxis a in axes)
        {
            if (!IsAxisEnabled(a, mode))
            {
                continue;
            }

            float dist = RayAxisDistance(ray, Position, AxisDirection(a), Size);
            float penalty = System.Math.Abs(Dot(ray.Direction, AxisDirection(a)))
                * axisThreshold * 0.5f;
            Consider(ref best, a, 0, dist + penalty, axisThreshold);
        }

        if (mode == GizmoMode.Translate)
        {
            foreach (GizmoAxis p in (GizmoAxis[])[GizmoAxis.PlaneX, GizmoAxis.PlaneY,
                GizmoAxis.PlaneZ])
            {
                if (!IsAxisEnabled(p, mode))
                {
                    continue;
                }

                if (PlaneQuadHit(ray, p, out _))
                {
                    Consider(ref best, p, 1, 0.0f, 1.0f);
                }
            }
        }

        float dc = RayPointDistance(ray, Position);
        Consider(ref best, GizmoAxis.View, 2, dc, Size * 0.15f);
        return m_hovered;
    }

    /// Starts a drag on the hovered handle, capturing the frame the drag measures against.
    public bool BeginDrag(GizmoRay ray, GizmoMode mode)
    {
        if (m_hovered == GizmoAxis.None)
        {
            return false;
        }

        m_selected = m_hovered;
        m_dragging = true;
        m_dragStartPosition = Position;

        if (mode != GizmoMode.Rotate)
        {
            m_dragStartHitPoint = DragHitPoint(ray, m_selected, m_dragStartPosition);
            return true;
        }

        if (m_selected == GizmoAxis.View)
        {
            m_dragRotationAxis = m_cameraForward;
            m_dragRotationU = CameraRight;
            m_dragRotationV = Cross(CameraRight, m_cameraForward);
        }
        else
        {
            m_dragRotationAxis = AxisDirection(m_selected);
            switch (m_selected)
            {
                case GizmoAxis.X:
                    m_dragRotationU = AxisDirection(GizmoAxis.Y);
                    m_dragRotationV = AxisDirection(GizmoAxis.Z);
                    break;

                case GizmoAxis.Y:
                    m_dragRotationU = AxisDirection(GizmoAxis.Z);
                    m_dragRotationV = AxisDirection(GizmoAxis.X);
                    break;

                default:
                    m_dragRotationU = AxisDirection(GizmoAxis.X);
                    m_dragRotationV = AxisDirection(GizmoAxis.Y);
                    break;
            }
        }

        m_dragStartAngle = ComputeRotateAngle(ray, m_dragStartPosition, m_dragRotationAxis,
            m_dragRotationU, m_dragRotationV);
        m_currentAngleDelta = 0.0f;
        return true;
    }

    /// The world translation since the drag began, constrained to the handle.
    public Float3 UpdateTranslateDrag(GizmoRay ray, bool snap = false)
    {
        if (!m_dragging || (m_selected == GizmoAxis.None))
        {
            return Float3.Zero;
        }

        Float3 delta = DragHitPoint(ray, m_selected, m_dragStartPosition) - m_dragStartHitPoint;
        float increment = snap ? TranslateSnap : 0.0f;

        switch (m_selected)
        {
            case GizmoAxis.X:
            case GizmoAxis.Y:
            case GizmoAxis.Z:
            {
                Float3 axis = AxisDirection(m_selected);
                return axis * Snapped(Dot(delta, axis), increment);
            }

            case GizmoAxis.PlaneX:
            case GizmoAxis.PlaneY:
            case GizmoAxis.PlaneZ:
            {
                PlaneBasis(m_selected, out Float3 u, out Float3 v);
                return (u * Snapped(Dot(delta, u), increment))
                    + (v * Snapped(Dot(delta, v), increment));
            }

            case GizmoAxis.View:
            {
                Float3 r = CameraRight;
                Float3 up = Cross(r, m_cameraForward);
                return (r * Snapped(Dot(delta, r), increment))
                    + (up * Snapped(Dot(delta, up), increment));
            }

            default:
                return Float3.Zero;
        }
    }

    /// The angle turned since the drag began, unwrapped across the seam so a ring drag is
    /// continuous through 180 degrees.
    public RotateDelta UpdateRotateDrag(GizmoRay ray, bool snap = false)
    {
        if (!m_dragging || (m_selected == GizmoAxis.None))
        {
            return default;
        }

        float current = ComputeRotateAngle(ray, m_dragStartPosition, m_dragRotationAxis,
            m_dragRotationU, m_dragRotationV);
        float delta = current - m_dragStartAngle;
        if (delta > System.MathF.PI)
        {
            delta -= 2.0f * System.MathF.PI;
        }

        if (delta < -System.MathF.PI)
        {
            delta += 2.0f * System.MathF.PI;
        }

        delta = Snapped(delta, snap ? DegreesToRadians(RotateSnapDegrees) : 0.0f);

        // The angle guide's readout.
        m_currentAngleDelta = delta;
        return new RotateDelta(m_dragRotationAxis, delta);
    }

    /// The per axis scale change since the drag began, in units of the gizmo's size; the centre
    /// handle scales uniformly.
    public Float3 UpdateScaleDrag(GizmoRay ray, bool snap = false)
    {
        if (!m_dragging || (m_selected == GizmoAxis.None))
        {
            return Float3.Zero;
        }

        Float3 delta = DragHitPoint(ray, m_selected, m_dragStartPosition) - m_dragStartHitPoint;
        float increment = snap ? ScaleSnap : 0.0f;

        if (m_selected == GizmoAxis.View)
        {
            Float3 r = CameraRight;
            Float3 up = Cross(r, m_cameraForward);
            float uniform = Snapped(Dot(delta, Normalized(r + up)) / Size, increment);
            return new Float3(uniform, uniform, uniform);
        }

        Float3 axis = AxisDirection(m_selected);
        float s = Snapped(Dot(delta, axis) / Size, increment);
        return m_selected switch
        {
            GizmoAxis.X => new Float3(s, 0, 0),
            GizmoAxis.Y => new Float3(0, s, 0),
            GizmoAxis.Z => new Float3(0, 0, s),
            _ => Float3.Zero,
        };
    }

    public void EndDrag()
    {
        m_dragging = false;
        m_selected = GizmoAxis.None;
    }

    public void ClearHover()
    {
        if (!m_dragging)
        {
            m_hovered = GizmoAxis.None;
        }
    }

    // ---- frames ----

    private Float3 ViewDir => ViewDirAt(Position);

    private Float3 CameraRight
    {
        get
        {
            Float3 worldUp = (System.Math.Abs(m_cameraForward.Y) < 0.99f)
                ? new Float3(0, 1, 0)
                : new Float3(1, 0, 0);
            return Normalized(Cross(m_cameraForward, worldUp));
        }
    }

    private static float Snapped(float value, float increment) =>
        (increment <= 0.0f) ? value : (Diligent.Core.Math.Round(value / increment) * increment);

    private static float ComputeRotateAngle(GizmoRay ray, Float3 center, Float3 normal, Float3 u,
        Float3 v)
    {
        float denom = Dot(normal, ray.Direction);
        if (System.Math.Abs(denom) < 0.0001f)
        {
            return 0.0f;
        }

        float t = Dot(normal, center - ray.Origin) / denom;
        if (t < 0.0f)
        {
            // Reversed ray retry.
            t = -t;
        }

        Float3 offset = ray.Origin + (ray.Direction * t) - center;
        return System.MathF.Atan2(Dot(offset, v), Dot(offset, u));
    }

    /// The view ray's direction at `point`: from the eye, or along the view when orthographic.
    private Float3 ViewDirAt(Float3 point) =>
        m_orthographic ? m_cameraForward : Normalized(point - m_cameraPos);

    private void Consider(ref HoverCandidate best, GizmoAxis axis, int priority, float dist,
        float threshold)
    {
        if (dist >= threshold)
        {
            return;
        }

        if ((priority > best.Priority)
            || ((priority == best.Priority) && (dist < best.Distance)))
        {
            best.Priority = priority;
            best.Distance = dist;
            m_hovered = axis;
        }
    }

    private void PlaneBasis(GizmoAxis plane, out Float3 u, out Float3 v)
    {
        switch (plane)
        {
            case GizmoAxis.PlaneX:
                u = AxisDirection(GizmoAxis.Y);
                v = AxisDirection(GizmoAxis.Z);
                break;

            case GizmoAxis.PlaneY:
                u = AxisDirection(GizmoAxis.X);
                v = AxisDirection(GizmoAxis.Z);
                break;

            default:
                u = AxisDirection(GizmoAxis.X);
                v = AxisDirection(GizmoAxis.Y);
                break;
        }
    }

    /// Which quadrant a plane's quad sits in: the one facing the camera.
    private void PlaneQuadSigns(GizmoAxis plane, out float su, out float sv)
    {
        PlaneBasis(plane, out Float3 u, out Float3 v);
        Float3 toCam = -ViewDirAt(Position);
        su = (Dot(u, toCam) >= 0.0f) ? 1.0f : -1.0f;
        sv = (Dot(v, toCam) >= 0.0f) ? 1.0f : -1.0f;
    }

    private bool PlaneQuadHit(GizmoRay ray, GizmoAxis plane, out Float3 outHit)
    {
        outHit = Position;

        Float3 normal = AxisDirection(plane);
        float denom = Dot(normal, ray.Direction);
        if (System.Math.Abs(denom) < 0.0001f)
        {
            return false;
        }

        float t = Dot(normal, Position - ray.Origin) / denom;
        if (t < 0.0f)
        {
            return false;
        }

        Float3 hit = ray.Origin + (ray.Direction * t);
        outHit = hit;

        PlaneBasis(plane, out Float3 u, out Float3 v);
        PlaneQuadSigns(plane, out float su, out float sv);
        Float3 offset = hit - Position;
        float cu = Dot(offset, u) * su;
        float cv = Dot(offset, v) * sv;
        return (cu >= (Size * 0.25f)) && (cu <= (Size * 0.55f)) && (cv >= (Size * 0.25f))
            && (cv <= (Size * 0.55f));
    }

    /// Where the ray meets the drag plane for a handle: for an axis, whichever of the two planes
    /// containing it faces the ray more squarely.
    private Float3 DragHitPoint(GizmoRay ray, GizmoAxis axis, Float3 planeOrigin)
    {
        Float3 planeNormal;
        switch (axis)
        {
            case GizmoAxis.X:
            case GizmoAxis.Y:
            case GizmoAxis.Z:
            {
                Float3 otherA;
                Float3 otherB;
                switch (axis)
                {
                    case GizmoAxis.X:
                        otherA = AxisDirection(GizmoAxis.Y);
                        otherB = AxisDirection(GizmoAxis.Z);
                        break;

                    case GizmoAxis.Y:
                        otherA = AxisDirection(GizmoAxis.X);
                        otherB = AxisDirection(GizmoAxis.Z);
                        break;

                    default:
                        otherA = AxisDirection(GizmoAxis.X);
                        otherB = AxisDirection(GizmoAxis.Y);
                        break;
                }

                planeNormal = (System.Math.Abs(Dot(ray.Direction, otherA))
                    > System.Math.Abs(Dot(ray.Direction, otherB))) ? otherA : otherB;
                break;
            }

            case GizmoAxis.PlaneX:
            case GizmoAxis.PlaneY:
            case GizmoAxis.PlaneZ:
                planeNormal = AxisDirection(axis);
                break;

            default:
                planeNormal = m_cameraForward;
                break;
        }

        float denom = Dot(planeNormal, ray.Direction);
        if (System.Math.Abs(denom) < 0.0001f)
        {
            return planeOrigin;
        }

        float t = Dot(planeNormal, planeOrigin - ray.Origin) / denom;
        return ray.Origin + (ray.Direction * t);
    }

    /// The best hover so far: a higher priority wins, then the nearer distance.
    private struct HoverCandidate
    {
        public int Priority = -1;
        public float Distance = float.MaxValue;

        public HoverCandidate()
        {
        }
    }
}
