using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// The sprites' view block, mirroring sprite.vs.hlsl's SpriteView: the view's two matrices.
[StructLayout(LayoutKind.Sequential)]
public struct GpuSpriteView
{
    public Float4x4 ViewProj;
    public Float4x4 View;
}
