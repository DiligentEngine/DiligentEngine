namespace Diligent.VG.Renderer;

using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.VG;

/// A layer's colour filter pass's uniform (vg_color.ps's VGColor), in a VGUniforms-sized slot:
/// the matrix's rows (each output channel's weights on r, g, b, and its offset) and the blend
/// space, which tells the shader to encode a linear target's colour before the matrix.
[StructLayout(LayoutKind.Sequential)]
public struct VGColorUniforms
{
    public Float4 Red;
    public Float4 Green;
    public Float4 Blue;

    /// 1: the target holds encoded values (an Encoded canvas), 0: linear.
    public float BlendSpace;

    /// A float3 here would break WGSL's 16 byte alignment for it.
    public float Pad;
    public Float2 Unused;

    public VGColorUniforms(VGColorMatrix matrix, float blendSpace)
    {
        Red = matrix.Red;
        Green = matrix.Green;
        Blue = matrix.Blue;
        BlendSpace = blendSpace;
        Pad = 0.0f;
        Unused = new Float2(0.0f, 0.0f);
    }
}
