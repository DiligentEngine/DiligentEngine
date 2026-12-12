using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// One of the orientation gizmo's six knobs: a world axis, where its knob sits on screen, and how
/// far it points away from the viewer (into the screen is positive).
public struct ViewGizmoPole
{
    public Float3 Axis = Float3.Zero;
    public bool Positive = true;
    public Float2 Screen = new Float2(0, 0);
    public float Depth;

    public ViewGizmoPole()
    {
    }
}

/// The six knobs for one camera, around the gizmo's centre, ordered back to front: draw in order,
/// hit-test in reverse.
public sealed class ViewGizmoLayout
{
    public Float2 Center = new Float2(0, 0);

    /// SIX, always: the Beef's was a fixed size array in a struct, which C# has only as an inline
    /// array; a layout is a small object here and its knobs its own array.
    public ViewGizmoPole[] Poles { get; } = new ViewGizmoPole[6];
}

/// The scene view's orientation gizmo, top right: the axis tripod turning with the camera, a click
/// on a knob turning the camera about its pivot to look along that axis, and a click on the centre
/// switching the view between perspective and orthographic. The pure parts, testable without a
/// viewport; the page draws them and routes the click.
public static class ViewGizmo
{
    /// Pixels from the centre to a knob.
    public const float Arm = 34.0f;

    /// A knob's side, in pixels.
    public const float Knob = 18.0f;

    /// From the viewport's right edge.
    public const float Margin = 12.0f;

    /// From the top edge, below the frame rate readout's line.
    public const float Top = 28.0f;

    /// A top or bottom view looks straight down or up.
    public const float StraightPitch = 1.5707963f;

    /// The centre's side, in pixels: the projection toggle.
    public const float Centre = 10.0f;

    /// Where the knobs sit for a camera whose basis is `right`, `up`, `forward`, in a viewport
    /// `viewportWidth` pixels wide: each axis seen along the view, as the tripod shows it.
    public static ViewGizmoLayout LayoutFor(Float3 right, Float3 up, Float3 forward,
        float viewportWidth) =>
        LayoutAround(right, up, forward,
            new Float2(viewportWidth - Margin - Arm - (0.5f * Knob), Top + Arm + (0.5f * Knob)));

    /// The knobs around `center` (the HUD's widget, its own middle).
    public static ViewGizmoLayout LayoutAround(Float3 right, Float3 up, Float3 forward,
        Float2 center)
    {
        ViewGizmoLayout layout = new ViewGizmoLayout
        {
            Center = center,
        };

        Float3[] axes =
        [
            new Float3(1, 0, 0), new Float3(0, 1, 0), new Float3(0, 0, 1),
            new Float3(-1, 0, 0), new Float3(0, -1, 0), new Float3(0, 0, -1),
        ];

        for (int i = 0; i < 6; i++)
        {
            layout.Poles[i] = new ViewGizmoPole
            {
                Axis = axes[i],
                Positive = i < 3,

                // Screen Y runs down.
                Screen = new Float2(layout.Center.X + (Dot(axes[i], right) * Arm),
                    layout.Center.Y - (Dot(axes[i], up) * Arm)),
                Depth = Dot(axes[i], forward),
            };
        }

        // Back to front: the knob pointing furthest into the screen first.
        for (int i = 1; i < 6; i++)
        {
            for (int j = i; (j > 0) && (layout.Poles[j].Depth > layout.Poles[j - 1].Depth); j--)
            {
                (layout.Poles[j - 1], layout.Poles[j]) = (layout.Poles[j], layout.Poles[j - 1]);
            }
        }

        return layout;
    }

    /// The knob under pixel (x, y), the front-most where two overlap; -1 when none.
    public static int Hit(ViewGizmoLayout layout, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(layout);

        float half = 0.5f * Knob;
        for (int i = 5; i >= 0; i--)
        {
            Float2 c = layout.Poles[i].Screen;
            if ((x >= (c.X - half)) && (x <= (c.X + half)) && (y >= (c.Y - half))
                && (y <= (c.Y + half)))
            {
                return i;
            }
        }

        return -1;
    }

    /// Whether pixel (x, y) is on the centre, and no knob covers it: a knob is hit first.
    public static bool HitCentre(ViewGizmoLayout layout, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(layout);

        float half = 0.5f * Centre;
        return (Hit(layout, x, y) < 0) && (x >= (layout.Center.X - half))
            && (x <= (layout.Center.X + half)) && (y >= (layout.Center.Y - half))
            && (y <= (layout.Center.Y + half));
    }

    /// What the centre says the view is.
    public static string ProjectionLabel(bool orthographic) => orthographic ? "Ortho" : "Persp";

    /// The camera angles that look along `axis` from its side toward the centre: +X looks down -X
    /// (yaw 90 degrees), +Z down -Z (yaw 0). Y keeps `currentYaw` and looks straight down from +Y,
    /// up from -Y.
    public static void SnapAngles(Float3 axis, float currentYaw, out float yaw, out float pitch)
    {
        if ((axis.Y > 0.5f) || (axis.Y < -0.5f))
        {
            yaw = currentYaw;
            pitch = (axis.Y > 0.0f) ? -StraightPitch : StraightPitch;
            return;
        }

        // Forward is -axis: (-cos(p) sin(y), sin(p), -cos(p) cos(y)) at pitch nought.
        yaw = System.MathF.Atan2(axis.X, axis.Z);
        pitch = 0.0f;
    }

    /// The knob's label: "X", "-Y" and so on.
    public static string Label(ViewGizmoPole pole)
    {
        string[] positive = ["X", "Y", "Z"];
        string[] negative = ["-X", "-Y", "-Z"];
        return pole.Positive ? positive[AxisIndex(pole)] : negative[AxisIndex(pole)];
    }

    /// The scene's origin axis colours (red X, green Y, blue Z), the negative knobs dimmer;
    /// `hovered` brightens a knob under the pointer.
    public static Color ColorOf(ViewGizmoPole pole, bool hovered)
    {
        Color[] axes =
        [
            new Color(0.9f, 0.2f, 0.2f, 1.0f),
            new Color(0.2f, 0.9f, 0.2f, 1.0f),
            new Color(0.2f, 0.4f, 0.95f, 1.0f),
        ];

        Color c = axes[AxisIndex(pole)];
        float scale = (pole.Positive ? 1.0f : 0.45f) * (hovered ? 1.25f : 1.0f);
        return new Color(System.Math.Min(1.0f, c.R * scale),
            System.Math.Min(1.0f, c.G * scale), System.Math.Min(1.0f, c.B * scale), 1.0f);
    }

    private static int AxisIndex(ViewGizmoPole pole) =>
        (pole.Axis.X != 0.0f) ? 0 : ((pole.Axis.Y != 0.0f) ? 1 : 2);
}
