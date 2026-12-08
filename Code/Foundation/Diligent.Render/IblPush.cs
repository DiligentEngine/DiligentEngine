using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The environment builds' constants, laid out exactly as the shaders read them. One struct
/// serves every stage of the chain, each reading the fields it needs.
[StructLayout(LayoutKind.Sequential)]
public struct IblPush
{
    /// Which of the cube's six faces is being written.
    public int FaceIndex = 0;

    /// The sky mode, for the source stage.
    public int Mode = 0;

    /// The prefilter's roughness for this mip.
    public float Roughness = 0.0f;

    public float SkyIntensity = 1.0f;
    public Float3 SunDirection = new Float3(0, -1, 0);

    /// In degrees.
    public float SunAngularSize = 0.5f;

    public Float3 Horizon = new Float3(0, 0, 0);
    public float SunIntensity = 1.0f;
    public Float3 Zenith = new Float3(0, 0, 0);

    /// In radians, a yaw about +Y.
    public float SkyRotation = 0.0f;

    public Float3 Ground = new Float3(0, 0, 0);

    /// The analytic sky's haze.
    public float Turbidity = 3.0f;

    public IblPush()
    {
    }
}
