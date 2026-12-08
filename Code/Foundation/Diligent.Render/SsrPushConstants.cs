using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The trace's constants, laid out exactly as the shader reads them.
[StructLayout(LayoutKind.Sequential)]
public struct SsrPush
{
    public Float4x4 InvProj = Float4x4.Identity();

    /// This view's sub rectangle, in texture coordinates: a split screen view traces in its
    /// own local space while sampling the whole texture.
    public Float2 VpMin = new Float2(0, 0);

    public Float2 VpSize = new Float2(1, 1);
    public Float2 Jitter = new Float2(0, 0);
    public float ProjXX = 1.0f;
    public float ProjYY = 1.0f;
    public float Thickness = 0.5f;
    public float Intensity = 1.0f;
    public float EdgeFade = 0.1f;
    public float RoughCutoff = 0.6f;
    public int MaxSteps = 96;

    /// The sign of the vertical axis in the shader's coordinate conversions, which differs
    /// between the backends: minus one on Vulkan, one on a target that flips clip space. Mirrors
    /// the forward view's ShadowUvYSign.
    public float YSign = -1.0f;

    public int Debug = 0;
    public float Glossy = 1.0f;

    public SsrPush()
    {
    }
}

/// The resolve's constants.
[StructLayout(LayoutKind.Sequential)]
public struct SsrResolvePush
{
    public Float2 VpMin = new Float2(0, 0);
    public Float2 VpSize = new Float2(1, 1);
    public Float2 TexelSize = new Float2(0, 0);
    public float BlendFactor = 0.88f;
    public float HistoryValid = 0.0f;
    public float VarianceGamma = 1.0f;
    public float MotionScale = 24.0f;
    public int TemporalOn = 1;
    public int Debug = 0;
    public float GhostReject = 6.0f;

    public SsrResolvePush()
    {
    }
}
