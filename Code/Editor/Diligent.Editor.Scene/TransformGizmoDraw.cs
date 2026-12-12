using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Render;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The gizmo's handles as debug draw: arrows and plane quads for translate, rings for rotate, boxed
/// axes for scale, plus the drag time span line and angle guide.
///
/// A PARTIAL of the gizmo, where the Beef had an `extension`: the drawing is the same class's own
/// and reads its drag state directly.
public partial class TransformGizmo
{
    private const int RingSegments = 48;

    public void Draw(DebugDraw dd, GizmoMode mode)
    {
        ArgumentNullException.ThrowIfNull(dd);

        switch (mode)
        {
            case GizmoMode.Translate:
                DrawTranslate(dd);
                break;

            case GizmoMode.Rotate:
                DrawRotate(dd);
                break;

            case GizmoMode.Scale:
                DrawScale(dd);
                break;

            default:
                break;
        }
    }

    /// Selected is yellow; a disabled handle fades; a hovered one lerps toward white.
    private Color AxisColor(GizmoAxis axis, GizmoMode mode)
    {
        if (m_selected == axis)
        {
            return new Color(1.0f, 1.0f, 0.4f, 1.0f);
        }

        Color baseColor = axis switch
        {
            GizmoAxis.X or GizmoAxis.PlaneX => new Color(0.86f, 0.20f, 0.20f, 1.0f),
            GizmoAxis.Y or GizmoAxis.PlaneY => new Color(0.20f, 0.86f, 0.20f, 1.0f),
            GizmoAxis.Z or GizmoAxis.PlaneZ => new Color(0.20f, 0.40f, 0.86f, 1.0f),
            _ => new Color(0.8f, 0.8f, 0.8f, 1.0f),
        };

        if (!IsAxisEnabled(axis, mode))
        {
            // Grazing fade.
            return new Color(baseColor.R * 0.5f, baseColor.G * 0.5f, baseColor.B * 0.5f, 0.35f);
        }

        if (m_hovered == axis)
        {
            // 75% toward white.
            return new Color(baseColor.R + ((1.0f - baseColor.R) * 0.75f),
                baseColor.G + ((1.0f - baseColor.G) * 0.75f),
                baseColor.B + ((1.0f - baseColor.B) * 0.75f), 1.0f);
        }

        return baseColor;
    }

    /// A camera facing quad of `thickness`, so a handle has width at any distance.
    private void DrawThickLine(DebugDraw dd, Float3 from, Float3 to, Color color, float thickness)
    {
        Float3 lineDir = to - from;
        if (Dot(lineDir, lineDir) < 0.0001f)
        {
            return;
        }

        Float3 mid = (from + to) * 0.5f;
        Float3 side = Cross(lineDir, ViewDirAt(mid));
        float lenSq = Dot(side, side);
        if (lenSq < 0.0001f)
        {
            // Pointing at the camera: zero apparent width.
            return;
        }

        side *= thickness * 0.5f / System.MathF.Sqrt(lenSq);
        dd.DrawQuad(from - side, from + side, to + side, to - side, color, true);
    }

    private void DrawAxisArrow(DebugDraw dd, GizmoAxis axis, GizmoMode mode)
    {
        Float3 dir = AxisDirection(axis);
        Color color = AxisColor(axis, mode);
        float thickness = Size * 0.02f;
        Float3 end = Position + (dir * Size);
        DrawThickLine(dd, Position, end, color, thickness);

        Float3 viewDir = ViewDirAt(end);
        Float3 side = Cross(dir, viewDir);
        float lenSq = Dot(side, side);
        if (lenSq > 0.0001f)
        {
            side /= System.MathF.Sqrt(lenSq);
            float h = Size * 0.1f;
            DrawThickLine(dd, end, end - (dir * h) + (side * h), color, thickness);
            DrawThickLine(dd, end, end - (dir * h) - (side * h), color, thickness);
        }
    }

    /// The infinite line an axis drag runs along.
    private void DrawSpanLine(DebugDraw dd)
    {
        if ((m_selected != GizmoAxis.X) && (m_selected != GizmoAxis.Y)
            && (m_selected != GizmoAxis.Z))
        {
            return;
        }

        Float3 dir = AxisDirection(m_selected);
        Color c = AxisColor(m_selected, GizmoMode.Translate);
        float span = Size * 1000.0f;
        dd.DrawLine(Position - (dir * span), Position + (dir * span), c, false);
        dd.DrawLine(Position - (dir * span), Position + (dir * span),
            new Color(c.R, c.G, c.B, 0.25f), true);
    }

    private void DrawTranslate(DebugDraw dd)
    {
        foreach (GizmoAxis a in (GizmoAxis[])[GizmoAxis.X, GizmoAxis.Y, GizmoAxis.Z])
        {
            DrawAxisArrow(dd, a, GizmoMode.Translate);
        }

        foreach (GizmoAxis p in (GizmoAxis[])[GizmoAxis.PlaneX, GizmoAxis.PlaneY,
            GizmoAxis.PlaneZ])
        {
            if (!IsAxisEnabled(p, GizmoMode.Translate))
            {
                continue;
            }

            PlaneBasis(p, out Float3 u, out Float3 v);
            PlaneQuadSigns(p, out float su, out float sv);
            Float3 a = Position + (u * (su * Size * 0.25f)) + (v * (sv * Size * 0.25f));
            Float3 b = Position + (u * (su * Size * 0.55f)) + (v * (sv * Size * 0.25f));
            Float3 c = Position + (u * (su * Size * 0.55f)) + (v * (sv * Size * 0.55f));
            Float3 d = Position + (u * (su * Size * 0.25f)) + (v * (sv * Size * 0.55f));

            Color color = AxisColor(p, GizmoMode.Translate);
            color.A *= ((m_hovered == p) || (m_selected == p)) ? 0.6f : 0.35f;
            dd.DrawQuad(a, b, c, d, color, true);
        }

        Color center = AxisColor(GizmoAxis.View, GizmoMode.Translate);
        dd.DrawWireSphereOverlay(Position, Size * 0.1f, center, 16);
        if (m_dragging)
        {
            DrawSpanLine(dd);
        }
    }

    private void DrawScale(DebugDraw dd)
    {
        float thickness = Size * 0.02f;
        foreach (GizmoAxis a in (GizmoAxis[])[GizmoAxis.X, GizmoAxis.Y, GizmoAxis.Z])
        {
            Float3 dir = AxisDirection(a);
            Color color = AxisColor(a, GizmoMode.Scale);
            DrawThickLine(dd, Position, Position + (dir * Size), color, thickness);
            dd.DrawFilledBoxCenter(Position + (dir * Size),
                new Float3(Size * 0.05f, Size * 0.05f, Size * 0.05f), color, true);
        }

        Color centerColor = AxisColor(GizmoAxis.View, GizmoMode.Scale);
        dd.DrawFilledBoxCenter(Position, new Float3(Size * 0.07f, Size * 0.07f, Size * 0.07f),
            centerColor, true);
        if (m_dragging)
        {
            DrawSpanLine(dd);
        }
    }

    private void DrawRotate(DebugDraw dd)
    {
        float radius = Size * 0.8f;
        float thickness = Size * 0.02f;

        foreach (GizmoAxis a in (GizmoAxis[])[GizmoAxis.X, GizmoAxis.Y, GizmoAxis.Z])
        {
            Float3 u;
            Float3 v;
            switch (a)
            {
                case GizmoAxis.X:
                    u = AxisDirection(GizmoAxis.Y);
                    v = AxisDirection(GizmoAxis.Z);
                    break;

                case GizmoAxis.Y:
                    u = AxisDirection(GizmoAxis.X);
                    v = AxisDirection(GizmoAxis.Z);
                    break;

                default:
                    u = AxisDirection(GizmoAxis.X);
                    v = AxisDirection(GizmoAxis.Y);
                    break;
            }

            Color color = AxisColor(a, GizmoMode.Rotate);

            // The active axis shows the whole ring.
            bool fullRing = m_dragging && (m_selected == a);
            DrawRing(dd, u, v, radius, color, thickness, RingSegments, !fullRing);
        }

        Float3 r = CameraRight;
        Float3 up = Cross(r, m_cameraForward);
        DrawRing(dd, r, up, Size * 1.0f, AxisColor(GizmoAxis.View, GizmoMode.Rotate), thickness,
            RingSegments, false);

        if (m_dragging)
        {
            DrawAngleGuide(dd, radius);
        }
    }

    private void DrawRing(DebugDraw dd, Float3 u, Float3 v, float radius, Color color,
        float thickness, int segments, bool cullBackHalf)
    {
        Float3 uN = Normalized(u);
        Float3 vN = Normalized(v);
        Float3 viewDir = ViewDir;
        Float3 prev = Position + (uN * radius);
        for (int i = 1; i <= segments; i++)
        {
            float t = (float)i / segments * 2.0f * System.MathF.PI;
            Float3 point = Position + (uN * (radius * System.MathF.Cos(t)))
                + (vN * (radius * System.MathF.Sin(t)));
            Float3 mid = (prev + point) * 0.5f;
            if (!cullBackHalf || (Dot(mid - Position, viewDir) <= 0.0f))
            {
                DrawThickLine(dd, prev, point, color, thickness);
            }

            prev = point;
        }
    }

    /// The start and current spokes of a rotate drag, with the angle in degrees beside it.
    private void DrawAngleGuide(DebugDraw dd, float radius)
    {
        Float3 startDir = (m_dragRotationU * System.MathF.Cos(m_dragStartAngle))
            + (m_dragRotationV * System.MathF.Sin(m_dragStartAngle));
        float current = m_dragStartAngle + m_currentAngleDelta;
        Float3 currentDir = (m_dragRotationU * System.MathF.Cos(current))
            + (m_dragRotationV * System.MathF.Sin(current));
        Color solid = new Color(1.0f, 1.0f, 0.4f, 1.0f);
        dd.DrawLine(Position, Position + (startDir * radius),
            new Color(1.0f, 1.0f, 0.4f, 0.35f), true);
        dd.DrawLine(Position, Position + (currentDir * radius), solid, true);

        int degrees = (int)(RadiansToDegrees(m_currentAngleDelta)
            + ((m_currentAngleDelta >= 0) ? 0.5f : -0.5f));
        dd.DrawText3D(Position + (currentDir * (radius * 1.15f)),
            string.Create(CultureInfo.InvariantCulture, $"{degrees}°"), solid);
    }
}
