using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG.Renderer;

/// One layer blur pass's uniforms (vg_blur.ps's VGBlur), in a VGUniforms sized slot.
///
/// Beef's `float[2]` pairs are Float2, which is the same two floats to the ABI and reads as the
/// vector each one is.
[StructLayout(LayoutKind.Sequential)]
public struct VGBlurUniforms
{
    /// One texel along the pass's axis, in texture coordinates.
    public Float2 Step = new Float2(0.0f, 0.0f);

    /// The content's extent in texture coordinates; the target may be larger.
    public Float2 Region = new Float2(1.0f, 1.0f);

    public float Sigma = 1.0f;

    /// Taps each side.
    public float Radius = 0.0f;

    public Float2 Unused = new Float2(0.0f, 0.0f);

    public VGBlurUniforms()
    {
    }
}
