using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// What the debug geometry pushes, mirroring debug_geom.vs.hlsl's GeomPush: the view's matrix.
[StructLayout(LayoutKind.Sequential)]
public struct DebugGeomPush
{
    public Float4x4 ViewProj = Float4x4.Identity();

    public DebugGeomPush()
    {
    }
}

/// What the debug screen overlay pushes, mirroring debug_screen.vs.hlsl's ScreenPush: one over
/// the viewport's size, padded to 16 bytes.
[StructLayout(LayoutKind.Sequential)]
public struct DebugScreenPush
{
    public Float2 InvSize = new Float2(0, 0);
    public Float2 Pad = new Float2(0, 0);

    public DebugScreenPush()
    {
    }
}
