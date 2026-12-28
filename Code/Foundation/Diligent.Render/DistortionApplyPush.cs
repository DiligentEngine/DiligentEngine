using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The distortion apply's constants: the view's rectangle of the images, in texture
/// coordinates, which a bent sample is kept inside so a split screen view never reads its
/// neighbour's picture.
[StructLayout(LayoutKind.Sequential)]
public struct DistortionApplyPush
{
    public Float2 ViewportMin = new Float2(0, 0);
    public Float2 ViewportMax = new Float2(1, 1);

    public DistortionApplyPush()
    {
    }
}
