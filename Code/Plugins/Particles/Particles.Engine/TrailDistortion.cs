using System.Runtime.InteropServices;
using Diligent.Core;

namespace Particles;

/// A distorting ribbon's settings, one per draw, read through the draw's second vertex stream
/// at the instance rate of its single instance: what particletrail_distortion.vs.hlsl takes at
/// TEXCOORD3.
[StructLayout(LayoutKind.Sequential)]
public struct TrailDistortion
{
    public float Strength;

    /// How far the offset map has slid, kept within one repeat.
    public Float2 Slid = new Float2(0, 0);

    public float Pad0;

    public TrailDistortion()
    {
    }
}
