using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// One text or screen debug vertex: a position in pixels or in the world, a coordinate into
/// the font's atlas, and a packed colour.
[StructLayout(LayoutKind.Sequential)]
public struct DebugTextVertex
{
    public Float3 Position = new Float3(0, 0, 0);
    public Float2 Uv = new Float2(0, 0);
    public uint Color = 0xFFFFFFFF;

    public DebugTextVertex()
    {
    }

    public DebugTextVertex(Float3 position, Float2 uv, uint color)
    {
        Position = position;
        Uv = uv;
        Color = color;
    }
}
