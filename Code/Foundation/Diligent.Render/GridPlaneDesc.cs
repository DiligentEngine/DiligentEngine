using Diligent.Core;

namespace Diligent.Render;

/// A grid drawn on a plane by a shader (the editor's ground grid): a square `Extent` metres across
/// each way from `Origin`, on the plane spanned by the unit axes `AxisU` and `AxisV`.
///
/// Lines fall at whole multiples of `Spacing` along each axis in WORLD coordinates, so the square
/// can follow the camera without the lines swimming, every tenth one heavier; `Blend` (nought to
/// one) fades the finest lines out and the next decade's in as the camera climbs. It fades out
/// toward `FadeDistance` from `CameraPosition`, and is depth tested against the scene. The two
/// lines through the world origin take their axis's colour.
public struct GridPlaneDesc
{
    public Float3 Origin = Float3.Zero;
    public float Extent = 100.0f;
    public Float3 AxisU = new Float3(1.0f, 0.0f, 0.0f);
    public float Spacing = 1.0f;
    public Float3 AxisV = new Float3(0.0f, 0.0f, 1.0f);
    public float Blend = 0.0f;
    public Float3 CameraPosition = Float3.Zero;
    public float FadeDistance = 100.0f;

    public GridPlaneDesc()
    {
    }
}
