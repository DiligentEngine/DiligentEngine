using StbTrueType;
using MsdfGen;

using static StbTrueType.StbTrueTypeNative;
using static MsdfGen.MsdfGenNative;

namespace Diligent.Fonts.DistanceField.Baker;

/// Turns a stb_truetype glyph outline into an msdfgen shape.
internal static unsafe class GlyphShape
{
    /// Builds the outline for one glyph, in NATIVE font units.
    ///
    /// Y is not negated. Negating it reverses every contour's winding, and msdfgen reads winding
    /// as inside against outside, so a flipped shape fills the whole cell instead of the glyph.
    /// The Y-up outline to Y-down atlas mapping is done in the PROJECTION and the row flip on
    /// readback, never here.
    ///
    /// Returns false when the glyph has no outline, which is a blank such as a space, and is the
    /// caller's cue to record an advance-only region.
    ///
    /// Edges go in WHITE, which is a placeholder: msdf_edge_coloring_by_distance overwrites every
    /// colour before generation, and that assignment is what makes a multi-channel field
    /// reconstruct sharp corners.
    public static bool Build(stbtt_fontinfo* info, int glyphIndex, msdf_Shape shape)
    {
        stbtt_vertex* vertices = null;
        int count = stbtt_GetGlyphShape(info, glyphIndex, &vertices);
        if ((count <= 0) || (vertices is null))
        {
            return false;
        }

        try
        {
            msdf_Contour contour = default;
            double cursorX = 0;
            double cursorY = 0;

            for (int i = 0; i < count; i++)
            {
                stbtt_vertex vertex = vertices[i];
                double x = vertex.x;
                double y = vertex.y;

                switch ((STBTT_v)vertex.type)
                {
                    case STBTT_v.STBTT_vmove:
                        contour = msdf_shape_add_contour(shape);
                        break;

                    case STBTT_v.STBTT_vline:
                        if (!contour.IsNull)
                        {
                            msdf_contour_add_linear_edge(contour, cursorX, cursorY, x, y,
                                msdf_EdgeColor.White);
                        }

                        break;

                    case STBTT_v.STBTT_vcurve:
                        if (!contour.IsNull)
                        {
                            msdf_contour_add_quadratic_edge(contour, cursorX, cursorY, vertex.cx,
                                vertex.cy, x, y, msdf_EdgeColor.White);
                        }

                        break;

                    case STBTT_v.STBTT_vcubic:
                        if (!contour.IsNull)
                        {
                            msdf_contour_add_cubic_edge(contour, cursorX, cursorY, vertex.cx,
                                vertex.cy, vertex.cx1, vertex.cy1, x, y, msdf_EdgeColor.White);
                        }

                        break;

                    default:
                        break;
                }

                cursorX = x;
                cursorY = y;
            }

            return msdf_shape_contour_count(shape) > 0;
        }
        finally
        {
            stbtt_FreeShape(info, vertices);
        }
    }
}
