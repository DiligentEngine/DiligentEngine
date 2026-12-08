using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// What the sky shader reads: enough to rebuild the world ray through each pixel, and the sun
/// to draw on it.
[StructLayout(LayoutKind.Sequential)]
public struct SkyUniform
{
    public Float4x4 InvViewProj = Float4x4.Identity();

    /// Last frame's, which the camera motion vectors are the difference against.
    public Float4x4 PrevViewProj = Float4x4.Identity();

    /// The eye in world space.
    public Float3 CameraPos = new Float3(0, 0, 0);

    /// The DISPLAY ONLY background multiplier: the environment's own intensity is baked into
    /// the cube, so this never touches the lighting.
    public float BackgroundIntensity = 1.0f;

    /// The direction to the sun.
    public Float3 SunDirection = new Float3(0, 1, 0);
    public float SunAngularSizeDegrees = 0.5f;
    public Float3 SunColor = new Float3(1, 1, 1);
    public float SunIntensity = 1.0f;

    /// This frame's NDC jitter.
    public Float2 Jitter = new Float2(0, 0);

    /// Last frame's, which the reprojection undoes.
    public Float2 PrevJitter = new Float2(0, 0);

    /// The scene NDC's Y sign, which the reconstructed ray's vertical axis is multiplied by: a
    /// backend that flips clip space presents the ray mirrored (minus one), and this mirrors it
    /// back; one on Vulkan.
    public float SceneYSign = 1.0f;

    public float Pad0 = 0.0f;
    public float Pad1 = 0.0f;
    public float Pad2 = 0.0f;

    public SkyUniform()
    {
    }
}
