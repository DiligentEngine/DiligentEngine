using System;
using System.Runtime.InteropServices;

namespace MsdfGen;

/*
 * msdfgen - multi-channel signed distance field generator.
 *
 * Source: https://github.com/Chlumsky/msdfgen
 * Version: 1.12.0
 * License: MIT (msdfgen/LICENSE.txt)
 *
 * msdfgen is C++ and ships no C API at this version, so msdfgen-c/ wraps the core surface a font
 * atlas baker needs and this binds that wrapper.
 *
 * SCOPE: msdfgen-core. The ext/ half (FreeType, TinyXML, PNG, SVG) is neither built nor wrapped:
 * a caller has its own font loading and image IO, and pulling those in would bring three
 * dependencies with them. So a caller supplies the outline itself, as contours of edges.
 */

/// A shape: contours of edges, in whatever units the outline came in. OWNS its contours.
///
/// Typed rather than a raw `void*`, which is what the Beef's `typealias` was: a shape, a contour
/// and a bitmap are all pointers, and handing one to a call that wants another is a crash rather
/// than an error.
[StructLayout(LayoutKind.Sequential)]
public readonly struct msdf_Shape(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

/// A contour inside a shape. Owned by that shape and invalid once it is destroyed.
///
/// WINDING DECIDES INSIDE FROM OUTSIDE. In a Y up space an outer contour is CLOCKWISE and a hole
/// is counter clockwise, which is the direction TrueType outlines already come in. Wound the
/// other way a shape becomes its own cutout: the field inverts, the interior goes negative, and a
/// glyph renders as a hole in a filled cell. Nothing reports this; `msdf_contour_winding` is how
/// to check, and `msdf_shape_orient_contours` is how to fix input whose winding cannot be
/// trusted.
[StructLayout(LayoutKind.Sequential)]
public readonly struct msdf_Contour(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

/// A float bitmap of a channel count fixed when it was created.
[StructLayout(LayoutKind.Sequential)]
public readonly struct msdf_Bitmap(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

/// Which channels an edge contributes to.
///
/// Three channels are what let a distance field reconstruct a sharp corner: at a corner two
/// channels disagree, and the median of the three picks the right side. WHITE is all three, which
/// is what an edge starts as before colouring.
public enum msdf_EdgeColor
{
    Black = 0,
    Red = 1,
    Green = 2,
    Yellow = 3,
    Blue = 4,
    Magenta = 5,
    Cyan = 6,
    White = 7,
}

/// The error correction pass over a generated MSDF.
public enum msdf_ErrorCorrectionMode
{
    Disabled = 0,

    /// Corrects every discontinuity, whether or not it damages an edge.
    Indiscriminate = 1,

    /// Corrects artifacts only where doing so leaves edges and corners intact.
    EdgePriority = 2,

    /// Corrects artifacts at edges and nowhere else.
    EdgeOnly = 3,
}

/// Whether the corrector computes the true shape distance at a suspected artifact. Checking is
/// much slower and much more certain.
public enum msdf_DistanceCheckMode
{
    Never = 0,
    AtEdge = 1,
    Always = 2,
}

/// Which points an outline fills, from its winding number there. TrueType's is Nonzero.
public enum msdf_FillRule
{
    Nonzero = 0,
    Odd = 1,
    Positive = 2,
    Negative = 3,
}

/// How shape coordinates map to pixels, and how shape distances map to the [0, 1] the field
/// stores.
///
/// The RANGE is in SHAPE units, not pixels. A caller wanting N pixels of spread divides N by the
/// scale it is projecting with; passing pixels straight in is the usual cause of a field that
/// looks flat or clips at the glyph edge.
///
/// A `default` one is all zeroes, which is a degenerate transform rather than an identity: use
/// the constructor, which is also what computes the range from its half width.
[StructLayout(LayoutKind.Sequential)]
public struct msdf_Transform
{
    public double ScaleX;
    public double ScaleY;
    public double TranslateX;
    public double TranslateY;
    public double RangeLower;
    public double RangeUpper;

    /// A symmetric range about zero, which is what a glyph field wants.
    public msdf_Transform(double scaleX, double scaleY, double translateX, double translateY,
        double range)
    {
        ScaleX = scaleX;
        ScaleY = scaleY;
        TranslateX = translateX;
        TranslateY = translateY;
        RangeLower = -range * 0.5;
        RangeUpper = range * 0.5;
    }
}

/// Generator configuration.
///
/// A default constructed one is NOT msdfgen's defaults: it is zeroed, which means no overlap
/// support and no error correction. Use `Default` for the library's own.
[StructLayout(LayoutKind.Sequential)]
public struct msdf_Config
{
    /// Handles contours that overlap with the same winding. Costs time; turn it off only for
    /// shapes known not to have any.
    public int OverlapSupport;
    public msdf_ErrorCorrectionMode ErrorCorrectionMode;
    public msdf_DistanceCheckMode DistanceCheckMode;
    public double MinDeviationRatio;
    public double MinImproveRatio;

    /// msdfgen's own defaults, read from the library rather than restated here: they are its
    /// numbers to change, not ours.
    public static msdf_Config Default => MsdfGenNative.msdf_config_default();
}

public static unsafe partial class MsdfGenNative
{
    private const string LibraryName = "msdfgen-c";

    // ---- shape -----------------------------------------------------------------------

    [LibraryImport(LibraryName)]
    public static partial msdf_Config msdf_config_default();

    [LibraryImport(LibraryName)]
    public static partial msdf_Shape msdf_shape_create();

    [LibraryImport(LibraryName)]
    public static partial void msdf_shape_destroy(msdf_Shape shape);

    /// Appends a contour and returns it. Owned by the shape.
    [LibraryImport(LibraryName)]
    public static partial msdf_Contour msdf_shape_add_contour(msdf_Shape shape);

    /// Whether the shape's Y axis points DOWN. Font outlines are Y up, so this stays false for
    /// them; setting it swaps what msdfgen reads as inside and outside, which fills the whole
    /// cell.
    [LibraryImport(LibraryName)]
    public static partial void msdf_shape_set_inverse_y_axis(msdf_Shape shape,
        int inverseYAxis);

    [LibraryImport(LibraryName)]
    public static partial int msdf_shape_get_inverse_y_axis(msdf_Shape shape);

    /// Merges adjacent collinear edges and splits a contour that is a single edge. MUST run
    /// before colouring or generating: an unnormalised shape colours inconsistently.
    [LibraryImport(LibraryName)]
    public static partial void msdf_shape_normalize(msdf_Shape shape);

    /// Whether the contours are closed and consistent.
    [LibraryImport(LibraryName)]
    public static partial int msdf_shape_validate(msdf_Shape shape);

    /// Makes outer contours wind one way and holes the other, for input whose winding cannot be
    /// trusted.
    [LibraryImport(LibraryName)]
    public static partial void msdf_shape_orient_contours(msdf_Shape shape);

    /// The bounding box, in shape units.
    [LibraryImport(LibraryName)]
    public static partial void msdf_shape_bound(msdf_Shape shape, double* left, double* bottom,
        double* right, double* top);

    [LibraryImport(LibraryName)]
    public static partial int msdf_shape_edge_count(msdf_Shape shape);

    [LibraryImport(LibraryName)]
    public static partial int msdf_shape_contour_count(msdf_Shape shape);

    // ---- contour ---------------------------------------------------------------------

    [LibraryImport(LibraryName)]
    public static partial void msdf_contour_add_linear_edge(msdf_Contour contour, double x0,
        double y0, double x1, double y1, msdf_EdgeColor color);

    [LibraryImport(LibraryName)]
    public static partial void msdf_contour_add_quadratic_edge(msdf_Contour contour, double x0,
        double y0, double cx, double cy, double x1, double y1, msdf_EdgeColor color);

    [LibraryImport(LibraryName)]
    public static partial void msdf_contour_add_cubic_edge(msdf_Contour contour, double x0,
        double y0, double c1x, double c1y, double c2x, double c2y, double x1, double y1,
        msdf_EdgeColor color);

    [LibraryImport(LibraryName)]
    public static partial int msdf_contour_edge_count(msdf_Contour contour);

    /// Plus or minus one depending on which way the contour turns; zero for an empty one. A hole
    /// must wind the opposite way to the outline that contains it.
    [LibraryImport(LibraryName)]
    public static partial int msdf_contour_winding(msdf_Contour contour);

    [LibraryImport(LibraryName)]
    public static partial void msdf_contour_reverse(msdf_Contour contour);

    // ---- edge colouring --------------------------------------------------------------

    /// Assigns each edge a channel so a corner is where two channels disagree.
    ///
    /// MUST run before generating an MSDF or MTSDF; the single channel generators ignore colour
    /// entirely. The angle threshold decides what counts as a corner, and 3.0 radians is
    /// msdfgen's usual choice.
    [LibraryImport(LibraryName)]
    public static partial void msdf_edge_coloring_simple(msdf_Shape shape, double angleThreshold,
        ulong seed);

    /// Better where many corners sit close together, at more cost.
    [LibraryImport(LibraryName)]
    public static partial void msdf_edge_coloring_ink_trap(msdf_Shape shape,
        double angleThreshold, ulong seed);

    /// The most careful of the three, and the slowest.
    [LibraryImport(LibraryName)]
    public static partial void msdf_edge_coloring_by_distance(msdf_Shape shape,
        double angleThreshold, ulong seed);

    // ---- bitmap ----------------------------------------------------------------------

    /// A float bitmap. The channel count is fixed by what the generators take: 1 for SDF and
    /// PSDF, 3 for MSDF, 4 for MTSDF. Any other count returns null rather than allocating
    /// something no generator will accept.
    [LibraryImport(LibraryName)]
    public static partial msdf_Bitmap msdf_bitmap_create(int width, int height, int channels);

    [LibraryImport(LibraryName)]
    public static partial void msdf_bitmap_destroy(msdf_Bitmap bitmap);

    [LibraryImport(LibraryName)]
    public static partial int msdf_bitmap_width(msdf_Bitmap bitmap);

    [LibraryImport(LibraryName)]
    public static partial int msdf_bitmap_height(msdf_Bitmap bitmap);

    [LibraryImport(LibraryName)]
    public static partial int msdf_bitmap_channels(msdf_Bitmap bitmap);

    /// The pixels, row major, one float per channel. ROW ZERO IS THE BOTTOM: msdfgen's bitmaps
    /// are Y up, so a top down atlas flips while copying out.
    [LibraryImport(LibraryName)]
    public static partial float* msdf_bitmap_data(msdf_Bitmap bitmap);

    // ---- generation ------------------------------------------------------------------

    // Each returns zero, having touched nothing, when the bitmap's channel count does not match.
    // `config` may be null for msdfgen's defaults.

    [LibraryImport(LibraryName)]
    public static partial int msdf_generate_sdf(msdf_Bitmap output, msdf_Shape shape,
        msdf_Transform* transform, msdf_Config* config);

    [LibraryImport(LibraryName)]
    public static partial int msdf_generate_psdf(msdf_Bitmap output, msdf_Shape shape,
        msdf_Transform* transform, msdf_Config* config);

    /// Edge colours must be assigned first.
    [LibraryImport(LibraryName)]
    public static partial int msdf_generate_msdf(msdf_Bitmap output, msdf_Shape shape,
        msdf_Transform* transform, msdf_Config* config);

    /// MSDF with the true distance in alpha. Edge colours must be assigned first.
    [LibraryImport(LibraryName)]
    public static partial int msdf_generate_mtsdf(msdf_Bitmap output, msdf_Shape shape,
        msdf_Transform* transform, msdf_Config* config);

    /// Sets the sign of every pixel of a generated field (1, 3 or 4 channels) from the shape's
    /// own fill, by scanline: a contour that crosses itself, which overlap support does not
    /// cover, leaves pixels of the wrong sign without it. msdfgen's own order for an unresolved
    /// shape is generate with correction disabled, this, then msdf_error_correction with distance
    /// checking off.
    [LibraryImport(LibraryName)]
    public static partial int msdf_distance_sign_correction(msdf_Bitmap output, msdf_Shape shape,
        msdf_Transform* transform, msdf_FillRule fillRule);

    /// The error correction pass over a generated MSDF or MTSDF (3 or 4 channels), on its own.
    [LibraryImport(LibraryName)]
    public static partial int msdf_error_correction(msdf_Bitmap output, msdf_Shape shape,
        msdf_Transform* transform, msdf_Config* config);
}
