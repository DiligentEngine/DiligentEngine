using System;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG.Tests;

/// Drawing a parsed document into a context.
public class SVGRendererTests
{
    [Fact]
    public void AnEmptyDocumentDrawsNothing()
    {
        VGContext context = new VGContext();
        SVGDocument document = new SVGDocument(100, 100);

        SVGRenderer.Render(context, document, new Rectangle(0, 0, 100, 100));
        Assert.False(AnyVertex(context));
    }

    /// The document's own size maps onto the bounds, so an icon authored at 24 units fills
    /// whatever box it is given.
    [Fact]
    public void TheDocumentScalesToTheBounds()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10"><rect x="0" y="0" width="10" height="10"/></svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 100, 50));

        Rectangle extent = Extent(context);
        Assert.True(Near(extent.Width, 100.0f, 1.5f), Say($"width was {extent.Width}"));
        Assert.True(Near(extent.Height, 50.0f, 1.5f), Say($"height was {extent.Height}"));
    }

    [Fact]
    public void TheBoundsOriginOffsetsTheDrawing()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10"><rect x="0" y="0" width="10" height="10"/></svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(20, 30, 10, 10));

        Rectangle extent = Extent(context);
        Assert.True(Near(extent.X, 20.0f, 1.5f), Say($"x was {extent.X}"));
        Assert.True(Near(extent.Y, 30.0f, 1.5f), Say($"y was {extent.Y}"));
    }

    /// A document that never stated a size is drawn at ITS OWN scale rather than divided by zero
    /// into nothing.
    [Fact]
    public void ADocumentWithoutASizeDrawsAtItsOwnScale()
    {
        SVGDocument document = Load("""<svg><rect x="0" y="0" width="10" height="10"/></svg>""");
        Assert.Equal(0.0f, document.Width); // the size really is absent

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 100, 100));

        Rectangle extent = Extent(context);
        Assert.True(Near(extent.Width, 10.0f, 1.5f), "unscaled, not stretched to the bounds");
    }

    // ---- colour ----

    [Fact]
    public void TheFillColourReachesTheVertices()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10"><rect width="10" height="10" fill="#ff0000"/></svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));

        foreach (VGVertex vertex in context.GetBatch().Vertices)
        {
            Assert.True((vertex.Color.R == 1.0f) && (vertex.Color.G == 0.0f));
        }
    }

    /// A tint OVERRIDES every colour in the document, which is what recolours a monochrome icon to
    /// a theme.
    [Fact]
    public void ATintOverridesEveryColour()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <rect width="5" height="10" fill="#ff0000"/>
                <rect x="5" width="5" height="10" fill="#00ff00" stroke="#0000ff" stroke-width="1"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10), Color.White);

        Assert.True(AnyVertex(context));
        foreach (VGVertex vertex in context.GetBatch().Vertices)
        {
            Assert.True((vertex.Color.R == 1.0f) && (vertex.Color.G == 1.0f)
                && (vertex.Color.B == 1.0f));
        }
    }

    /// Including a gradient, which is not even looked up under a tint.
    [Fact]
    public void ATintOverridesAGradient()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <linearGradient id="fade"><stop offset="0" stop-color="#ff0000"/>
                    <stop offset="1" stop-color="#0000ff"/></linearGradient>
                <rect width="10" height="10" fill="url(#fade)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10), Color.Green);

        Assert.True(AnyVertex(context));
        foreach (VGVertex vertex in context.GetBatch().Vertices)
        {
            Assert.True((vertex.Color.R == 0.0f) && (vertex.Color.B == 0.0f));
        }
    }

    /// An element with no fill and no stroke has nothing to draw.
    [Fact]
    public void AnUnfilledUnstrokedShapeDrawsNothing()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10"><rect width="10" height="10" fill="none"/></svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));
        Assert.False(AnyVertex(context));
    }

    [Fact]
    public void AStrokeIsDrawnWithoutAFill()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <rect width="10" height="10" fill="none" stroke="#ff0000" stroke-width="2"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));

        Assert.True(AnyVertex(context));
        foreach (VGVertex vertex in context.GetBatch().Vertices)
        {
            Assert.Equal(1.0f, vertex.Color.R);
        }
    }

    /// A stroke width of zero draws no stroke, rather than a degenerate ribbon.
    [Fact]
    public void AZeroStrokeWidthDrawsNoStroke()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <rect width="10" height="10" fill="none" stroke="#ff0000" stroke-width="0"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));
        Assert.False(AnyVertex(context));
    }

    // ---- gradients ----

    /// The stops reach the geometry. A gradient bakes its ramp into a texture and writes a LOOKUP
    /// PARAMETER per vertex rather than a colour, so the ramp is read per pixel: what the geometry
    /// carries is where along the ramp each vertex sits.
    [Fact]
    public void AGradientRampsAcrossThePath()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <linearGradient id="fade" x1="0" y1="0" x2="1" y2="0">
                    <stop offset="0" stop-color="#ff0000"/>
                    <stop offset="1" stop-color="#0000ff"/>
                </linearGradient>
                <rect width="10" height="10" fill="url(#fade)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));

        VGBatch batch = context.GetBatch();
        Assert.NotEmpty(batch.Vertices);

        VGVertex leftmost = batch.Vertices[0];
        VGVertex rightmost = batch.Vertices[0];
        foreach (VGVertex vertex in batch.Vertices)
        {
            if (vertex.Position.X < leftmost.Position.X)
            {
                leftmost = vertex;
            }

            if (vertex.Position.X > rightmost.Position.X)
            {
                rightmost = vertex;
            }
        }

        Assert.Equal(2, batch.Textures.Count); // the white texel and the baked ramp
        Assert.True(leftmost.TexCoord.X < 0.05f, Say(
            $"the left edge sampled at {leftmost.TexCoord.X}, expected the first stop"));
        Assert.True(rightmost.TexCoord.X > 0.95f, Say(
            $"the right edge sampled at {rightmost.TexCoord.X}, expected the last stop"));
    }

    /// A gradient with no stops falls back to the element's own fill rather than drawing nothing.
    [Fact]
    public void AnEmptyGradientFallsBackToTheFill()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <linearGradient id="empty"></linearGradient>
                <rect width="10" height="10" fill="url(#empty)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));
        Assert.True(AnyVertex(context), "the black stand in drew");
    }

    /// An unresolved reference does the same, so a file that names a gradient it never defines
    /// still shows its shapes.
    [Fact]
    public void AnUnresolvedReferenceFallsBackToTheFill()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10"><rect width="10" height="10" fill="url(#missing)"/></svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));
        Assert.True(AnyVertex(context));
    }

    /// The default units are a FRACTION of the shape's own bounds; user space units are document
    /// coordinates. A ramp declared over a hundred units covers only a tenth of a ten unit shape,
    /// so it stays near its first stop.
    [Fact]
    public void UserSpaceUnitsAreDocumentCoordinates()
    {
        SVGDocument userSpace = Load(
            """
            <svg width="10" height="10">
                <linearGradient id="fade" gradientUnits="userSpaceOnUse" x1="0" y1="0" x2="100" y2="0">
                    <stop offset="0" stop-color="#ff0000"/>
                    <stop offset="1" stop-color="#0000ff"/>
                </linearGradient>
                <rect width="10" height="10" fill="url(#fade)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, userSpace, new Rectangle(0, 0, 10, 10));

        VGBatch batch = context.GetBatch();
        VGVertex rightmost = batch.Vertices[0];
        foreach (VGVertex vertex in batch.Vertices)
        {
            if (vertex.Position.X > rightmost.Position.X)
            {
                rightmost = vertex;
            }
        }

        Assert.True(Near(rightmost.TexCoord.X, 0.1f, 0.02f), Say(
            $"the right edge sampled at {rightmost.TexCoord.X}, expected a tenth along"));
    }

    /// A radial gradient's fractional radius scales by the bounds' NORMALISED DIAGONAL, so it fits
    /// a non square box instead of following one axis.
    [Fact]
    public void ARadialRadiusFollowsTheNormalisedDiagonal()
    {
        SVGDocument document = Load(
            """
            <svg width="40" height="10">
                <radialGradient id="glow" cx="0.5" cy="0.5" r="0.5">
                    <stop offset="0" stop-color="#ffffff"/>
                    <stop offset="1" stop-color="#000000"/>
                </radialGradient>
                <rect width="40" height="10" fill="url(#glow)"/>
            </svg>
            """);

        VGContext context = new VGContext();

        // A radial vertex carries its offset from the centre IN RADII only on the per pixel path;
        // the fallback flattens it to one scalar per vertex.
        context.SetPerPixelGradients(true);
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 40, 10));

        VGBatch batch = context.GetBatch();
        Assert.NotEmpty(batch.Vertices);

        // The radius is 0.5 * Sqrt((40*40 + 10*10) * 0.5), about 14.58, and the corner is 20.6
        // away: 1.41 radii, past the last stop. Following the width alone would have put the
        // corner at almost exactly one, and the height alone at four.
        float farthest = 0.0f;
        foreach (VGVertex vertex in batch.Vertices)
        {
            farthest = Max(farthest, Length(vertex.TexCoord));
        }

        Assert.True(Near(farthest, 1.41f, 0.06f), Say($"the corner sat at {farthest} radii"));
    }

    /// Without the per pixel shaders a radial gradient falls back to ONE PARAMETER PER VERTEX,
    /// which for a shape whose corners all sit outside the radius is the last stop at every
    /// corner: the fill reads as flat. The context defaults to that fallback, so a caller whose
    /// renderer has the shaders has to say so.
    [Fact]
    public void ARadialGradientFlattensWithoutThePerPixelPath()
    {
        SVGDocument document = Load(
            """
            <svg width="40" height="10">
                <radialGradient id="glow" cx="0.5" cy="0.5" r="0.5">
                    <stop offset="0" stop-color="#ffffff"/>
                    <stop offset="1" stop-color="#000000"/>
                </radialGradient>
                <rect width="40" height="10" fill="url(#glow)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        Assert.False(context.PerPixelGradients, "off unless the host turns it on");
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 40, 10));

        foreach (VGVertex vertex in context.GetBatch().Vertices)
        {
            Assert.True(vertex.TexCoord.X > 0.99f,
                "every corner clamped to the end of the ramp");
        }
    }

    // ---- structure ----

    /// Fully transparent: neither the element nor its children are drawn.
    [Fact]
    public void AZeroOpacityElementIsSkipped()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <g opacity="0"><rect width="10" height="10" fill="#ff0000"/></g>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));
        Assert.False(AnyVertex(context));
    }

    /// A partial opacity reaches the vertices' alpha.
    [Fact]
    public void APartialOpacityMultipliesTheAlpha()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <rect width="10" height="10" fill="#ff0000" opacity="0.5"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 10, 10));

        VGBatch batch = context.GetBatch();
        Assert.NotEmpty(batch.Vertices);
        Assert.True(Near(batch.Vertices[0].Color.A, 0.5f));
    }

    /// A group's transform COMPOSES with what is already in effect, so a nested one accumulates
    /// down the tree rather than replacing its parent's.
    [Fact]
    public void NestedGroupTransformsCompose()
    {
        SVGDocument document = Load(
            """
            <svg width="100" height="100">
                <g transform="translate(10, 0)">
                    <g transform="translate(10, 0)">
                        <rect width="10" height="10"/>
                    </g>
                </g>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 100, 100));

        Rectangle extent = Extent(context);
        Assert.True(Near(extent.X, 20.0f, 1.5f),
            Say($"x was {extent.X}, expected both moves"));
    }

    /// A group's transform does not leak into its SIBLINGS.
    [Fact]
    public void AGroupTransformDoesNotEscapeTheGroup()
    {
        SVGDocument moved = Load(
            """
            <svg width="100" height="100">
                <g transform="translate(50, 0)"><rect width="10" height="10"/></g>
                <rect width="10" height="10"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, moved, new Rectangle(0, 0, 100, 100));

        Rectangle extent = Extent(context);
        Assert.True(Near(extent.X, 0.0f, 1.5f),
            "the untransformed sibling stayed at the origin");
        Assert.True(Near(extent.X + extent.Width, 60.0f, 1.5f), "and the moved one moved");
    }

    /// A rotation about a point leaves that point where it is, which is the defect the transform
    /// parser fixes.
    [Fact]
    public void ARotationAboutAPointKeepsThatPointFixed()
    {
        SVGDocument document = Load(
            """
            <svg width="100" height="100">
                <rect x="45" y="45" width="10" height="10" transform="rotate(90, 50, 50)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 100, 100));

        // A square centred on the pivot comes back onto itself.
        Rectangle extent = Extent(context);
        Assert.True(Near(extent.X, 45.0f, 1.5f), Say($"x was {extent.X}"));
        Assert.True(Near(extent.Y, 45.0f, 1.5f), Say($"y was {extent.Y}"));
    }

    /// Text needs a font service. Without one it is skipped rather than crashing, which is what a
    /// document rendered by a caller that never set one up does.
    [Fact]
    public void TextWithoutAFontServiceIsSkipped()
    {
        SVGDocument document = Load(
            """
            <svg width="100" height="100"><text x="10" y="20" font-size="16">Hello</text></svg>
            """);

        VGContext context = new VGContext();
        Assert.Null(context.FontService);

        SVGRenderer.Render(context, document, new Rectangle(0, 0, 100, 100));
        Assert.False(AnyVertex(context));
    }

    /// One element on its own, which is what a caller drawing part of a document uses.
    [Fact]
    public void AnElementRendersOnItsOwn()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10"><rect x="1" y="1" width="8" height="8"/></svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.RenderElement(context, document.Elements[0]);

        Rectangle extent = Extent(context);
        Assert.True(Near(extent.X, 1.0f, 1.5f), "no document scaling was applied");
        Assert.True(Near(extent.Width, 8.0f, 1.5f));
    }

    /// Without a document there is nothing to resolve a reference against, so the element's own
    /// fill stands in.
    [Fact]
    public void AnElementWithoutItsDocumentUsesItsOwnFill()
    {
        SVGDocument document = Load(
            """
            <svg width="10" height="10">
                <linearGradient id="fade"><stop offset="0" stop-color="#ff0000"/></linearGradient>
                <rect width="10" height="10" fill="url(#fade)"/>
            </svg>
            """);

        VGContext context = new VGContext();
        SVGRenderer.RenderElement(context, document.Elements[0]);

        Assert.True(AnyVertex(context));
        foreach (VGVertex vertex in context.GetBatch().Vertices)
        {
            // The alpha varies: the antialiased fringe carries the same colour transparent.
            Assert.True((vertex.Color.R == 0.0f) && (vertex.Color.G == 0.0f)
                && (vertex.Color.B == 0.0f), "the stand in the loader recorded");
        }
    }

    /// The view box was read only without a width and height, so an icon exported as width="24"
    /// viewBox="0 0 960 960" drew its 960-unit coordinates as if they were 24: forty times too
    /// big.
    [Fact]
    public void AViewBoxBesideAWidthAndHeightMapsItsCoordinatesIntoThem()
    {
        SVGDocument document = Load(
            """<svg width="24" height="24" viewBox="0 0 960 960"><rect x="0" y="0" width="960" height="960" fill="red"/></svg>""");

        Assert.True(Near(document.Width, 24.0f));
        Assert.True(document.ViewBox.HasValue);

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0, 0, 48, 48));
        Rectangle drawn = Extent(context);

        // The bounds, give or take an antialiasing fringe.
        Assert.True(drawn.X + drawn.Width <= 49.0f, Say($"{drawn.Width}"));
        Assert.True(drawn.Y + drawn.Height <= 49.0f);
        Assert.True(drawn.X + drawn.Width >= 47.0f);

        // A view box with another aspect than the box is fitted whole and centred (xMidYMid
        // meet).
        SVGDocument wide = Load(
            """<svg width="100" height="100" viewBox="0 0 200 100"><rect width="200" height="100"/></svg>""");

        VGContext wideContext = new VGContext();
        SVGRenderer.Render(wideContext, wide, new Rectangle(0, 0, 100, 100));

        // 50 tall, centred in 100.
        Assert.True(Extent(wideContext).Y >= 24.0f, Say($"{Extent(wideContext).Y}"));
    }

    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// Through FormattableString so the floats in a failure message format invariantly, whatever
    /// the host's culture.
    private static string Say(FormattableString message) =>
        message.ToString(CultureInfo.InvariantCulture);

    private static SVGDocument Load(string content)
    {
        Assert.True(SVGLoader.Load(content).TryGetValue(out SVGDocument? document),
            "the document did not load");
        return document;
    }

    /// The extent the emitted geometry actually covers, which is how a scale or a translate is
    /// observed from outside.
    private static Rectangle Extent(VGContext context)
    {
        VGBatch batch = context.GetBatch();
        Assert.NotEmpty(batch.Vertices);

        Float2 minimum = new Float2(FloatMax, FloatMax);
        Float2 maximum = new Float2(-FloatMax, -FloatMax);
        foreach (VGVertex vertex in batch.Vertices)
        {
            minimum.X = Min(minimum.X, vertex.Position.X);
            minimum.Y = Min(minimum.Y, vertex.Position.Y);
            maximum.X = Max(maximum.X, vertex.Position.X);
            maximum.Y = Max(maximum.Y, vertex.Position.Y);
        }

        return new Rectangle(minimum.X, minimum.Y, maximum.X - minimum.X,
            maximum.Y - minimum.Y);
    }

    private static bool AnyVertex(VGContext context) => context.GetBatch().Vertices.Count > 0;
}
