using System;
using Xunit;

using static MsdfGen.MsdfGenNative;

namespace MsdfGen.Tests;

/// Drives the binding against the real msdfgen, on outlines built by hand.
///
/// No font is needed: a shape is contours of edges, which is exactly what this builds. A square
/// is the fixture that makes a distance field checkable by arithmetic rather than by eye, because
/// the signed distance at the centre of a square of known size IS known, and the sign at a corner
/// of the cell is known too.
///
/// What the suite is really for is the two things the Beef's comments warn about at length and
/// which nothing in the library reports: the WINDING that decides inside from outside, and the
/// RANGE being in shape units rather than pixels. Both are asserted here, so a baker that gets
/// them wrong fails in this file rather than by rendering a glyph as a hole.
public unsafe class BindingTests
{
    /// A square from (4,4) to (28,32) in a 32x32 shape space, wound CLOCKWISE, which is what a
    /// Y up outer contour is and the direction TrueType outlines already come in.
    private const double Left = 4.0;
    private const double Bottom = 4.0;
    private const double Right = 28.0;
    private const double Top = 32.0;

    [Fact]
    public void TheLibrarysOwnDefaultsAreReadFromIt()
    {
        msdf_Config config = msdf_Config.Default;

        // msdfgen's defaults, not ours: what matters is that they are not the zeroed struct a
        // `default` would give, which would mean no overlap support and no error correction.
        Assert.NotEqual(msdf_ErrorCorrectionMode.Disabled, config.ErrorCorrectionMode);
        Assert.True(config.MinDeviationRatio > 0.0, $"deviation ratio {config.MinDeviationRatio}");

        msdf_Config zeroed = default;
        Assert.Equal(msdf_ErrorCorrectionMode.Disabled, zeroed.ErrorCorrectionMode);
        Assert.Equal(0.0, zeroed.MinDeviationRatio);
    }

    /// The transform's constructor turns a range WIDTH into the symmetric bounds msdfgen stores,
    /// which is the arithmetic a caller would otherwise get wrong by a factor of two.
    [Fact]
    public void TheTransformsRangeIsSymmetricAboutZero()
    {
        msdf_Transform transform = new msdf_Transform(2.0, 3.0, 10.0, 20.0, 8.0);

        Assert.Equal(2.0, transform.ScaleX);
        Assert.Equal(3.0, transform.ScaleY);
        Assert.Equal(10.0, transform.TranslateX);
        Assert.Equal(20.0, transform.TranslateY);
        Assert.Equal(-4.0, transform.RangeLower);
        Assert.Equal(4.0, transform.RangeUpper);

        // And a default one is degenerate rather than an identity, which is why the constructor
        // exists.
        msdf_Transform zeroed = default;
        Assert.Equal(0.0, zeroed.ScaleX);
        Assert.Equal(0.0, zeroed.RangeUpper);
    }

    [Fact]
    public void AShapeReportsItsContoursEdgesAndBounds()
    {
        msdf_Shape shape = msdf_shape_create();
        Assert.False(shape.IsNull);
        try
        {
            Assert.Equal(0, msdf_shape_contour_count(shape));
            Assert.Equal(0, msdf_shape_edge_count(shape));

            AddSquare(shape, Left, Bottom, Right, Top, clockwise: true);

            Assert.Equal(1, msdf_shape_contour_count(shape));
            Assert.Equal(4, msdf_shape_edge_count(shape));

            // Font outlines are Y up, so this stays false: setting it swaps inside and outside.
            Assert.Equal(0, msdf_shape_get_inverse_y_axis(shape));
            msdf_shape_set_inverse_y_axis(shape, 1);
            Assert.NotEqual(0, msdf_shape_get_inverse_y_axis(shape));
            msdf_shape_set_inverse_y_axis(shape, 0);

            msdf_shape_normalize(shape);
            Assert.NotEqual(0, msdf_shape_validate(shape));

            double left = 0;
            double bottom = 0;
            double right = 0;
            double top = 0;
            msdf_shape_bound(shape, &left, &bottom, &right, &top);
            Assert.Equal(Left, left, 6);
            Assert.Equal(Bottom, bottom, 6);
            Assert.Equal(Right, right, 6);
            Assert.Equal(Top, top, 6);
        }
        finally
        {
            msdf_shape_destroy(shape);
        }
    }

    /// WINDING DECIDES INSIDE FROM OUTSIDE, and nothing in the library reports getting it wrong.
    /// This is the case that pins it: the same square wound each way, and the sign at the centre
    /// flips.
    [Fact]
    public void WindingDecidesInsideFromOutside()
    {
        float clockwiseCentre = CentreOfSdf(clockwise: true);
        float counterCentre = CentreOfSdf(clockwise: false);

        // Clockwise in a Y up space is an OUTER contour, so the centre is inside: above the 0.5
        // the field stores for the edge itself.
        Assert.True(clockwiseCentre > 0.5f,
            $"a clockwise square's centre read {clockwiseCentre}, which is not inside");

        // Wound the other way the shape is its own cutout and the centre goes outside, which is
        // the glyph-as-a-hole a baker sees when it gets this wrong.
        Assert.True(counterCentre < 0.5f,
            $"a counter clockwise square's centre read {counterCentre}, which is not outside");
    }

    /// The winding is readable and reversible, which is how a caller fixes input it cannot
    /// trust rather than guessing.
    [Fact]
    public void AContoursWindingIsReadableAndReversible()
    {
        msdf_Shape shape = msdf_shape_create();
        try
        {
            msdf_Contour contour = msdf_shape_add_contour(shape);
            Assert.False(contour.IsNull);

            // Empty, so it turns neither way.
            Assert.Equal(0, msdf_contour_winding(contour));

            AddSquareTo(contour, Left, Bottom, Right, Top, clockwise: true);
            Assert.Equal(4, msdf_contour_edge_count(contour));

            int clockwise = msdf_contour_winding(contour);
            Assert.NotEqual(0, clockwise);

            msdf_contour_reverse(contour);
            Assert.Equal(-clockwise, msdf_contour_winding(contour));

            // orient_contours puts a lone contour back to an outer one, whichever way it was
            // built, which is the call for input whose winding cannot be trusted.
            msdf_shape_orient_contours(shape);
            Assert.Equal(clockwise, msdf_contour_winding(contour));
        }
        finally
        {
            msdf_shape_destroy(shape);
        }
    }

    [Fact]
    public void ABitmapReportsItsSizeAndRefusesAChannelCountNoGeneratorTakes()
    {
        msdf_Bitmap one = msdf_bitmap_create(8, 4, 1);
        try
        {
            Assert.False(one.IsNull);
            Assert.Equal(8, msdf_bitmap_width(one));
            Assert.Equal(4, msdf_bitmap_height(one));
            Assert.Equal(1, msdf_bitmap_channels(one));
            Assert.True(msdf_bitmap_data(one) != null);
        }
        finally
        {
            msdf_bitmap_destroy(one);
        }

        // 1, 3 and 4 are the counts the generators take; anything else comes back null rather
        // than allocating something no generator will accept.
        foreach (int channels in (int[])[1, 3, 4])
        {
            msdf_Bitmap ok = msdf_bitmap_create(4, 4, channels);
            Assert.False(ok.IsNull);
            Assert.Equal(channels, msdf_bitmap_channels(ok));
            msdf_bitmap_destroy(ok);
        }

        foreach (int channels in (int[])[0, 2, 5])
        {
            Assert.True(msdf_bitmap_create(4, 4, channels).IsNull,
                $"{channels} channels was allocated");
        }
    }

    /// All four generators, each into a bitmap of the channel count it wants, and each refusing
    /// the wrong one without touching it.
    [Theory]
    [InlineData(1, "sdf")]
    [InlineData(1, "psdf")]
    [InlineData(3, "msdf")]
    [InlineData(4, "mtsdf")]
    public void EveryGeneratorFillsItsOwnChannelCountAndRefusesOthers(int channels, string which)
    {
        const int Size = 32;

        msdf_Shape shape = msdf_shape_create();
        try
        {
            AddSquare(shape, Left, Bottom, Right, Top, clockwise: true);
            msdf_shape_normalize(shape);

            // The multi-channel generators need colours assigned; the single channel ones
            // ignore them.
            msdf_edge_coloring_simple(shape, 3.0, 0);

            // A 32 unit shape into 32 pixels is scale 1, and a range of 8 SHAPE units is 8
            // pixels of spread at that scale. Passing a pixel count straight in is what makes a
            // field look flat.
            msdf_Transform transform = new msdf_Transform(1.0, 1.0, 0.0, 0.0, 8.0);
            msdf_Config config = msdf_Config.Default;

            msdf_Bitmap right = msdf_bitmap_create(Size, Size, channels);
            try
            {
                Assert.NotEqual(0, Generate(which, right, shape, &transform, &config));

                float* pixels = msdf_bitmap_data(right);

                // The centre of the square is inside, so above the 0.5 the edge reads.
                float centre = Median(pixels, Size, channels, Size / 2, Size / 2, which);
                Assert.True(centre > 0.5f, $"{which} centre {centre}");

                // The bottom left of the CELL is outside the square, which starts at 4.
                float corner = Median(pixels, Size, channels, 0, 0, which);
                Assert.True(corner < 0.5f, $"{which} corner {corner}");
            }
            finally
            {
                msdf_bitmap_destroy(right);
            }

            // A bitmap of the wrong channel count is refused, and nothing in it is touched.
            int wrong = channels == 1 ? 3 : 1;
            msdf_Bitmap mismatched = msdf_bitmap_create(Size, Size, wrong);
            try
            {
                float* before = msdf_bitmap_data(mismatched);
                before[0] = 12.5f;

                Assert.Equal(0, Generate(which, mismatched, shape, &transform, &config));
                Assert.Equal(12.5f, before[0]);
            }
            finally
            {
                msdf_bitmap_destroy(mismatched);
            }
        }
        finally
        {
            msdf_shape_destroy(shape);
        }
    }

    /// Sign correction sets each pixel's inside or outside from the shape's own fill: a centre
    /// pixel flipped to outside reads inside again, a corner flipped to inside reads outside, for
    /// a single channel field and a multi-channel one alike. Error correction takes the
    /// multi-channel fields alone.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void SignCorrectionPutsEachPixelOnTheSideTheShapeFills(int channels)
    {
        const int Size = 32;

        msdf_Shape shape = msdf_shape_create();
        msdf_Bitmap bitmap = msdf_bitmap_create(Size, Size, channels);
        try
        {
            AddSquare(shape, Left, Bottom, Right, Top, clockwise: true);
            msdf_shape_normalize(shape);
            msdf_edge_coloring_simple(shape, 3.0, 0);
            msdf_Transform transform = new msdf_Transform(1.0, 1.0, 0.0, 0.0, 8.0);
            msdf_Config config = msdf_Config.Default;
            Assert.NotEqual(0, Generate(channels switch { 1 => "sdf", 3 => "msdf", _ => "mtsdf" },
                bitmap, shape, &transform, &config));

            float* pixels = msdf_bitmap_data(bitmap);
            float* centre = pixels + ((((Size / 2) * Size) + (Size / 2)) * channels);
            float* corner = pixels;
            for (int c = 0; c < channels; c++)
            {
                centre[c] = 0.1f;
                corner[c] = 0.9f;
            }

            Assert.NotEqual(0, msdf_distance_sign_correction(bitmap, shape, &transform,
                msdf_FillRule.Nonzero));
            Assert.True(Median(pixels, Size, channels, Size / 2, Size / 2, "") > 0.5f);
            Assert.True(Median(pixels, Size, channels, 0, 0, "") < 0.5f);

            int corrected = msdf_error_correction(bitmap, shape, &transform, &config);
            Assert.Equal(channels == 1 ? 0 : 1, corrected);
        }
        finally
        {
            msdf_bitmap_destroy(bitmap);
            msdf_shape_destroy(shape);
        }
    }

    /// A null config means msdfgen's own defaults, which is the documented shorthand and the one
    /// a caller is most likely to use.
    [Fact]
    public void ANullConfigMeansTheLibrarysDefaults()
    {
        const int Size = 16;

        msdf_Shape shape = msdf_shape_create();
        msdf_Bitmap bitmap = msdf_bitmap_create(Size, Size, 1);
        try
        {
            AddSquare(shape, 2.0, 2.0, 14.0, 14.0, clockwise: true);
            msdf_shape_normalize(shape);

            msdf_Transform transform = new msdf_Transform(1.0, 1.0, 0.0, 0.0, 4.0);
            Assert.NotEqual(0, msdf_generate_sdf(bitmap, shape, &transform, null));

            float* pixels = msdf_bitmap_data(bitmap);
            Assert.True(pixels[(8 * Size) + 8] > 0.5f, "the centre was not inside");
        }
        finally
        {
            msdf_bitmap_destroy(bitmap);
            msdf_shape_destroy(shape);
        }
    }

    /// Quadratic and cubic edges are accepted and counted, which is what a real glyph outline is
    /// made of once it leaves a font.
    [Fact]
    public void CurvedEdgesAreAcceptedAndCounted()
    {
        msdf_Shape shape = msdf_shape_create();
        try
        {
            msdf_Contour contour = msdf_shape_add_contour(shape);
            msdf_contour_add_linear_edge(contour, 0, 0, 10, 0, msdf_EdgeColor.White);
            msdf_contour_add_quadratic_edge(contour, 10, 0, 15, 5, 10, 10,
                msdf_EdgeColor.White);
            msdf_contour_add_cubic_edge(contour, 10, 10, 7, 14, 3, 14, 0, 10,
                msdf_EdgeColor.White);
            msdf_contour_add_linear_edge(contour, 0, 10, 0, 0, msdf_EdgeColor.White);

            Assert.Equal(4, msdf_contour_edge_count(contour));
            Assert.Equal(4, msdf_shape_edge_count(shape));

            msdf_shape_normalize(shape);
            Assert.NotEqual(0, msdf_shape_validate(shape));

            // The curves push the bound past the straight edges' 10.
            double left = 0;
            double bottom = 0;
            double right = 0;
            double top = 0;
            msdf_shape_bound(shape, &left, &bottom, &right, &top);
            Assert.True(right > 10.0, $"right bound {right} ignored the quadratic");
            Assert.True(top > 10.0, $"top bound {top} ignored the cubic");
        }
        finally
        {
            msdf_shape_destroy(shape);
        }
    }

    /// All three colourings run and leave a shape every generator still accepts. Which edge gets
    /// which channel is msdfgen's business; that the call is wired right is this binding's.
    [Fact]
    public void EveryEdgeColouringLeavesAGeneratableShape()
    {
        Action<msdf_Shape>[] colourings =
        [
            s => msdf_edge_coloring_simple(s, 3.0, 0),
            s => msdf_edge_coloring_ink_trap(s, 3.0, 0),
            s => msdf_edge_coloring_by_distance(s, 3.0, 0),
        ];

        foreach (Action<msdf_Shape> colour in colourings)
        {
            msdf_Shape shape = msdf_shape_create();
            msdf_Bitmap bitmap = msdf_bitmap_create(16, 16, 3);
            try
            {
                AddSquare(shape, 2.0, 2.0, 14.0, 14.0, clockwise: true);
                msdf_shape_normalize(shape);
                colour(shape);

                msdf_Transform transform = new msdf_Transform(1.0, 1.0, 0.0, 0.0, 4.0);
                Assert.NotEqual(0, msdf_generate_msdf(bitmap, shape, &transform, null));

                float* pixels = msdf_bitmap_data(bitmap);
                float centre = Median3(pixels + (((8 * 16) + 8) * 3));
                Assert.True(centre > 0.5f, $"centre {centre}");
            }
            finally
            {
                msdf_bitmap_destroy(bitmap);
                msdf_shape_destroy(shape);
            }
        }
    }

    private static int Generate(string which, msdf_Bitmap bitmap, msdf_Shape shape,
        msdf_Transform* transform, msdf_Config* config) => which switch
        {
            "sdf" => msdf_generate_sdf(bitmap, shape, transform, config),
            "psdf" => msdf_generate_psdf(bitmap, shape, transform, config),
            "msdf" => msdf_generate_msdf(bitmap, shape, transform, config),
            "mtsdf" => msdf_generate_mtsdf(bitmap, shape, transform, config),
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, null),
        };

    /// One pixel's distance. A single channel field reads straight off; a multi-channel one
    /// needs the MEDIAN of its three colour channels, which is the whole point of an MSDF: at a
    /// corner two channels disagree and the median picks the right side.
    private static float Median(float* pixels, int size, int channels, int x, int y,
        string which)
    {
        float* pixel = pixels + (((y * size) + x) * channels);
        return channels == 1 ? pixel[0] : Median3(pixel);
    }

    private static float Median3(float* pixel)
    {
        float a = pixel[0];
        float b = pixel[1];
        float c = pixel[2];
        return Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
    }

    /// The centre pixel of a single channel field over the square, wound as asked.
    private static float CentreOfSdf(bool clockwise)
    {
        const int Size = 32;

        msdf_Shape shape = msdf_shape_create();
        msdf_Bitmap bitmap = msdf_bitmap_create(Size, Size, 1);
        try
        {
            AddSquare(shape, Left, Bottom, Right, Top, clockwise);
            msdf_shape_normalize(shape);

            msdf_Transform transform = new msdf_Transform(1.0, 1.0, 0.0, 0.0, 8.0);
            Assert.NotEqual(0, msdf_generate_sdf(bitmap, shape, &transform, null));

            float* pixels = msdf_bitmap_data(bitmap);
            return pixels[((Size / 2) * Size) + (Size / 2)];
        }
        finally
        {
            msdf_bitmap_destroy(bitmap);
            msdf_shape_destroy(shape);
        }
    }

    private static void AddSquare(msdf_Shape shape, double left, double bottom, double right,
        double top, bool clockwise)
        => AddSquareTo(msdf_shape_add_contour(shape), left, bottom, right, top, clockwise);

    /// A closed square. Clockwise in a Y up space is an outer contour; the other way round is a
    /// hole, or, on its own, a cutout of the whole cell.
    private static void AddSquareTo(msdf_Contour contour, double left, double bottom,
        double right, double top, bool clockwise)
    {
        (double X, double Y)[] corners = clockwise
            ? [(left, bottom), (left, top), (right, top), (right, bottom)]
            : [(left, bottom), (right, bottom), (right, top), (left, top)];

        for (int i = 0; i < corners.Length; i++)
        {
            (double x0, double y0) = corners[i];
            (double x1, double y1) = corners[(i + 1) % corners.Length];
            msdf_contour_add_linear_edge(contour, x0, y0, x1, y1, msdf_EdgeColor.White);
        }
    }
}
