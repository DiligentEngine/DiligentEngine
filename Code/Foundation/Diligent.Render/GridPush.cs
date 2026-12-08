using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The shader grid's push block, mirroring debug_grid.hlsli's GridPush: the view matrix,
/// then four float4s.
[StructLayout(LayoutKind.Sequential)]
public struct GridPush
{
    public Float4x4 ViewProj = Float4x4.Identity();

    /// The quad's centre on the plane, and its half size in metres.
    public Float4 OriginExtent = new Float4(0, 0, 0, 0);

    /// The plane's first axis, and the finest line spacing in metres.
    public Float4 AxisUSpacing = new Float4(0, 0, 0, 0);

    /// The plane's second axis, and how far toward the next decade.
    public Float4 AxisVBlend = new Float4(0, 0, 0, 0);

    /// The camera, and the distance the grid has faded out by.
    public Float4 CameraFade = new Float4(0, 0, 0, 0);

    public GridPush()
    {
    }
}
