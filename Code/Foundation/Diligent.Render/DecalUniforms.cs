using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// One decal's constants, laid out exactly as the shader reads them.
[StructLayout(LayoutKind.Sequential)]
public struct DecalUniforms
{
    /// The box's world transform, whose scale is the box's size. It projects along its own
    /// forward axis.
    public Float4x4 World = Float4x4.Identity();

    /// World into the box's own space, which is where the clip happens.
    public Float4x4 InvWorld = Float4x4.Identity();

    /// Screen and depth back into world, for THIS view and its jitter.
    public Float4x4 InvViewProj = Float4x4.Identity();

    public Float4 Color = new Float4(1, 1, 1, 1);

    /// One over the full target's size.
    public Float2 InvTargetSize = new Float2(0, 0);

    /// The cosine of the angle fade's start, and of its end.
    public float FadeStartCos = 1.0f;

    public float FadeEndCos = 0.0f;

    /// The vertical correction for the interpolant: one on Vulkan, minus one on a target that
    /// flips clip space.
    public float YFlip = 1.0f;

    public float Pad0 = 0.0f;
    public float Pad1 = 0.0f;
    public float Pad2 = 0.0f;

    public DecalUniforms()
    {
    }
}
