using System.Runtime.InteropServices;
using Diligent.Core;

namespace Particles;

/// One ribbon vertex: a world position, a coordinate and a colour, already oriented toward the
/// camera by the extractor.
///
/// The trail path draws these as a plain triangle list. There is nothing to instance: the
/// geometry is per particle and already built.
[StructLayout(LayoutKind.Sequential)]
public struct TrailVertex
{
    public Float3 Position = new Float3(0.0f, 0.0f, 0.0f);
    public Float2 TexCoord = new Float2(0.0f, 0.0f);
    public Float4 Color = new Float4(1.0f, 1.0f, 1.0f, 1.0f);

    public TrailVertex()
    {
    }
}
