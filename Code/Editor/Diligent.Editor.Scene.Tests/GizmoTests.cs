using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.Tests.GizmoFixture;

namespace Diligent.Editor.Scene.Tests;

/// The gizmo's geometry: ray distances, hover priorities, and the three drag kinds.
public class GizmoTests
{
    [Fact]
    public void RayAxisRayRingAndRayPointDistances()
    {
        GizmoRay onAxis = RayThrough(new Float3(0.5f, 0.0f, 0.0f));
        Assert.True(Near(TransformGizmo.RayAxisDistance(onAxis, Float3.Zero,
            new Float3(1, 0, 0), 1.0f), 0.0f));

        GizmoRay offAxis = RayThrough(new Float3(0.5f, 0.5f, 0.0f));
        Assert.True(Near(TransformGizmo.RayAxisDistance(offAxis, Float3.Zero,
            new Float3(1, 0, 0), 1.0f), 0.5f, 0.05f));

        // Past the axis end the segment is clamped, so the distance grows.
        GizmoRay past = RayThrough(new Float3(2.0f, 0.0f, 0.0f));
        Assert.True(Near(TransformGizmo.RayAxisDistance(past, Float3.Zero, new Float3(1, 0, 0),
            1.0f), 1.0f, 0.05f));

        Assert.True(Near(TransformGizmo.RayRingDistance(
            RayThrough(new Float3(0.8f, 0.0f, 0.0f)), Float3.Zero, new Float3(0, 0, 1), 0.8f,
            out Float3 hit), 0.0f));
        Assert.True(Near(hit.X, 0.8f));

        // A ring plane behind the ray is unreachable.
        GizmoRay away = new GizmoRay(CamPos, new Float3(0.0f, 0.0f, 1.0f));
        Assert.Equal(float.MaxValue, TransformGizmo.RayRingDistance(away, Float3.Zero,
            new Float3(0, 0, 1), 0.8f, out _));

        Assert.True(Near(TransformGizmo.RayPointDistance(RayThrough(Float3.Zero), Float3.Zero),
            0.0f));
    }

    [Fact]
    public void HoverPicksWithPrioritiesAndGrazingDisables()
    {
        TransformGizmo g = MakeGizmo();

        Assert.Equal(GizmoAxis.View, g.UpdateHover(RayThrough(Float3.Zero), GizmoMode.Translate));
        Assert.Equal(GizmoAxis.X,
            g.UpdateHover(RayThrough(new Float3(0.7f, 0.0f, 0.0f)), GizmoMode.Translate));
        Assert.Equal(GizmoAxis.Y,
            g.UpdateHover(RayThrough(new Float3(0.0f, 0.7f, 0.0f)), GizmoMode.Translate));

        // The XY plane quad beats the axes that bound it.
        Assert.Equal(GizmoAxis.PlaneZ,
            g.UpdateHover(RayThrough(new Float3(0.4f, 0.4f, 0.0f)), GizmoMode.Translate));

        // Z points straight at the camera: end on, disabled; the planes containing it are edge on.
        Assert.False(g.IsAxisEnabled(GizmoAxis.Z, GizmoMode.Translate));
        Assert.True(g.IsAxisEnabled(GizmoAxis.X, GizmoMode.Translate));
        Assert.False(g.IsAxisEnabled(GizmoAxis.PlaneX, GizmoMode.Translate));
        Assert.False(g.IsAxisEnabled(GizmoAxis.PlaneY, GizmoMode.Translate));
        Assert.True(g.IsAxisEnabled(GizmoAxis.PlaneZ, GizmoMode.Translate));

        Assert.Equal(GizmoAxis.None,
            g.UpdateHover(RayThrough(new Float3(3.0f, 3.0f, 0.0f)), GizmoMode.Translate));

        // Rotate: the Z ring at 45 degrees, the view ring at radius 1.
        Assert.Equal(GizmoAxis.Z,
            g.UpdateHover(RayThrough(new Float3(0.566f, 0.566f, 0.0f)), GizmoMode.Rotate));
        Assert.Equal(GizmoAxis.View,
            g.UpdateHover(RayThrough(new Float3(0.0f, 1.0f, 0.0f)), GizmoMode.Rotate));
    }

    [Fact]
    public void TranslateDragAlongAnAxisOnAPlaneAndSnapped()
    {
        TransformGizmo g = MakeGizmo();

        Assert.Equal(GizmoAxis.X,
            g.UpdateHover(RayThrough(new Float3(0.7f, 0.0f, 0.0f)), GizmoMode.Translate));
        Assert.True(g.BeginDrag(RayThrough(new Float3(0.7f, 0.0f, 0.0f)), GizmoMode.Translate));

        Float3 delta = g.UpdateTranslateDrag(RayThrough(new Float3(1.9f, 0.0f, 0.0f)));
        Assert.True(Near(delta.X, 1.2f));
        Assert.True(Near(delta.Y, 0.0f));
        Assert.True(Near(delta.Z, 0.0f));

        // Snapped to the unit.
        delta = g.UpdateTranslateDrag(RayThrough(new Float3(1.9f, 0.0f, 0.0f)), true);
        Assert.True(Near(delta.X, 1.0f));
        g.EndDrag();

        Assert.Equal(GizmoAxis.PlaneZ,
            g.UpdateHover(RayThrough(new Float3(0.4f, 0.4f, 0.0f)), GizmoMode.Translate));
        Assert.True(g.BeginDrag(RayThrough(new Float3(0.4f, 0.4f, 0.0f)), GizmoMode.Translate));
        delta = g.UpdateTranslateDrag(RayThrough(new Float3(1.4f, 0.9f, 0.0f)));
        Assert.True(Near(delta.X, 1.0f, 0.02f));
        Assert.True(Near(delta.Y, 0.5f, 0.02f));
        g.EndDrag();
    }

    [Fact]
    public void RotateDragMeasuresTheAngleOnTheCapturedPlaneAndUnwrapsTheSeam()
    {
        TransformGizmo g = MakeGizmo();

        Float3 at45 = new Float3(0.566f, 0.566f, 0.0f);
        Assert.Equal(GizmoAxis.Z, g.UpdateHover(RayThrough(at45), GizmoMode.Rotate));
        Assert.True(g.BeginDrag(RayThrough(at45), GizmoMode.Rotate));

        RotateDelta d = g.UpdateRotateDrag(RayThrough(new Float3(-0.566f, 0.566f, 0.0f)));
        Assert.True(Near(System.Math.Abs(d.Axis.Z), 1.0f));
        Assert.True(Near(System.Math.Abs(d.Angle), System.MathF.PI * 0.5f));

        float a170 = DegreesToRadians(170.0f);
        d = g.UpdateRotateDrag(RayThrough(new Float3(0.8f * System.MathF.Cos(a170),
            0.8f * System.MathF.Sin(a170), 0.0f)));
        float before = d.Angle;

        float a190 = DegreesToRadians(190.0f);
        d = g.UpdateRotateDrag(RayThrough(new Float3(0.8f * System.MathF.Cos(a190),
            0.8f * System.MathF.Sin(a190), 0.0f)));

        // Continuous across the seam.
        Assert.True(System.Math.Abs(System.Math.Abs(d.Angle) - System.Math.Abs(before))
            < DegreesToRadians(45.0f));

        float a100 = DegreesToRadians(100.0f);
        d = g.UpdateRotateDrag(RayThrough(new Float3(0.8f * System.MathF.Cos(a100),
            0.8f * System.MathF.Sin(a100), 0.0f)), true);
        float snapped = System.Math.Abs(RadiansToDegrees(d.Angle));
        float remainder = snapped - (System.MathF.Round(snapped / 15.0f) * 15.0f);
        Assert.True(System.Math.Abs(remainder) < 0.1f);
        g.EndDrag();
    }

    [Fact]
    public void ScaleDragReturnsPerAxisAndUniformDeltas()
    {
        TransformGizmo g = MakeGizmo();

        Assert.Equal(GizmoAxis.X,
            g.UpdateHover(RayThrough(new Float3(0.7f, 0.0f, 0.0f)), GizmoMode.Scale));
        Assert.True(g.BeginDrag(RayThrough(new Float3(0.7f, 0.0f, 0.0f)), GizmoMode.Scale));

        // Delta over size (1).
        Float3 d = g.UpdateScaleDrag(RayThrough(new Float3(1.7f, 0.0f, 0.0f)));
        Assert.True(Near(d.X, 1.0f, 0.02f));
        Assert.True(Near(d.Y, 0.0f));
        g.EndDrag();

        Assert.Equal(GizmoAxis.View, g.UpdateHover(RayThrough(Float3.Zero), GizmoMode.Scale));
        Assert.True(g.BeginDrag(RayThrough(Float3.Zero), GizmoMode.Scale));
        d = g.UpdateScaleDrag(RayThrough(new Float3(0.5f, 0.5f, 0.0f)));
        Assert.True(Near(d.X, d.Y, 0.001f));
        Assert.True(Near(d.Y, d.Z, 0.001f));
        Assert.True(d.X > 0.1f);
        g.EndDrag();
    }

    [Fact]
    public void DrawingEmitsHandlesForEveryMode()
    {
        TransformGizmo g = MakeGizmo();
        Diligent.Render.DebugDraw dd = new Diligent.Render.DebugDraw();

        g.Draw(dd, GizmoMode.Translate);
        Assert.True(dd.HasAnyDraws);
        dd.Clear();
        g.Draw(dd, GizmoMode.Rotate);
        Assert.True(dd.HasAnyDraws);
        dd.Clear();
        g.Draw(dd, GizmoMode.Scale);
        Assert.True(dd.HasAnyDraws);

        // A rotate drag adds the angle guide and its readout.
        dd.Clear();
        Float3 at45 = new Float3(0.566f, 0.566f, 0.0f);
        Assert.Equal(GizmoAxis.Z, g.UpdateHover(RayThrough(at45), GizmoMode.Rotate));
        Assert.True(g.BeginDrag(RayThrough(at45), GizmoMode.Rotate));
        _ = g.UpdateRotateDrag(RayThrough(new Float3(-0.566f, 0.566f, 0.0f)));
        g.Draw(dd, GizmoMode.Rotate);
        Assert.Equal(1, dd.TextCommands3D.Length);
        g.EndDrag();
    }

    /// Under an orthographic view 12 m tall the gizmo keeps one size at every depth: half the
    /// height times the ratio, near or far, and hidden behind the camera as in perspective.
    [Fact]
    public void UnderAnOrthographicViewItKeepsOneSizeAtEveryDepth()
    {
        float near = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, new Float3(0, 0, 8),
            0.3f, 12.0f);
        float far = TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, new Float3(0, 0, -90),
            0.3f, 12.0f);
        Assert.True(Near(near, 0.5f * 12.0f * 0.3f));
        Assert.True(Near(far, near));
        Assert.True(TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, new Float3(0, 0, 11),
            0.3f, 12.0f) <= 0.0f);

        // In perspective it grows with depth.
        Assert.True(TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, new Float3(0, 0, -90))
            > TransformGizmo.ScreenScale(CamPos, CamFwd, 1.0472f, new Float3(0, 0, 8)));
    }
}
