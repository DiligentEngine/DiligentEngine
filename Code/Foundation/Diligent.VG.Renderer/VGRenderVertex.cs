using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG.Renderer;

/// The vertex the vector graphics shader reads.
///
/// The colour passes through UNCONVERTED. Vertex colours are authored in sRGB and the vertex
/// shader does the single decode to linear; converting here as well would decode twice.
///
/// The fields keep VGVertex's names; two pipelines read TexCoord, Coverage and Effect for other
/// values (VGVertex's comment and named constructors list them, and each fragment shader names its
/// inputs for its own meaning).
///
/// Byte for byte what VGVertex is, and still its own type: this is the UPLOAD layout the vertex
/// declaration describes, so a change to VGVertex or to the maths types under it shows up here as
/// a size mismatch the suite catches rather than as a silently reinterpreted buffer.
[StructLayout(LayoutKind.Sequential)]
public struct VGRenderVertex
{
    /// The stride the vertex layout declares: 8 + 8 + 16 + 4 + 8.
    public const int SizeInBytes = 44;

    public Float2 Position;

    /// The SDF operand for a box shadow.
    public Float2 TexCoord;

    public Color Color;

    /// The signed corner radius for a box shadow.
    public float Coverage;

    /// A glyph's edge shift and ramp; a layer's colour filter (VGVertex.Effect).
    public Float2 Effect;

    public VGRenderVertex()
    {
        Position = new Float2(0, 0);
        TexCoord = new Float2(0, 0);
        Color = new Color(1, 1, 1, 1);
        Coverage = 1.0f;
        Effect = new Float2(0, 0);
    }

    public VGRenderVertex(VGVertex vertex)
    {
        Position = vertex.Position;
        TexCoord = vertex.TexCoord;
        Color = vertex.Color;
        Coverage = vertex.Coverage;
        Effect = vertex.Effect;
    }
}
