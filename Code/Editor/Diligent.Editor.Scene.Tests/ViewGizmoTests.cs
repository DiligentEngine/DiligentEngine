using System.Globalization;
using Diligent.Core;
using Diligent.Editor.Camera;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene.Tests;

/// The orientation gizmo's pure parts: where the knobs sit for a camera, which one a click lands on,
/// the angles a knob snaps the camera to, and the labels and colours.
public class ViewGizmoTests
{
    /// The knobs sit where the axes point for the camera, drawn back to front.
    [Fact]
    public void TheKnobsSitWhereTheAxesPointDrawnBackToFront()
    {
        // Looking down -Z: X to the right, Y up, Z toward the viewer.
        EditorCamera cam = new EditorCamera
        {
            Yaw = 0.0f,
            Pitch = 0.0f,
        };

        ViewGizmoLayout layout = ViewGizmo.LayoutFor(cam.Right, cam.Up, cam.Forward, 1000.0f);
        Assert.True(layout.Center.X < 1000.0f);
        Assert.True(layout.Center.X > (1000.0f - (2.0f * ViewGizmo.Arm) - ViewGizmo.Knob
            - ViewGizmo.Margin - 1.0f));

        ViewGizmoPole x = layout.Poles[PoleOf(layout, new Float3(1, 0, 0))];
        ViewGizmoPole y = layout.Poles[PoleOf(layout, new Float3(0, 1, 0))];

        // X right of the centre; Y above it (screen Y runs down).
        Assert.True(Near(x.Screen.X, layout.Center.X + ViewGizmo.Arm));
        Assert.True(Near(x.Screen.Y, layout.Center.Y));
        Assert.True(Near(y.Screen.Y, layout.Center.Y - ViewGizmo.Arm));

        // -Z points away from the viewer (drawn first), +Z toward it (drawn last, over the rest).
        Assert.True(Near(layout.Poles[0].Axis.Z, -1.0f));
        Assert.True(Near(layout.Poles[5].Axis.Z, 1.0f));
        for (int i = 1; i < 6; i++)
        {
            Assert.True(layout.Poles[i - 1].Depth >= layout.Poles[i].Depth);
        }

        // Turned a quarter to look down -X, the camera's right is -Z, so +Z is on the left.
        cam.Yaw = System.MathF.PI * 0.5f;
        ViewGizmoLayout turned = ViewGizmo.LayoutFor(cam.Right, cam.Up, cam.Forward, 1000.0f);
        ViewGizmoPole z = turned.Poles[PoleOf(turned, new Float3(0, 0, 1))];
        Assert.True(Near(z.Screen.X, turned.Center.X - ViewGizmo.Arm));
    }

    /// A click lands on the front-most knob under it, and nowhere else.
    [Fact]
    public void AClickLandsOnTheFrontMostKnobUnderIt()
    {
        EditorCamera cam = new EditorCamera
        {
            Yaw = 0.0f,
            Pitch = 0.0f,
        };

        ViewGizmoLayout layout = ViewGizmo.LayoutFor(cam.Right, cam.Up, cam.Forward, 1000.0f);
        ViewGizmoPole x = layout.Poles[PoleOf(layout, new Float3(1, 0, 0))];

        int onX = ViewGizmo.Hit(layout, x.Screen.X + 3.0f, x.Screen.Y - 3.0f);
        Assert.True(onX >= 0);
        Assert.True(Near(layout.Poles[onX].Axis.X, 1.0f));

        // +Z and -Z share the centre seen down Z: the one pointing at the viewer wins.
        int onCentre = ViewGizmo.Hit(layout, layout.Center.X, layout.Center.Y);
        Assert.True(onCentre >= 0);
        Assert.True(Near(layout.Poles[onCentre].Axis.Z, 1.0f));

        // Between knobs, and far from the gizmo: nothing.
        Assert.Equal(-1, ViewGizmo.Hit(layout, layout.Center.X + (0.5f * ViewGizmo.Arm),
            layout.Center.Y - (0.5f * ViewGizmo.Arm)));
        Assert.Equal(-1, ViewGizmo.Hit(layout, 10.0f, 500.0f));
    }

    /// A knob snaps the camera to look along its axis, about the same pivot.
    [Fact]
    public void AKnobSnapsTheCameraAlongItsAxisAboutThePivot()
    {
        Float3[] sides =
        [
            new Float3(1, 0, 0), new Float3(-1, 0, 0),
            new Float3(0, 0, 1), new Float3(0, 0, -1),
        ];

        foreach (Float3 axis in sides)
        {
            EditorCamera cam = new EditorCamera
            {
                Position = new Float3(3.0f, 4.0f, 5.0f),
                Yaw = 0.3f,
                Pitch = -0.2f,
            };

            Float3 pivot = cam.Position + (cam.Forward * cam.FocusDistance);
            ViewGizmo.SnapAngles(axis, cam.Yaw, out float yaw, out float pitch);
            cam.TurnAboutPivot(yaw, pitch);

            // Looking from the knob's side toward the centre: forward is the negated axis.
            Float3 f = cam.Forward;
            Assert.True(Near(f.X, -axis.X) && Near(f.Y, 0.0f) && Near(f.Z, -axis.Z),
                string.Create(CultureInfo.InvariantCulture, $"axis ({axis.X}, {axis.Z})"));

            // The pivot stays.
            Float3 after = cam.Position + (cam.Forward * cam.FocusDistance);
            Assert.True(Near(after.X, pivot.X) && Near(after.Y, pivot.Y)
                && Near(after.Z, pivot.Z));
        }

        // Top: straight down, keeping the yaw; bottom: straight up.
        ViewGizmo.SnapAngles(new Float3(0, 1, 0), 0.7f, out float topYaw, out float topPitch);
        Assert.True(Near(topYaw, 0.7f));
        Assert.True(Near(topPitch, -ViewGizmo.StraightPitch));
        ViewGizmo.SnapAngles(new Float3(0, -1, 0), 0.7f, out _, out float bottomPitch);
        Assert.True(Near(bottomPitch, ViewGizmo.StraightPitch));
    }

    /// Knobs are labelled by axis, coloured by axis, the negatives dimmer.
    [Fact]
    public void KnobsAreLabelledAndColouredByAxisTheNegativesDimmer()
    {
        ViewGizmoPole x = new ViewGizmoPole
        {
            Axis = new Float3(1, 0, 0),
            Positive = true,
        };

        ViewGizmoPole minusY = new ViewGizmoPole
        {
            Axis = new Float3(0, -1, 0),
            Positive = false,
        };

        ViewGizmoPole y = new ViewGizmoPole
        {
            Axis = new Float3(0, 1, 0),
        };

        Assert.Equal("X", ViewGizmo.Label(x));
        Assert.Equal("-Y", ViewGizmo.Label(minusY));

        Color red = ViewGizmo.ColorOf(x, false);
        Assert.True(red.R > red.G);

        Color dimGreen = ViewGizmo.ColorOf(minusY, false);
        Assert.True(dimGreen.G > dimGreen.R);
        Assert.True(dimGreen.G < ViewGizmo.ColorOf(y, false).G);

        // Hovered: no dimmer.
        Assert.True(ViewGizmo.ColorOf(x, true).R >= red.R);
    }

    /// The centre switches the projection, unless a knob covers it.
    [Fact]
    public void TheCentreSwitchesTheProjectionUnlessAKnobCoversIt()
    {
        // Looking down -Z: the Z knobs sit on the centre, covering it.
        ViewGizmoLayout front = ViewGizmo.LayoutFor(new Float3(1, 0, 0), new Float3(0, 1, 0),
            new Float3(0, 0, -1), 800.0f);
        Assert.False(ViewGizmo.HitCentre(front, front.Center.X, front.Center.Y));

        // From above and to the side no knob is over the centre.
        Float3 forward = Normalized(new Float3(-1, -1, -1));
        Float3 right = Normalized(Cross(forward, new Float3(0, 1, 0)));
        Float3 up = Cross(right, forward);
        ViewGizmoLayout angled = ViewGizmo.LayoutFor(right, up, forward, 800.0f);
        Assert.True(ViewGizmo.HitCentre(angled, angled.Center.X, angled.Center.Y));
        Assert.False(ViewGizmo.HitCentre(angled, angled.Center.X + 20.0f,
            angled.Center.Y + 20.0f));
        Assert.Equal("Ortho", ViewGizmo.ProjectionLabel(true));
        Assert.Equal("Persp", ViewGizmo.ProjectionLabel(false));
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    private static int PoleOf(ViewGizmoLayout layout, Float3 axis)
    {
        for (int i = 0; i < 6; i++)
        {
            Float3 a = layout.Poles[i].Axis;
            if (Near(a.X, axis.X) && Near(a.Y, axis.Y) && Near(a.Z, axis.Z))
            {
                return i;
            }
        }

        return -1;
    }
}
