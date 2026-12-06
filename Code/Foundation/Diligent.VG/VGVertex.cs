using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG;

/// The vertex vector graphics tessellate into, carrying analytical antialiasing coverage.
///
/// The colour is a full FLOAT RGBA rather than four bytes. Packing it would only quantise to eight
/// bits for no GPU benefit, because the renderer's colour attribute is four floats and re-expands
/// immediately; the quantisation showed up as visible banding across gradients and antialiased
/// fringes.
///
/// One layout serves every pipeline but the analytic box (VGBoxVertex), and two pipelines read
/// some fields for another value; each has a named constructor so the write site says which (and
/// the shader names its input the same way):
/// - the box shadow (BoxShadow, vg_shadow.ps): TexCoord is the rounded box SDF operand q and
///   Coverage the corner radius in blur sigma units, negative for an inset shadow;
/// - a distance-field glyph's effect pass (Glyph, vg_df.ps): Effect is the edge shift and the
///   ramp width;
/// - a layer composite (LayerComposite, vg_layer.ps): Effect is the colour filter as offsets from
///   no filter, (1 - saturation, brightness - 1).
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct VGVertex
{
    /// The stride the renderer's vertex layout declares: 8 + 8 + 16 + 4 + 8.
    public const int SizeInBytes = 44;

    /// The UV a solid colour vertex uses: the middle of whatever is bound, so a solid draw samples
    /// one texel of a white texture rather than needing a separate pipeline.
    public const float SolidUV = 0.5f;

    /// In screen or world coordinates, depending on the transform in effect.
    public Float2 Position;

    /// The texture coordinate; the SDF operand for a box shadow.
    public Float2 TexCoord;

    public Color Color;

    /// Zero at a transparent fringe, one inside. What makes the edges smooth without
    /// multisampling. The signed corner radius for a box shadow.
    public float Coverage;

    /// Zero but for two pipelines. A distance-field glyph's effect pass (TextEffects), in the
    /// field's units (0.5 is the edge): X moves the edge outward, Y widens it into a soft ramp;
    /// either nonzero reads the field's true distance (alpha) instead of the multi-channel median.
    /// A layer composite: (1 - saturation, brightness - 1).
    public Float2 Effect;

    /// Opaque white at full coverage, as the Beef's field initialisers said. C# runs no
    /// constructor for `default`, where the colour would be transparent black and the coverage
    /// zero, so a vertex is always asked for with `new`.
    public VGVertex()
    {
        Position = Float2.Zero;
        TexCoord = Float2.Zero;
        Color = new Color(1, 1, 1, 1);
        Coverage = 1.0f;
        Effect = Float2.Zero;
    }

    public VGVertex(Float2 position, Float2 texCoord, Color color, float coverage = 1.0f)
    {
        Position = position;
        TexCoord = texCoord;
        Color = color;
        Coverage = coverage;
        Effect = Float2.Zero;
    }

    public VGVertex(float x, float y, float u, float v, Color color, float coverage = 1.0f)
        : this(new Float2(x, y), new Float2(u, v), color, coverage)
    {
    }

    public static VGVertex Solid(Float2 position, Color color, float coverage = 1.0f) =>
        new VGVertex(position, new Float2(SolidUV, SolidUV), color, coverage);

    public static VGVertex Solid(float x, float y, Color color, float coverage = 1.0f) =>
        new VGVertex(x, y, SolidUV, SolidUV, color, coverage);

    /// A box shadow's vertex (VGDrawMode.BoxShadow): `shadowOperand` is the rounded box SDF
    /// operand q = |p - c| - (halfSize - r) in blur sigma units, carried in TexCoord;
    /// `signedCornerRadius` is the corner radius r in sigma units, negative for an inset shadow,
    /// carried in Coverage.
    public static VGVertex BoxShadow(Float2 position, Float2 shadowOperand, Color color,
        float signedCornerRadius) =>
        new VGVertex(position, shadowOperand, color, signedCornerRadius);

    /// A distance-field glyph's vertex: `edgeShiftRamp`, carried in Effect, is X the edge's move
    /// outward and Y its ramp width, in field units (zeros for the plain glyph pass).
    public static VGVertex Glyph(Float2 position, Float2 uv, Color color, Float2 edgeShiftRamp)
    {
        VGVertex vertex = new VGVertex(position, uv, color, 1.0f)
        {
            Effect = edgeShiftRamp,
        };

        return vertex;
    }

    /// A layer composite's vertex (VGDrawMode.Layer): the colour filter rides Effect as offsets
    /// from no filter, (1 - saturation, brightness - 1), so a plain composite carries zeros.
    public static VGVertex LayerComposite(Float2 position, Float2 uv, Color tint, float saturation,
        float brightness)
    {
        VGVertex vertex = new VGVertex(position, uv, tint)
        {
            Effect = new Float2(1.0f - saturation, brightness - 1.0f),
        };

        return vertex;
    }
}
