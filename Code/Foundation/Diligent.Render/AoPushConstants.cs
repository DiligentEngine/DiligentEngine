using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The ground truth estimator's constants.
[StructLayout(LayoutKind.Sequential)]
public struct GtaoPush
{
    public Float4x4 InvProj = Float4x4.Identity();
    public Float2 TexelSize = new Float2(0, 0);
    public float Radius = 0.5f;
    public float Intensity = 1.0f;

    /// The projection's vertical scale, which turns a world radius into a screen one.
    public float ProjScaleY = 1.0f;

    /// The frame, wrapped, which rotates the sampling pattern so the noise moves and the
    /// temporal resolve can average it away.
    public int FrameMod = 0;

    public int DebugMode = 0;

    /// One: the view rays are parallel, no divide by depth.
    public int Orthographic = 0;

    /// The horizon slices and the march steps per slice direction: the view's budget.
    public int Slices = 3;
    public int Steps = 6;

    /// The view's sub-rectangle in full-texture uv (split screen).
    public Float2 VpMin = new Float2(0, 0);
    public Float2 VpSize = new Float2(1, 1);

    public GtaoPush()
    {
    }
}

/// What AO may cost in one view (a quality level's tier): SSAO's kernel samples (1 to 16, the
/// kernel's size), GTAO's slices and steps. The defaults are the full budgets.
public struct AoBudget
{
    public uint SsaoSamples = 16;
    public uint GtaoSlices = 3;
    public uint GtaoSteps = 6;

    public AoBudget()
    {
    }

    public AoBudget(uint ssaoSamples, uint gtaoSlices, uint gtaoSteps)
    {
        SsaoSamples = ssaoSamples;
        GtaoSlices = gtaoSlices;
        GtaoSteps = gtaoSteps;
    }
}

/// The screen space estimator's constants.
[StructLayout(LayoutKind.Sequential)]
public struct SsaoPush
{
    public Float4x4 InvProj = Float4x4.Identity();
    public Float2 TexelSize = new Float2(0, 0);

    /// The projection's own jitter, so the back projection matches the jittered depth it is
    /// reading rather than landing half a pixel off.
    public Float2 Jitter = new Float2(0, 0);

    /// The view's sub-rectangle in full-texture uv (split screen).
    public Float2 VpMin = new Float2(0, 0);
    public Float2 VpSize = new Float2(1, 1);

    public float ProjXX = 1.0f;
    public float ProjYY = 1.0f;
    public float Radius = 0.5f;
    public float Intensity = 1.0f;
    public float Bias = 0.05f;
    public int SampleCount = 16;
    public int DebugMode = 0;

    /// One: the view rays are parallel, no divide by depth.
    public int Orthographic = 0;

    public SsaoPush()
    {
    }
}

/// The bilateral blur's constants: a direction, so the same shader runs across and then down.
[StructLayout(LayoutKind.Sequential)]
public struct AoBlurPush
{
    public Float2 Direction = new Float2(0, 0);
    public Float2 TexelSize = new Float2(0, 0);

    /// The view's sub-rectangle in full-texture uv: taps stay inside it (split screen).
    public Float2 VpMin = new Float2(0, 0);
    public Float2 VpSize = new Float2(1, 1);

    /// How sharply the blur stops at a depth discontinuity, which is what keeps occlusion
    /// from bleeding across an edge.
    public float DepthSigma = 120.0f;

    public float Pad0 = 0.0f;
    public float Pad1 = 0.0f;
    public float Pad2 = 0.0f;

    public AoBlurPush()
    {
    }
}

/// The composite's constants.
[StructLayout(LayoutKind.Sequential)]
public struct AoApplyPush
{
    public float Strength = 1.0f;

    /// One where the occlusion has to be sampled with its vertical coordinate flipped: the
    /// fullscreen passes store it mirrored against the scene on a backend that flips clip
    /// space.
    public float FlipAoY = 0.0f;

    public float Pad1 = 0.0f;
    public float Pad2 = 0.0f;

    public AoApplyPush()
    {
    }
}
