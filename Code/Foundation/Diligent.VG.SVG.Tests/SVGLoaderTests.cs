using System.Text;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG.Tests;

/// Reading a document out of its text.
public class SVGLoaderTests
{
    [Fact]
    public void TheDocumentTakesItsStatedSize()
    {
        SVGDocument document = Load("""<svg width="100" height="50"></svg>""");

        Assert.Equal(100.0f, document.Width);
        Assert.Equal(50.0f, document.Height);
    }

    /// A trailing unit is dropped: everything here is in user units anyway, and refusing one would
    /// fail on files that are otherwise fine.
    [Fact]
    public void AUnitSuffixIsIgnored()
    {
        SVGDocument document = Load("""<svg width="100px" height="50px"></svg>""");
        Assert.Equal(100.0f, document.Width);
        Assert.Equal(50.0f, document.Height);
    }

    /// The view box is the FALLBACK. Its third and fourth numbers are the extent; the first two
    /// are the origin.
    [Fact]
    public void TheViewBoxSuppliesAMissingSize()
    {
        SVGDocument document = Load("""<svg viewBox="0 0 24 24"></svg>""");
        Assert.Equal(24.0f, document.Width);
        Assert.Equal(24.0f, document.Height);

        SVGDocument offset = Load("""<svg viewBox="-10 -10 200 100"></svg>""");
        Assert.Equal(200.0f, offset.Width); // the extent, not the origin
        Assert.Equal(100.0f, offset.Height);
    }

    /// An explicit size WINS over the view box.
    [Fact]
    public void AnExplicitSizeBeatsTheViewBox() =>
        Assert.Equal(48.0f, Load("""<svg width="48" height="48" viewBox="0 0 24 24"></svg>""")
            .Width);

    /// Text that is not an SVG document at all fails rather than producing an empty one.
    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("<html><body></body></html>")]
    public void SomethingThatIsNotAnSvgFails(string content) =>
        Assert.True(SVGLoader.Load(content).IsError);

    // ---- shapes ----

    [Fact]
    public void EveryShapeTagBecomesGeometry()
    {
        SVGDocument document = Load(
            """
            <svg width="100" height="100">
                <path d="M 0 0 L 10 10"/>
                <rect x="0" y="0" width="10" height="10"/>
                <circle cx="5" cy="5" r="5"/>
                <ellipse cx="5" cy="5" rx="5" ry="3"/>
                <line x1="0" y1="0" x2="10" y2="10"/>
                <polygon points="0,0 10,0 5,10"/>
                <polyline points="0,0 10,0 5,10"/>
            </svg>
            """);

        Assert.Equal(7, document.Elements.Count);
        foreach (SVGElement element in document.Elements)
        {
            Assert.True(element.Path != null, $"{element.Type} has no geometry");
        }

        Assert.Equal(SVGElementType.Path, document.Elements[0].Type);
        Assert.Equal(SVGElementType.Rectangle, document.Elements[1].Type);
        Assert.Equal(SVGElementType.Circle, document.Elements[2].Type);
        Assert.Equal(SVGElementType.Ellipse, document.Elements[3].Type);
        Assert.Equal(SVGElementType.Line, document.Elements[4].Type);
        Assert.Equal(SVGElementType.Polygon, document.Elements[5].Type);
        Assert.Equal(SVGElementType.Polyline, document.Elements[6].Type);
    }

    /// A polygon closes and a polyline does not, which is the only difference between them.
    [Fact]
    public void APolygonClosesAndAPolylineDoesNot()
    {
        SVGDocument document = Load(
            """
            <svg><polygon points="0,0 10,0 5,10"/><polyline points="0,0 10,0 5,10"/></svg>
            """);

        Assert.Equal(1, CountOf(document.Elements[0].Path!, PathCommand.Close));
        Assert.Equal(0, CountOf(document.Elements[1].Path!, PathCommand.Close));
    }

    /// A trailing lone number is dropped rather than paired with a zero, which would put a stray
    /// vertex on the axis.
    [Fact]
    public void AnOddPointListDropsItsTrailingNumber() =>
        Assert.Equal(2, Load("""<svg><polyline points="0,0 10,0 5"/></svg>""")
            .Elements[0].Path!.PointCount);

    /// Either radius alone implies the other, so rx="4" is a uniformly rounded rectangle.
    [Fact]
    public void EitherCornerRadiusImpliesTheOther()
    {
        SVGDocument document = Load(
            """
            <svg>
                <rect width="20" height="20" rx="4"/>
                <rect width="20" height="20" ry="4"/>
                <rect width="20" height="20"/>
            </svg>
            """);

        Assert.Equal(4, CountOf(document.Elements[0].Path!, PathCommand.CubicTo));
        Assert.Equal(4, CountOf(document.Elements[1].Path!, PathCommand.CubicTo));
        Assert.Equal(0, CountOf(document.Elements[2].Path!, PathCommand.CubicTo));
    }

    // ---- style ----

    /// The SVG default fill is BLACK, not nothing: an element with no fill attribute still draws.
    [Fact]
    public void TheDefaultFillIsBlack()
    {
        SVGDocument document = Load("""<svg><rect width="10" height="10"/></svg>""");

        Assert.NotNull(document.Elements[0].FillColor);
        Assert.Equal(Color.Black, document.Elements[0].FillColor!.Value);
    }

    /// Explicitly none is DIFFERENT from absent, and draws nothing.
    [Fact]
    public void AnExplicitNoneFillDrawsNothing() =>
        Assert.Null(Load("""<svg><rect width="10" height="10" fill="none"/></svg>""")
            .Elements[0].FillColor);

    [Fact]
    public void TheStyleAttributesAreRead()
    {
        SVGDocument document = Load(
            """
            <svg>
                <rect width="10" height="10" fill="#ff0000" stroke="blue"
                    stroke-width="3" opacity="0.5"/>
            </svg>
            """);

        SVGElement element = document.Elements[0];
        Assert.Equal(Color.Red, element.FillColor!.Value);
        Assert.Equal(Color.Blue, element.StrokeColor!.Value);
        Assert.Equal(3.0f, element.StrokeWidth);
        Assert.True(Near(element.Opacity, 0.5f));
    }

    /// A stroke of none leaves no stroke colour, so nothing is stroked.
    [Fact]
    public void AStrokeOfNoneLeavesNoStroke() =>
        Assert.Null(Load("""<svg><rect width="10" height="10" stroke="none"/></svg>""")
            .Elements[0].StrokeColor);

    [Fact]
    public void ATransformAttributeIsParsed()
    {
        SVGDocument document = Load(
            """
            <svg><rect width="10" height="10" transform="translate(5, 5)"/></svg>
            """);

        Float2 moved = TransformPoint2D(new Float2(0, 0), document.Elements[0].Transform);
        Assert.True(Near(moved.X, 5.0f) && Near(moved.Y, 5.0f));
    }

    /// A transform that does not parse leaves the element UNTRANSFORMED rather than somewhere
    /// arbitrary.
    [Fact]
    public void AMalformedTransformIsIgnored() =>
        Assert.Equal(Float4x4.Identity(),
            Load("""<svg><rect width="10" height="10" transform="wobble(1)"/></svg>""")
                .Elements[0].Transform);

    // ---- structure ----

    [Fact]
    public void AGroupHoldsItsChildren()
    {
        SVGDocument document = Load(
            """
            <svg>
                <g transform="translate(10, 10)">
                    <rect width="10" height="10"/>
                    <circle cx="5" cy="5" r="5"/>
                </g>
            </svg>
            """);

        Assert.Single(document.Elements);
        SVGElement group = document.Elements[0];
        Assert.Equal(SVGElementType.Group, group.Type);
        Assert.True(group.IsGroup);
        Assert.Equal(2, group.Children.Count);
    }

    [Fact]
    public void GroupsNest()
    {
        SVGDocument document = Load(
            """
            <svg><g><g><rect width="10" height="10"/></g></g></svg>
            """);

        Assert.Single(document.Elements[0].Children[0].Children);
        Assert.Equal(SVGElementType.Rectangle,
            document.Elements[0].Children[0].Children[0].Type);
    }

    /// An empty group is not a group: there is nothing to draw.
    [Fact]
    public void AnEmptyGroupIsNotAGroup()
    {
        SVGDocument document = Load("<svg><g/></svg>");
        Assert.Equal(SVGElementType.Group, document.Elements[0].Type);
        Assert.False(document.Elements[0].IsGroup);
    }

    /// A self-closing element ends at its own tag. The loader looked for the '/' after it had read
    /// past "/&gt;", so an empty group was taken as open and the elements after it as its
    /// children.
    [Fact]
    public void ASelfClosingElementKeepsItsSiblingsSiblings()
    {
        SVGDocument document = Load(
            """
            <svg width="64" height="64">
                <g/>
                <rect x="0" y="0" width="4" height="4"/>
                <rect x="8" y="8" width="4" height="4"/>
                <g><rect x="1" y="1" width="2" height="2"/></g>
            </svg>
            """);

        Assert.Equal(4, document.Elements.Count);
        Assert.Equal(SVGElementType.Group, document.Elements[0].Type);
        Assert.Empty(document.Elements[0].Children);
        Assert.Equal(SVGElementType.Rectangle, document.Elements[1].Type);
        Assert.Equal(SVGElementType.Rectangle, document.Elements[2].Type);
        Assert.True(document.Elements[3].IsGroup);
        Assert.Single(document.Elements[3].Children);
    }

    /// Groups nested past the limit fail the load instead of running the stack out.
    [Fact]
    public void GroupsNestedPastTheLimitFailTheLoad()
    {
        Assert.Single(Load(Nested(100)).Elements);

        Result<SVGDocument> result = SVGLoader.Load(Nested(2000));
        Assert.True(result.TryGetError(out ErrorCode error),
            "a document nested 2000 deep loaded");
        Assert.Equal(ErrorCode.OutOfRange, error);
    }

    /// An unrecognised tag is SKIPPED rather than failing the document. Real files carry editor
    /// metadata that no renderer needs.
    [Fact]
    public void UnrecognisedTagsAreSkipped()
    {
        SVGDocument document = Load(
            """
            <svg width="100" height="100">
                <metadata><rdf:RDF>whatever</rdf:RDF></metadata>
                <sodipodi:namedview id="base" pagecolor="#ffffff"/>
                <rect width="10" height="10"/>
            </svg>
            """);

        Assert.Single(document.Elements); // only the rectangle
        Assert.Equal(SVGElementType.Rectangle, document.Elements[0].Type);
    }

    /// An unrecognised tag takes its CHILDREN with it. Skipping only the opening tag would leave
    /// them at this level and let the block's closing tag end it, dropping every sibling that
    /// follows.
    [Fact]
    public void AnUnrecognisedTagTakesItsSubtreeWithIt()
    {
        SVGDocument document = Load(
            """
            <svg>
                <style type="text/css">.cls { fill: red; }</style>
                <desc>An icon <with/> markup inside its description</desc>
                <rect width="10" height="10"/>
            </svg>
            """);

        Assert.Single(document.Elements); // the rectangle survived the two blocks
        Assert.Equal(SVGElementType.Rectangle, document.Elements[0].Type);
    }

    /// Same named blocks NEST, so the first closing tag is not necessarily the match.
    [Fact]
    public void NestedUnrecognisedTagsSkipAsAWhole() =>
        Assert.Single(Load(
            """
            <svg>
                <metadata><metadata>inner</metadata>outer</metadata>
                <rect width="10" height="10"/>
            </svg>
            """).Elements);

    /// Inside a skipped block, only a tag of the block's own name moves the nesting. A self
    /// closing child of another name once closed a level, so the skip ended early and the block's
    /// last closing tag ended the drawing's level, dropping the siblings after it.
    [Fact]
    public void ASelfClosingChildDoesNotEndTheSkipEarly() =>
        Assert.Single(Load(
            """
            <svg>
                <metadata><metadata><x/></metadata></metadata>
                <metadata><metadata/></metadata>
                <rect width="10" height="10"/>
            </svg>
            """).Elements);

    /// A '&gt;' inside a quoted attribute value does not end the tag: a title holding "a/&gt;b"
    /// once read as a self closing description, leaving its text and closing tag at the drawing's
    /// level.
    [Fact]
    public void AQuotedBracketDoesNotEndATag() =>
        Assert.Single(Load(
            """
            <svg>
                <desc title="a/>b">a description</desc>
                <rect width="10" height="10"/>
            </svg>
            """).Elements);

    /// A tag whose name merely STARTS with the skipped one does not close it.
    [Fact]
    public void ALongerNameDoesNotCloseTheSkippedTag()
    {
        SVGDocument document = Load(
            """
            <svg>
                <lineDefinitions><line x1="0" y1="0" x2="1" y2="1"/></lineDefinitions>
                <rect width="10" height="10"/>
            </svg>
            """);

        Assert.Single(document.Elements); // the line inside the block was skipped too
        Assert.Equal(SVGElementType.Rectangle, document.Elements[0].Type);
    }

    /// A comment is stepped over as one unit, so markup inside it is not drawn.
    [Fact]
    public void CommentedOutMarkupIsNotDrawn()
    {
        SVGDocument document = Load(
            """
            <svg>
                <!-- <circle cx="5" cy="5" r="5"/> a > b -->
                <rect width="10" height="10"/>
            </svg>
            """);

        Assert.Single(document.Elements);
        Assert.Equal(SVGElementType.Rectangle, document.Elements[0].Type);
    }

    /// An XML declaration and a doctype have no closing tag to look for.
    [Fact]
    public void ADeclarationAndDoctypeAreStepped()
    {
        SVGDocument document = Load(
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd">
            <svg width="100" height="100"><rect width="10" height="10"/></svg>
            """);

        Assert.Equal(100.0f, document.Width);
        Assert.Single(document.Elements);
    }

    [Fact]
    public void BothQuoteStylesWork()
    {
        SVGDocument document =
            Load("""<svg width='100' height="50"><rect width='10' height='10'/></svg>""");

        Assert.Equal(100.0f, document.Width);
        Assert.Equal(50.0f, document.Height);
        Assert.Single(document.Elements);
    }

    // ---- text ----

    [Fact]
    public void ATextElementCarriesItsContentAndStyle()
    {
        SVGDocument document = Load(
            """
            <svg><text x="10" y="20" font-size="24" text-anchor="middle"
                font-weight="bold">Hello</text></svg>
            """);

        SVGElement element = document.Elements[0];
        Assert.Equal(SVGElementType.Text, element.Type);
        Assert.Equal("Hello", element.TextContent);
        Assert.Equal(10.0f, element.TextX);
        Assert.Equal(20.0f, element.TextY);
        Assert.Equal(24.0f, element.FontSize);
        Assert.Equal(SVGTextAnchor.Middle, element.TextAnchor);
        Assert.True(element.FontBold);
    }

    /// Runs of whitespace collapse to single spaces and the ends are trimmed, so text laid out
    /// across several lines reads as one line rather than carrying the indentation.
    [Fact]
    public void TextWhitespaceIsCollapsed() =>
        Assert.Equal("Hello   world",
            Load("<svg><text x=\"0\" y=\"0\">\n\t  Hello   world\n\t</text></svg>")
                .Elements[0].TextContent);

    // ---- gradients ----

    /// A gradient registers on the DOCUMENT rather than becoming an element, so several elements
    /// can reference one.
    [Fact]
    public void AGradientRegistersOnTheDocument()
    {
        SVGDocument document = Load(
            """
            <svg>
                <defs>
                    <linearGradient id="fade" x1="0" y1="0" x2="1" y2="0">
                        <stop offset="0" stop-color="#ff0000"/>
                        <stop offset="1" stop-color="#0000ff"/>
                    </linearGradient>
                </defs>
                <rect width="10" height="10" fill="url(#fade)"/>
            </svg>
            """);

        Assert.Single(document.Elements); // the defs block emits no elements
        Assert.Single(document.Gradients);
        Assert.Equal("fade", document.Elements[0].FillGradientId);

        // Black stands in until the reference resolves, so it still draws.
        Assert.Equal(Color.Black, document.Elements[0].FillColor!.Value);

        Assert.True(document.Gradients.TryGetValue("fade", out SVGGradient? gradient));
        Assert.False(gradient.Radial);
        Assert.Equal(2, gradient.Stops.Count);
        Assert.Equal(Color.Red, gradient.Stops[0].Color);
        Assert.Equal(Color.Blue, gradient.Stops[1].Color);
    }

    [Fact]
    public void ARadialGradientTakesItsCircle()
    {
        SVGDocument document = Load(
            """
            <svg><radialGradient id="glow" cx="0.3" cy="0.7" r="0.8">
                <stop offset="0" stop-color="white"/>
            </radialGradient></svg>
            """);

        Assert.True(document.Gradients.TryGetValue("glow", out SVGGradient? gradient));
        Assert.True(gradient.Radial);
        Assert.True(Near(gradient.Cx, 0.3f));
        Assert.True(Near(gradient.Cy, 0.7f));
        Assert.True(Near(gradient.R, 0.8f));
    }

    /// A percentage becomes a fraction, which is what the geometry is in.
    [Fact]
    public void PercentagesBecomeFractions()
    {
        SVGDocument document = Load(
            """
            <svg><linearGradient id="g" x1="0%" x2="50%">
                <stop offset="25%" stop-color="red"/>
            </linearGradient></svg>
            """);

        Assert.True(document.Gradients.TryGetValue("g", out SVGGradient? gradient));
        Assert.True(Near(gradient.X2, 0.5f));
        Assert.True(Near(gradient.Stops[0].Offset, 0.25f));
    }

    /// The style form overrides the attributes, because that is what editors export and what CSS
    /// says.
    [Fact]
    public void AStopStyleOverridesItsAttributes()
    {
        SVGDocument document = Load(
            """
            <svg><linearGradient id="g">
                <stop offset="0" stop-color="red" style="stop-color:#0000ff;stop-opacity:0.5"/>
            </linearGradient></svg>
            """);

        Assert.True(document.Gradients.TryGetValue("g", out SVGGradient? gradient));
        GradientStop stop = gradient.Stops[0];
        Assert.Equal(1.0f, stop.Color.B); // the style's colour won
        Assert.True(Near(stop.Color.A, 0.5f), "and its opacity");
    }

    /// The stop opacity MULTIPLIES the colour's own alpha rather than replacing it.
    [Fact]
    public void TheStopOpacityMultipliesTheColoursAlpha()
    {
        SVGDocument document = Load(
            """
            <svg><linearGradient id="g">
                <stop offset="0" stop-color="#ff000080" stop-opacity="0.5"/>
            </linearGradient></svg>
            """);

        Assert.True(document.Gradients.TryGetValue("g", out SVGGradient? gradient));
        Assert.True(Near(gradient.Stops[0].Color.A, (128.0f / 255.0f) * 0.5f, 0.01f));
    }

    [Fact]
    public void TheSpreadMethodIsRead()
    {
        SVGDocument document = Load(
            """
            <svg>
                <linearGradient id="a" spreadMethod="repeat"><stop offset="0"/></linearGradient>
                <linearGradient id="b" spreadMethod="reflect"><stop offset="0"/></linearGradient>
                <linearGradient id="c"><stop offset="0"/></linearGradient>
            </svg>
            """);

        Assert.True(document.Gradients.TryGetValue("a", out SVGGradient? repeated));
        Assert.Equal(VGGradientSpread.Repeat, repeated.Spread);
        Assert.True(document.Gradients.TryGetValue("b", out SVGGradient? reflected));
        Assert.Equal(VGGradientSpread.Reflect, reflected.Spread);
        Assert.True(document.Gradients.TryGetValue("c", out SVGGradient? padded));
        Assert.Equal(VGGradientSpread.Pad, padded.Spread); // padded by default
    }

    [Fact]
    public void UserSpaceUnitsAreRecorded()
    {
        SVGDocument document = Load(
            """
            <svg><linearGradient id="g" gradientUnits="userSpaceOnUse" x1="0" x2="100">
                <stop offset="0"/>
            </linearGradient></svg>
            """);

        Assert.True(document.Gradients.TryGetValue("g", out SVGGradient? gradient));
        Assert.True(gradient.UserSpace);
        Assert.True(Near(gradient.X2, 100.0f), "document coordinates, not a fraction");
    }

    /// An UNNAMED gradient can never be referenced, so there is nothing to keep.
    [Fact]
    public void AnUnnamedGradientIsDiscarded()
    {
        SVGDocument document =
            Load("""<svg><linearGradient><stop offset="0"/></linearGradient></svg>""");
        Assert.Empty(document.Gradients);
        Assert.Empty(document.Elements);
    }

    /// A repeated id REPLACES, which is what a later definition means.
    [Fact]
    public void ARepeatedGradientIdReplaces()
    {
        SVGDocument document = Load(
            """
            <svg>
                <linearGradient id="g"><stop offset="0" stop-color="red"/></linearGradient>
                <linearGradient id="g"><stop offset="0" stop-color="blue"/></linearGradient>
            </svg>
            """);

        Assert.Single(document.Gradients);
        Assert.True(document.Gradients.TryGetValue("g", out SVGGradient? gradient));
        Assert.Equal(Color.Blue, gradient.Stops[0].Color);
    }

    /// A realistic icon: a view box, a group, a transform, and a couple of shapes.
    [Fact]
    public void ARealisticIconLoads()
    {
        SVGDocument document = Load(
            """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none"
                stroke="currentColor" stroke-width="2">
                <path d="M3 12h18M12 3v18"/>
                <g transform="translate(2,2)">
                    <circle cx="10" cy="10" r="8" fill="#3366cc"/>
                </g>
            </svg>
            """);

        Assert.Equal(24.0f, document.Width);
        Assert.Equal(24.0f, document.Height);
        Assert.Equal(2, document.Elements.Count);
        Assert.NotNull(document.Elements[0].Path);
        Assert.True(document.Elements[1].IsGroup);
        Assert.Equal(SVGElementType.Circle, document.Elements[1].Children[0].Type);
    }

    /// An icon written once on its root: every shape strokes white, with no fill, round ends. The
    /// paint cascades from the svg element and each group, a shape's own attribute winning.
    [Fact]
    public void PaintIsInheritedFromTheSvgElementAndGroups()
    {
        SVGDocument document = Load(
            """
            <svg viewBox="0 0 16 16" fill="none" stroke="#ffffff" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">
                <path d="M3 8h10"/>
                <g stroke="#ff0000" stroke-linecap="square">
                    <circle cx="8" cy="8" r="4"/>
                    <rect x="1" y="1" width="2" height="2" fill="blue" stroke-linejoin="bevel"/>
                </g>
            </svg>
            """);

        Assert.Equal(2, document.Elements.Count);

        SVGElement line = document.Elements[0];
        Assert.Null(line.FillColor);
        Assert.NotNull(line.StrokeColor);
        Assert.Equal(Color.White, line.StrokeColor.Value);
        Assert.True(Near(line.StrokeWidth, 1.5f));
        Assert.Equal(VGLineCap.Round, line.StrokeCap);
        Assert.Equal(VGLineJoin.Round, line.StrokeJoin);

        Assert.Equal(2, document.Elements[1].Children.Count);
        SVGElement circle = document.Elements[1].Children[0];
        Assert.Null(circle.FillColor);
        Assert.NotNull(circle.StrokeColor);
        Assert.Equal(Color.Red, circle.StrokeColor.Value); // the group's
        Assert.True(Near(circle.StrokeWidth, 1.5f), "the root's, through the group");
        Assert.Equal(VGLineCap.Square, circle.StrokeCap);
        Assert.Equal(VGLineJoin.Round, circle.StrokeJoin);

        SVGElement rect = document.Elements[1].Children[1];
        Assert.NotNull(rect.FillColor);
        Assert.Equal(Color.Blue, rect.FillColor.Value); // its own
        Assert.Equal(VGLineJoin.Bevel, rect.StrokeJoin);
    }

    [Fact]
    public void AShapeWithNoPaintOfItsOwnKeepsSvgDefaults()
    {
        SVGDocument document = Load("""<svg viewBox="0 0 8 8"><path d="M0 0h8v8z"/></svg>""");

        SVGElement shape = document.Elements[0];
        Assert.NotNull(shape.FillColor);
        Assert.Equal(Color.Black, shape.FillColor.Value);
        Assert.Null(shape.StrokeColor);
        Assert.Equal(VGLineCap.Butt, shape.StrokeCap);
        Assert.Equal(VGLineJoin.Miter, shape.StrokeJoin);
    }

    /// It was never parsed, and the fill used VG's default, even-odd: a shape drawn with nonzero in
    /// mind (overlapping subpaths, an outline with a counter wound the same way) lost its overlaps.
    [Fact]
    public void FillRuleIsReadAndInheritedNonzeroByDefault()
    {
        SVGDocument document = Load(
            """<svg viewBox="0 0 10 10"><rect width="1" height="1"/><g fill-rule="evenodd"><rect width="2" height="2"/><rect width="3" height="3" fill-rule="nonzero"/></g></svg>""");

        Assert.Equal(2, document.Elements.Count);
        Assert.Equal(FillRule.NonZero, document.Elements[0].FillRule);
        Assert.Equal(2, document.Elements[1].Children.Count);
        Assert.Equal(FillRule.EvenOdd, document.Elements[1].Children[0].FillRule);
        Assert.Equal(FillRule.NonZero, document.Elements[1].Children[1].FillRule);
    }

    /// "1e999" read as infinity, and geometry built from an infinite coordinate is NaN throughout.
    [Fact]
    public void ANumberTooBigForAFloatIsRefusedNotReadAsInfinity()
    {
        PathBuilder builder = new PathBuilder();
        Assert.True(SVGPathParser.Parse("M 0 0 L 1e999 0", builder).IsError);

        SVGDocument document = Load(
            """<svg viewBox="0 0 10 10"><rect width="1e999" height="1"/><rect width="2" height="2"/></svg>""");

        foreach (SVGElement element in document.Elements)
        {
            if (element.Path == null)
            {
                continue;
            }

            Rectangle bounds = element.Path.GetBounds();
            Assert.True(float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height));
        }
    }

    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    private static SVGDocument Load(string content)
    {
        Assert.True(SVGLoader.Load(content).TryGetValue(out SVGDocument? document),
            "the document did not load");
        return document;
    }

    private static int CountOf(Path path, PathCommand wanted)
    {
        int count = 0;
        foreach (PathCommand command in path.Commands)
        {
            if (command == wanted)
            {
                count++;
            }
        }

        return count;
    }

    private static string Nested(int depth)
    {
        StringBuilder svg = new StringBuilder();
        svg.Append("<svg width=\"8\" height=\"8\">");
        for (int i = 0; i < depth; i++)
        {
            svg.Append("<g>");
        }

        svg.Append("<rect width=\"1\" height=\"1\"/>");
        for (int i = 0; i < depth; i++)
        {
            svg.Append("</g>");
        }

        svg.Append("</svg>");
        return svg.ToString();
    }
}
