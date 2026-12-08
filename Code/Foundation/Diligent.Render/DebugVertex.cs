using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Render;

/// One world space debug vertex: a position and a packed colour.
///
/// The colour's RED is in the LOW byte, which is what a normalised byte vertex attribute reads as
/// the first component.
[StructLayout(LayoutKind.Sequential)]
public struct DebugVertex
{
    public Float3 Position = new Float3(0, 0, 0);
    public uint Color = 0xFFFFFFFF;

    public DebugVertex()
    {
    }

    public DebugVertex(Float3 position, uint color)
    {
        Position = position;
        Color = color;
    }
}
