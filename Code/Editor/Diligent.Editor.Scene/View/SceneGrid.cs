using Diligent.Core;

namespace Diligent.Editor.Scene;

/// The plane the scene grid lies on, through the world origin.
public enum GridPlane : byte
{
    /// The ground, the default.
    XZ,

    /// Facing Z.
    XY,

    /// Facing X.
    YZ,
}

/// A plane's two in plane axes and its normal: unit, right handed (U cross V is the normal).
public struct GridPlaneAxes
{
    public Float3 U = Float3.Zero;
    public Float3 V = Float3.Zero;
    public Float3 Normal = Float3.Zero;

    public GridPlaneAxes()
    {
    }

    public GridPlaneAxes(Float3 u, Float3 v, Float3 normal)
    {
        U = u;
        V = v;
        Normal = normal;
    }
}

/// The finest line spacing for a camera's distance from the plane, a power of ten (10 m up shows
/// 1 m cells, 100 m up 10 m cells), and how far (nought to one) the camera is toward the next
/// decade, across which the finest lines fade out and the next decade's in.
public struct GridSpacing
{
    public float Spacing = 1.0f;
    public float Blend;

    public GridSpacing()
    {
    }
}

/// The scene grid's pure parts: its plane's axes, its spacing for the camera, and how far it
/// reaches. The page draws it (the shader grid, or debug lines to compare).
public static class SceneGrid
{
    /// The finest cell is a tenth of the distance.
    private const float CellsPerDistance = 0.1f;

    /// A centimetre: no finer, however close.
    private const float Finest = 0.01f;

    public static GridPlaneAxes AxesOf(GridPlane plane) => plane switch
    {
        GridPlane.XY => new GridPlaneAxes(new Float3(1, 0, 0), new Float3(0, 1, 0),
            new Float3(0, 0, 1)),
        GridPlane.YZ => new GridPlaneAxes(new Float3(0, 1, 0), new Float3(0, 0, 1),
            new Float3(1, 0, 0)),
        _ => new GridPlaneAxes(new Float3(0, 0, 1), new Float3(1, 0, 0), new Float3(0, 1, 0)),
    };

    public static GridSpacing SpacingFor(float distance)
    {
        float target = System.Math.Max(Finest,
            System.Math.Max(distance, 0.0f) * CellsPerDistance);
        float decades = System.MathF.Log10(target);
        float whole = System.MathF.Floor(decades);
        return new GridSpacing
        {
            Spacing = System.MathF.Pow(10.0f, whole),
            Blend = System.Math.Clamp(decades - whole, 0.0f, 1.0f),
        };
    }

    /// How far from the camera the grid reaches before it has faded out: broad near the plane (a
    /// level seen from a person's height), growing as the camera climbs, inside the editor camera's
    /// far plane.
    public static float FadeDistance(float distance) =>
        System.Math.Clamp(60.0f + (25.0f * System.Math.Max(distance, 0.0f)), 60.0f, 900.0f);
}
