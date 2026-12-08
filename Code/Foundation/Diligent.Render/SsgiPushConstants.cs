using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The trace's constants, laid out exactly as the shader reads them.
[StructLayout(LayoutKind.Sequential)]
public struct SsgiPush
{
    public Float4x4 InvProj = Float4x4.Identity();

    /// This view's sub rectangle, in texture coordinates: a split screen view traces in its
    /// own local space while sampling the whole texture.
    public Float2 VpMin = new Float2(0, 0);

    public Float2 VpSize = new Float2(1, 1);
    public Float2 Jitter = new Float2(0, 0);
    public float ProjXX = 1.0f;
    public float ProjYY = 1.0f;
    public float Thickness = 0.6f;
    public float Radius = 3.0f;
    public int MaxSteps = 24;
    public int RayCount = 2;

    /// The sign of the vertical axis in the shader's coordinate conversions, which differs
    /// between the backends.
    public float YSign = -1.0f;

    /// Rotates the trace's noise, so a still camera converges under the temporal blend.
    public uint FrameIndex = 0;

    public float MaxRadiance = 4.0f;
    public float Pad0 = 0.0f;

    public SsgiPush()
    {
    }
}

/// The radiance prefilter's constants.
[StructLayout(LayoutKind.Sequential)]
public struct SsgiDownPush
{
    public Float2 SrcTexelSize = new Float2(0, 0);
    public Float2 Pad0 = new Float2(0, 0);

    public SsgiDownPush()
    {
    }
}

/// The spatial denoise's constants.
[StructLayout(LayoutKind.Sequential)]
public struct SsgiBlurPush
{
    public Float2 TexelSize = new Float2(0, 0);
    public float DepthSigma = 0.05f;

    /// Tap spacing in pixels: one before the accumulate, 1, 2, 4 and 8 after it.
    public float Step = 1.0f;

    public Float4x4 InvProj = Float4x4.Identity();
    public Float2 VpMin = new Float2(0, 0);
    public Float2 VpSize = new Float2(1, 1);
    public float YSign = -1.0f;
    public float Pad1 = 0.0f;

    public SsgiBlurPush()
    {
    }
}

/// The resolve's constants.
[StructLayout(LayoutKind.Sequential)]
public struct SsgiResolvePush
{
    public Float2 VpMin = new Float2(0, 0);
    public Float2 VpSize = new Float2(1, 1);
    public Float2 TexelSize = new Float2(0, 0);
    public float BlendFactor = 0.92f;
    public float HistoryValid = 0.0f;
    public float VarianceGamma = 1.5f;
    public float MotionScale = 24.0f;
    public int TemporalOn = 1;
    public int Debug = 0;

    /// One writes the accumulated bounce (rgb and the hit share), the denoise's input, rather
    /// than the composite.
    public int OutputAccum = 0;

    public float Intensity = 1.0f;

    /// HLSL starts a float4 on a 16 byte boundary, and Float4 here is only 4 byte aligned, so
    /// the pad keeps these offsets the shader's (a shifted read scrambled the sky term). The
    /// shader declares the same two pads (_pad0, _pad1), so both sides list each member.
    public float Pad0 = 0.0f;

    public float Pad1 = 0.0f;

    /// The rows of the camera's world rotation, taking a view space normal to world space.
    ///
    /// An `[InlineArray]`, as the Beef's `Float4[3]` was: a C# struct cannot hold a fixed array
    /// any other way, and the layout contract needs the three rows inline.
    public ViewToWorldRows ViewToWorld;

    /// The flat ambient fill.
    public Float3 SkyAmbient = Float3.Zero;

    /// The SH sky's multiplier (the view's IBL diffuse). Nought is the rule for no SH sky bound:
    /// the shader then adds the flat fill alone, as the forward does.
    public float ShSkyDimmer = 0.0f;

    public SsgiResolvePush()
    {
    }

    [InlineArray(3)]
    public struct ViewToWorldRows
    {
        private Float4 m_element;
    }
}
