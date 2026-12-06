using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Turning paths into triangles: the filled interior, the antialiased fringe, and strokes with
/// their joins and caps.
public class TessellatorTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    // ---- fills ----

    [Fact]
    public void ARectangleWithoutAntiAliasingIsTwoTriangles()
    {
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.Tessellate(path, FillRule.NonZero, Color.Red, false, vertices, indices);

        Assert.Equal(4, vertices.Count);
        Assert.Equal(6, indices.Count);
        foreach (VGVertex vertex in vertices)
        {
            Assert.Equal(1.0f, vertex.Coverage); // opaque throughout without a fringe
            Assert.Equal(Color.Red, vertex.Color);
        }
    }

    /// Antialiasing adds an inner ring and an outer ring, so the vertex count doubles and the
    /// index count grows by the ring's quads.
    [Fact]
    public void AntiAliasingAddsAFringeRing()
    {
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> plain = [];
        List<uint> plainIndices = [];
        FillTessellator.Tessellate(path, FillRule.NonZero, Color.Red, false, plain, plainIndices);

        List<VGVertex> aa = [];
        List<uint> aaIndices = [];
        FillTessellator.Tessellate(path, FillRule.NonZero, Color.Red, true, aa, aaIndices);

        Assert.Equal(plain.Count * 2, aa.Count); // an inner ring and an outer one
        Assert.True(aaIndices.Count > plainIndices.Count);
    }

    /// The outer ring is the fringe: no coverage, the colour's own alpha (the shader multiplies
    /// the two, so fading alpha as well would square the ramp to a stepped edge).
    [Fact]
    public void TheFringeFadesByCoverageAloneKeepingItsColour()
    {
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.Tessellate(path, FillRule.NonZero, new Color(1, 0, 0, 1), true, vertices,
            indices);

        int opaque = 0;
        int faded = 0;
        foreach (VGVertex vertex in vertices)
        {
            if (vertex.Coverage == 1.0f)
            {
                opaque++;
                Assert.Equal(1.0f, vertex.Color.A);
            }
            else
            {
                faded++;
                Assert.Equal(0.0f, vertex.Coverage);
                Assert.Equal(1.0f, vertex.Color.A); // its alpha kept: coverage fades it
                Assert.Equal(1.0f, vertex.Color.R); // and still red
            }
        }

        Assert.True(opaque > 0);
        Assert.Equal(faded, opaque);
    }

    /// The ring STRADDLES the true edge, so an antialiased shape neither grows nor shrinks: the
    /// inner ring is inside the original and the outer one is outside it.
    [Fact]
    public void TheFringeStraddlesTheTrueEdge()
    {
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.Tessellate(path, FillRule.NonZero, Color.Red, true, vertices, indices);

        float minX = FloatMax;
        float maxX = -FloatMax;
        foreach (VGVertex vertex in vertices)
        {
            minX = Min(minX, vertex.Position.X);
            maxX = Max(maxX, vertex.Position.X);
        }

        float half = FillTessellator.FringeWidth * 0.5f;
        Assert.True((minX < 0.0f) && (minX > -(half + 0.5f)), "just outside the left edge");
        Assert.True((maxX > 10.0f) && (maxX < (10.0f + half + 0.5f)));
    }

    /// A subpath with fewer than three usable points cannot be filled, and is skipped rather than
    /// producing degenerate triangles.
    [Fact]
    public void ADegenerateSubPathFillsNothing()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.Tessellate(builder.ToPath(), FillRule.NonZero, Color.Red, false, vertices,
            indices);

        Assert.Empty(vertices);
        Assert.Empty(indices);
    }

    /// Every subpath is tessellated, so a shape made of several contours fills as one.
    [Fact]
    public void EverySubPathIsTessellated()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        builder.Close();
        builder.MoveTo(20, 20);
        builder.LineTo(30, 20);
        builder.LineTo(30, 30);
        builder.Close();

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.Tessellate(builder.ToPath(), FillRule.NonZero, Color.Red, false, vertices,
            indices);

        Assert.Equal(6, vertices.Count); // three points each
        Assert.Equal(6, indices.Count);
    }

    // ---- fills with a style ----

    /// A fill with nothing to interpolate takes the plain colour path, which is cheaper and
    /// produces the same geometry.
    [Fact]
    public void ASolidFillTakesThePlainPath()
    {
        Path path = Rect(0, 0, 10, 10);
        VGSolidFill fill = new VGSolidFill(Color.Green);

        List<VGVertex> styled = [];
        List<uint> styledIndices = [];
        FillTessellator.TessellateWithFill(path, FillRule.NonZero, fill, false, styled,
            styledIndices);

        List<VGVertex> plain = [];
        List<uint> plainIndices = [];
        FillTessellator.Tessellate(path, FillRule.NonZero, Color.Green, false, plain,
            plainIndices);

        Assert.Equal(plain.Count, styled.Count);
        Assert.Equal(plainIndices.Count, styledIndices.Count);
        Assert.Equal(Color.Green, styled[0].Color);
    }

    /// The Gouraud path writes the fill's own colour per vertex, which is exact only for a linear
    /// gradient but is what a path with no dedicated shader gets.
    [Fact]
    public void TheGouraudPathWritesPerVertexColours()
    {
        Path path = Rect(0, 0, 10, 10);

        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0),
            new Float2(10, 0));
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.TessellateWithFill(path, FillRule.NonZero, fill, false, vertices,
            indices);

        // The left corners are red and the right ones blue.
        bool sawRed = false;
        bool sawBlue = false;
        foreach (VGVertex vertex in vertices)
        {
            if (vertex.Position.X < 5.0f)
            {
                sawRed = sawRed || (vertex.Color.R > 0.9f);
            }
            else
            {
                sawBlue = sawBlue || (vertex.Color.B > 0.9f);
            }
        }

        Assert.True(sawRed && sawBlue);
    }

    /// A gradient with a dedicated shader carries WHITE and a texture coordinate instead, so the
    /// ramp is sampled per pixel rather than interpolated between corners.
    [Fact]
    public void AGradientTessPathCarriesWhiteAndACoordinate()
    {
        Path path = Rect(0, 0, 10, 10);

        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(5, 5), 5.0f);
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        FillTessellator.TessellateWithFill(path, FillRule.NonZero, fill, false, vertices, indices,
            0.25f, FillTessellator.FringeWidth, VGGradientTess.RadialCoord);

        foreach (VGVertex vertex in vertices)
        {
            Assert.Equal(Color.White, vertex.Color); // the colour is the shader's job

            // The coordinate is the offset from the centre over the radius, whose length the
            // shader takes as the parameter.
            Assert.True(Near(Length(vertex.TexCoord),
                fill.GetParameterAt(vertex.Position, path.GetBounds())));
        }
    }

    /// A padded linear gradient maps to TEXEL CENTRES, so its endpoint stops come out exact under
    /// a clamping sampler.
    [Fact]
    public void APaddedLinearGradientMapsToTexelCentres()
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0),
            new Float2(10, 0));
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Rectangle bounds = new Rectangle(0, 0, 10, 10);
        Float2 atStart = FillTessellator.GradientTexCoord(VGGradientTess.LinearLut, fill,
            new Float2(0, 0), bounds);
        Float2 atEnd = FillTessellator.GradientTexCoord(VGGradientTess.LinearLut, fill,
            new Float2(10, 0), bounds);

        Assert.True(Near(atStart.X, FillTessellator.LutU(0.0f)));
        Assert.True(Near(atEnd.X, FillTessellator.LutU(1.0f)));
        Assert.True(atStart.X > 0.0f, "half a texel in, not on the edge");
        Assert.True(atEnd.X < 1.0f);
    }

    /// A repeating one emits the RAW parameter and lets the sampler wrap it: clamping per vertex
    /// would flatten the tiling into a single span.
    [Fact]
    public void ARepeatingGradientEmitsTheRawParameter()
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0),
            new Float2(10, 0))
        {
            Spread = VGGradientSpread.Repeat,
        };

        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Rectangle bounds = new Rectangle(0, 0, 30, 10);
        Float2 far = FillTessellator.GradientTexCoord(VGGradientTess.LinearLut, fill,
            new Float2(30, 0), bounds);

        Assert.True(Near(far.X, 3.0f), "three tiles out, uncompressed");
    }

    /// A tessellation mode no member declares is refused rather than read as one of the four,
    /// since each writes something a different shader reads.
    [Fact]
    public void EveryDeclaredGradientTessModeIsAnswered()
    {
        VGSolidFill fill = new VGSolidFill(Color.Red);
        Rectangle bounds = new Rectangle(0, 0, 10, 10);
        VGGradientTess[] declared = Enum.GetValues<VGGradientTess>();
        Assert.Equal(4, declared.Length);

        foreach (VGGradientTess mode in declared)
        {
            FillTessellator.GradientTexCoord(mode, fill, new Float2(1, 1), bounds);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => FillTessellator.GradientTexCoord(
            (VGGradientTess)99, fill, new Float2(1, 1), bounds));
    }

    // ---- strokes ----

    [Fact]
    public void AHugeStrokesRoundCapsAndJoinsHaveABoundedVertexCount()
    {
        // A width of 1e7 asked for millions of segments per arc (hostile content, a runaway
        // value).
        Float2[] points = [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];
        StrokeTessellator.Tessellate(points, false,
            new StrokeStyle(1.0e7f, VGLineCap.Round, VGLineJoin.Round), default, false,
            Color.White, vertices, indices);
        Assert.True((vertices.Count > 0) && (vertices.Count < 2000),
            string.Create(CultureInfo.InvariantCulture, $"{vertices.Count} vertices"));

        // A non-finite width draws nothing past the bound either.
        List<VGVertex> nanVertices = [];
        List<uint> nanIndices = [];
        StrokeTessellator.Tessellate(points, false,
            new StrokeStyle(Sqrt(-1.0f), VGLineCap.Round, VGLineJoin.Round), default, false,
            Color.White, nanVertices, nanIndices);
        Assert.True(nanVertices.Count < 2000,
            string.Create(CultureInfo.InvariantCulture, $"{nanVertices.Count} vertices"));
    }

    [Fact]
    public void AStraightLineIsAQuad()
    {
        Float2[] points = [new Float2(0, 0), new Float2(10, 0)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];

        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), default, false,
            Color.Red, vertices, indices);

        Assert.Equal(4, vertices.Count); // two at each end
        Assert.Equal(6, indices.Count);

        // One unit either side of the line, which is half of a width of two.
        foreach (VGVertex vertex in vertices)
        {
            Assert.True(Near(Abs(vertex.Position.Y), 1.0f));
        }
    }

    [Fact]
    public void AntiAliasingAddsTwoFringeRings()
    {
        Float2[] points = [new Float2(0, 0), new Float2(10, 0)];

        List<VGVertex> plain = [];
        List<uint> plainIndices = [];
        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), default, false,
            Color.Red, plain, plainIndices);

        List<VGVertex> aa = [];
        List<uint> aaIndices = [];
        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), default, true,
            Color.Red, aa, aaIndices);

        Assert.Equal(8, aa.Count); // four lines, at each end
        Assert.Equal(plainIndices.Count * 3, aaIndices.Count); // three strips instead of one

        int faded = 0;
        foreach (VGVertex vertex in aa)
        {
            if (vertex.Coverage == 0.0f)
            {
                faded++;
                Assert.Equal(1.0f, vertex.Color.A); // faded by coverage alone
            }
        }

        Assert.Equal(4, faded); // the two outer rings
    }

    /// A closed polyline strokes its final edge too, so it has one more segment than an open one
    /// through the same points.
    [Fact]
    public void AClosedStrokeWalksItsFinalEdge()
    {
        Float2[] square =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];

        List<VGVertex> open = [];
        List<uint> openIndices = [];
        StrokeTessellator.Tessellate(square, false, new StrokeStyle(2.0f), default, false,
            Color.Red, open, openIndices);

        List<VGVertex> closed = [];
        List<uint> closedIndices = [];
        StrokeTessellator.Tessellate(square, true, new StrokeStyle(2.0f), default, false,
            Color.Red, closed, closedIndices);

        Assert.Equal(openIndices.Count + 6, closedIndices.Count); // one more quad
    }

    /// A closed path has no ends, so it gets no caps whatever the style says.
    [Fact]
    public void AClosedPathTakesNoCaps()
    {
        Float2[] square =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];

        List<VGVertex> butt = [];
        List<uint> buttIndices = [];
        StrokeTessellator.Tessellate(square, true,
            new StrokeStyle(2.0f, VGLineCap.Butt, VGLineJoin.Miter), default, false, Color.Red,
            butt, buttIndices);

        List<VGVertex> round = [];
        List<uint> roundIndices = [];
        StrokeTessellator.Tessellate(square, true,
            new StrokeStyle(2.0f, VGLineCap.Round, VGLineJoin.Miter), default, false, Color.Red,
            round, roundIndices);

        Assert.Equal(butt.Count, round.Count); // no cap geometry either way
    }

    /// Round and square caps add geometry past the ends; a butt cap is their absence.
    [Fact]
    public void CapsAddGeometryPastTheEnds()
    {
        Float2[] points = [new Float2(0, 0), new Float2(10, 0)];

        int VertexCountFor(VGLineCap cap)
        {
            List<VGVertex> vertices = [];
            List<uint> indices = [];
            StrokeTessellator.Tessellate(points, false,
                new StrokeStyle(4.0f, cap, VGLineJoin.Miter), default, false, Color.Red, vertices,
                indices);
            return vertices.Count;
        }

        int butt = VertexCountFor(VGLineCap.Butt);

        // Each cap a fan from the end point: a square's centre and its four corners, five at each
        // end.
        Assert.Equal(butt + 10, VertexCountFor(VGLineCap.Square));
        Assert.True(VertexCountFor(VGLineCap.Round) > VertexCountFor(VGLineCap.Square),
            "a round cap's half turn has more");
    }

    /// A square cap extends by HALF the stroke width, which is what makes two of them meet flush
    /// at a right angle.
    [Fact]
    public void ASquareCapExtendsByHalfTheWidth()
    {
        Float2[] points = [new Float2(0, 0), new Float2(10, 0)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];

        StrokeTessellator.Tessellate(points, false,
            new StrokeStyle(4.0f, VGLineCap.Square, VGLineJoin.Miter), default, false, Color.Red,
            vertices, indices);

        float minX = FloatMax;
        float maxX = -FloatMax;
        foreach (VGVertex vertex in vertices)
        {
            minX = Min(minX, vertex.Position.X);
            maxX = Max(maxX, vertex.Position.X);
        }

        Assert.True(Near(minX, -2.0f), "back past the start");
        Assert.True(Near(maxX, 12.0f), "and forward past the end");
    }

    /// A bevel join adds one triangle per visible corner; a round one adds a fan.
    [Fact]
    public void JoinsAddGeometryAtVisibleCorners()
    {
        Float2[] corner = [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10)];

        int VertexCountFor(VGLineJoin join)
        {
            List<VGVertex> vertices = [];
            List<uint> indices = [];
            StrokeTessellator.Tessellate(corner, false,
                new StrokeStyle(4.0f, VGLineCap.Butt, join), default, false, Color.Red, vertices,
                indices);
            return vertices.Count;
        }

        int miter = VertexCountFor(VGLineJoin.Miter);
        Assert.Equal(miter + 3, VertexCountFor(VGLineJoin.Bevel));
        Assert.True(VertexCountFor(VGLineJoin.Round) > miter + 3);
    }

    /// A near straight corner needs no join geometry: there is no visible wedge to fill.
    [Fact]
    public void ANearlyStraightCornerNeedsNoJoin()
    {
        Float2[] straight = [new Float2(0, 0), new Float2(10, 0), new Float2(20, 0)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];

        StrokeTessellator.Tessellate(straight, false,
            new StrokeStyle(4.0f, VGLineCap.Butt, VGLineJoin.Bevel), default, false, Color.Red,
            vertices, indices);

        // Four per segment (each ends on its own) and nothing added.
        Assert.Equal(8, vertices.Count);
    }

    /// A dash pattern strokes each dash as its OWN open polyline, so each gets its own caps.
    [Fact]
    public void ADashPatternStrokesEachDashSeparately()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];
        float[] pattern = [10, 10];

        List<VGVertex> solid = [];
        List<uint> solidIndices = [];
        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), default, false,
            Color.Red, solid, solidIndices);

        List<VGVertex> dashed = [];
        List<uint> dashedIndices = [];
        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), pattern, false,
            Color.Red, dashed, dashedIndices);

        Assert.Equal(5 * 4, dashed.Count); // five dashes of four vertices
        Assert.True(dashed.Count > solid.Count);
    }

    /// A pattern of ONE is not a dash pattern: it never alternates, so it is ignored and the
    /// stroke is drawn solid in one piece.
    [Fact]
    public void AOneElementPatternIsIgnored()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];

        List<VGVertex> solid = [];
        List<uint> solidIndices = [];
        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), default, false,
            Color.Red, solid, solidIndices);

        List<VGVertex> single = [];
        List<uint> singleIndices = [];
        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), [10], false, Color.Red,
            single, singleIndices);

        Assert.Equal(solid.Count, single.Count);
    }

    /// Fewer than two points is not a line.
    [Fact]
    public void ADegenerateStrokeProducesNothing()
    {
        List<VGVertex> vertices = [];
        List<uint> indices = [];

        StrokeTessellator.Tessellate([new Float2(0, 0)], false, new StrokeStyle(2.0f), default,
            false, Color.Red, vertices, indices);
        Assert.Empty(vertices);

        StrokeTessellator.Tessellate(default, false, new StrokeStyle(2.0f), default, true,
            Color.Red, vertices, indices);
        Assert.Empty(vertices);
    }

    /// A zero length edge has no direction. It must not produce a NaN position.
    [Fact]
    public void AZeroLengthEdgeProducesFinitePositions()
    {
        Float2[] points = [new Float2(0, 0), new Float2(0, 0), new Float2(10, 0)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];

        StrokeTessellator.Tessellate(points, false, new StrokeStyle(2.0f), default, true,
            Color.Red, vertices, indices);

        Assert.NotEmpty(vertices);
        foreach (VGVertex vertex in vertices)
        {
            Assert.False(float.IsNaN(vertex.Position.X));
            Assert.False(float.IsNaN(vertex.Position.Y));
            Assert.True(Abs(vertex.Position.X) < 1000.0f);
        }
    }

    /// A very sharp corner would send a miter to infinity. The limit turns it into a flat cut
    /// instead, so nothing escapes the shape.
    [Fact]
    public void ASharpMiterIsClamped()
    {
        // A hairpin: the line doubles almost straight back on itself.
        Float2[] hairpin = [new Float2(0, 0), new Float2(100, 0), new Float2(0, 1)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];

        StrokeTessellator.Tessellate(hairpin, false,
            new StrokeStyle(4.0f, VGLineCap.Butt, VGLineJoin.Miter, 4.0f), default, false,
            Color.Red, vertices, indices);

        foreach (VGVertex vertex in vertices)
        {
            Assert.True(Abs(vertex.Position.X) < 200.0f, "no spike off to infinity");
        }
    }

    /// Both sides of a corner were offset along one mitred normal, so the outside of a round or
    /// bevel join ran out to the miter point, and the join drawn under it never showed.
    [Fact]
    public void ARoundOrBevelJoinStaysInsideTheStrokesRadiusAndAMiterReachesItsPoint()
    {
        const float Width = 4.0f;
        float miterPoint = Width * 0.5f * Sqrt(2.0f);
        Assert.True(Abs(Farthest(VGLineJoin.Miter, false) - miterPoint) < (miterPoint * 0.01f));
        Assert.True(Farthest(VGLineJoin.Round, false) <= ((Width * 0.5f) + 0.01f));
        Assert.True(Farthest(VGLineJoin.Bevel, false) <= ((Width * 0.5f) + 0.01f));

        // Antialiased: its fringe past it.
        Assert.True(Farthest(VGLineJoin.Round, true) <= ((Width * 0.5f) + 1.01f));
    }

    [Fact]
    public void ARightTurnsRoundJoinIsOnItsOutsideTooAndCoversIt()
    {
        Float2 corner = new Float2(10.0f, 0.0f);

        // Turning right.
        Float2[] points = [new Float2(0.0f, 0.0f), corner, new Float2(10.0f, -10.0f)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];
        StrokeTessellator.Tessellate(points, false,
            new StrokeStyle(4.0f, VGLineCap.Butt, VGLineJoin.Round), default, false, Color.White,
            vertices, indices);

        float reach = 0.0f;

        // The arc has a vertex out between the segments' square ends.
        bool diagonal = false;
        foreach (VGVertex v in vertices)
        {
            Float2 d = v.Position - corner;
            if ((d.X > -0.5f) && (d.Y > -0.5f))
            {
                float r = Sqrt((d.X * d.X) + (d.Y * d.Y));
                reach = Max(reach, r);

                // On the rim, between the two ends.
                diagonal = diagonal || ((r > 1.9f) && (d.X > 0.3f) && (d.Y > 0.3f));
            }
        }

        Assert.True(reach <= 2.01f);
        Assert.True(diagonal);
    }

    /// How far from `corner` a vertex reaches in the corner's outside quadrant (right of it, not
    /// below it), for a right angle turning left there.
    private static float Farthest(VGLineJoin join, bool antiAlias)
    {
        Float2 corner = new Float2(10.0f, 0.0f);
        Float2[] points = [new Float2(0.0f, 0.0f), corner, new Float2(10.0f, 10.0f)];
        List<VGVertex> vertices = [];
        List<uint> indices = [];
        StrokeTessellator.Tessellate(points, false,
            new StrokeStyle(4.0f, VGLineCap.Butt, join), default, antiAlias, Color.White,
            vertices, indices);

        float reach = 0.0f;
        foreach (VGVertex v in vertices)
        {
            Float2 d = v.Position - corner;
            if ((v.Position.X > (corner.X - 0.5f)) && (v.Position.Y < 0.5f))
            {
                reach = Max(reach, Sqrt((d.X * d.X) + (d.Y * d.Y)));
            }
        }

        return reach;
    }

    private static Path Rect(float x, float y, float w, float h)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x, y);
        builder.LineTo(x + w, y);
        builder.LineTo(x + w, y + h);
        builder.LineTo(x, y + h);
        builder.Close();
        return builder.ToPath();
    }
}
