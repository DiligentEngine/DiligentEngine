using Diligent.Core;
using Diligent.VG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

// The box properties from sheets, per property: several box shadows, transform functions about an
// origin, gradients with angles and stops, and a border per side; each parsed, applied to the node,
// and drawn.

/// The box properties a sheet sets: shadows, transforms, gradients and borders, applied and drawn.
///
/// ALL SEVEN CASES OF THE BEEF SUITE.
public class BoxStyleTests
{
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        NodeFixtures.Near(a, b, epsilon);

    /// A 100 x 50 box styled by `css` (its rules on `box`).
    private static UIWidget Styled(string css)
    {
        UIWidget w = StyleFixtures.Widget("box");
        w.Size = new Float2(100.0f, 50.0f);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        StyleApplier.ApplyStyle(w, rs);
        return w;
    }

    private static Float2 Mapped(Node node, Float2 p) => node.Transform.TransformPoint(p);

    [Fact]
    public void SeveralBoxShadowsOuterAndInsetWithSpread()
    {
        UIWidget w = Styled(
            "box { box-shadow: 2px 4px 6px 1px rgba(0,0,0,0.5), inset 0 0 3px #ff0000; }");

        NodeBox area = w.Box;
        Assert.Equal(2, area.Shadows.Count);
        Assert.True(Near(area.Shadows[0].Offset.X, 2.0f));
        Assert.True(Near(area.Shadows[0].Offset.Y, 4.0f));
        Assert.True(Near(area.Shadows[0].Blur, 6.0f));
        Assert.True(Near(area.Shadows[0].Spread, 1.0f));
        Assert.True(Near(area.Shadows[0].ShadowColor.A, 0.5f));
        Assert.False(area.Shadows[0].Inset);
        Assert.True(area.Shadows[1].Inset);
        Assert.True(Near(area.Shadows[1].ShadowColor.R, 1.0f));

        // Drawn: one box-shadow draw per shadow (the outer under the box, the inset over its fill).
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        w.Draw(dc);
        int shadowDraws = 0;
        foreach (VGCommand cmd in canvas.GetBatch().Commands)
        {
            shadowDraws += (cmd.DrawMode == VGDrawMode.BoxShadow) ? 1 : 0;
        }

        Assert.True(shadowDraws >= 1);

        // none clears them; a malformed list is not applied.
        {
            UIWidget none = Styled("box { box-shadow: none; }");
            Assert.Empty(none.Box.Shadows);
        }

        {
            UIWidget malformed = Styled("box { box-shadow: 1px; }");
            Assert.Empty(malformed.Box.Shadows);
        }
    }

    [Fact]
    public void TransformFunctionsApplyLeftToRightAboutTheOrigin()
    {
        // rotate(90deg) about the centre (50, 25): the top-left corner goes to (75, -25).
        {
            UIWidget w = Styled("box { transform: rotate(90deg); }");
            Float2 p = Mapped(w, new Float2(0.0f, 0.0f));
            Assert.True(Near(p.X, 75.0f));
            Assert.True(Near(p.Y, -25.0f));
        }

        // A translation in percentages of the box's own size, and in pixels.
        {
            UIWidget w = Styled("box { transform: translate(50%, 10px); }");
            Float2 p = Mapped(w, new Float2(0.0f, 0.0f));
            Assert.True(Near(p.X, 50.0f));
            Assert.True(Near(p.Y, 10.0f));

            // The percentage follows the size.
            w.Size = new Float2(200.0f, 50.0f);
            Assert.True(Near(Mapped(w, new Float2(0.0f, 0.0f)).X, 100.0f));
        }

        // scale about the top-left corner, then skew about it.
        {
            UIWidget w = Styled("box { transform: scale(2, 3); transform-origin: left top; }");
            Float2 p = Mapped(w, new Float2(10.0f, 10.0f));
            Assert.True(Near(p.X, 20.0f));
            Assert.True(Near(p.Y, 30.0f));
        }

        {
            UIWidget w = Styled("box { transform: skewX(45deg); transform-origin: 0 0; }");
            Float2 p = Mapped(w, new Float2(0.0f, 10.0f));

            // x moves by tan(45deg) times y.
            Assert.True(Near(p.X, 10.0f));
            Assert.True(Near(p.Y, 10.0f));
        }

        // Order: translate then scale differs from scale then translate.
        {
            UIWidget a = Styled(
                "box { transform: translate(10px, 0) scale(2); transform-origin: 0 0; }");

            UIWidget b = Styled(
                "box { transform: scale(2) translate(10px, 0); transform-origin: 0 0; }");

            Assert.True(Near(Mapped(a, new Float2(0.0f, 0.0f)).X, 10.0f));
            Assert.True(Near(Mapped(b, new Float2(0.0f, 0.0f)).X, 20.0f));
        }

        // matrix(), and none.
        {
            UIWidget w = Styled("box { transform: matrix(1, 0, 0, 1, 5, 6); }");
            Float2 p = Mapped(w, new Float2(0.0f, 0.0f));
            Assert.True(Near(p.X, 5.0f));
            Assert.True(Near(p.Y, 6.0f));
            UIWidget none = Styled("box { transform: none; }");
            Assert.True(none.Transform.IsIdentity);
        }

        // A transform moves hit testing with the drawing.
        {
            UIWidget w = Styled("box { transform: translate(200px, 0); }");
            Assert.True(w.PointInside(new Float2(250.0f, 25.0f)));
            Assert.False(w.PointInside(new Float2(50.0f, 25.0f)));
        }
    }

    [Fact]
    public void GradientsFromSheetsTakeAnglesSidesAndStops()
    {
        {
            UIWidget w = Styled(
                "box { background: linear-gradient(90deg, red, blue 75%), #00ff00; }");

            NodeBox area = w.Box;

            // The bottom layer's colour.
            Assert.True(Near(area.BackgroundColor.G, 1.0f));
            Assert.Single(area.Layers);
            BoxGradient g = area.Layers[0].Gradient;
            Assert.Equal(BoxGradientKind.Linear, g.Kind);
            Assert.True(Near(g.Angle, 1.5707963f));
            Assert.Equal(2, g.Stops.Count);
            Assert.True(Near(g.Stops[0].Offset, 0.0f));
            Assert.True(Near(g.Stops[1].Offset, 0.75f));
            Assert.True(Near(g.Stops[1].Color.B, 1.0f));
        }

        {
            // `to bottom right` points down and right (135deg); unplaced stops space evenly.
            UIWidget w = Styled(
                "box { background-image: linear-gradient(to bottom right, red, #00ff00, blue); }");

            Assert.Single(w.Box.Layers);
            BoxGradient g = w.Box.Layers[0].Gradient;
            Assert.True(Near(g.Angle, 2.3561945f));
            Assert.Equal(3, g.Stops.Count);
            Assert.True(Near(g.Stops[1].Offset, 0.5f));
        }

        {
            UIWidget w = Styled(
                "box { background-image: radial-gradient(circle, white, black),"
                + " repeating-conic-gradient(from 90deg, red 0%, blue 25%); }");

            NodeBox area = w.Box;
            Assert.Equal(2, area.Layers.Count);
            Assert.Equal(BoxGradientKind.Radial, area.Layers[0].Gradient.Kind);
            Assert.Equal(BoxGradientKind.Conic, area.Layers[1].Gradient.Kind);
            Assert.True(area.Layers[1].Gradient.Repeating);
            Assert.True(Near(area.Layers[1].Gradient.Angle, 1.5707963f));
        }

        // A gradient with a single stop, or an unknown direction, is not applied.
        {
            UIWidget single = Styled("box { background-image: linear-gradient(red); }");
            Assert.Empty(single.Box.Layers);
            UIWidget nowhere = Styled(
                "box { background-image: linear-gradient(to nowhere, red, blue); }");

            Assert.Empty(nowhere.Box.Layers);
        }

        // Drawn through a gradient fill.
        UIWidget drawn = Styled("box { background-image: linear-gradient(red, blue); }");
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        drawn.Draw(dc);
        Assert.NotEmpty(canvas.GetBatch().Vertices);
    }

    [Fact]
    public void ARadialGradientsShapeExtentAndCentreAndTheRadiiTheyMake()
    {
        {
            // No lead: CSS's ellipse to the farthest corner, at the centre.
            BoxGradient g = Styled("box { background-image: radial-gradient(white, black); }")
                .Box.Layers[0].Gradient;
            Assert.False(g.Circle);
            Assert.Equal(BoxRadialExtent.FarthestCorner, g.Extent);
            Assert.True(Near(g.CenterX.Resolve(100.0f), 50.0f));
            Assert.True(Near(g.CenterY.Resolve(50.0f), 25.0f));
        }

        {
            UIWidget w = Styled(
                "box { background-image: radial-gradient(circle closest-side, white, black),"
                + " radial-gradient(farthest-side ellipse at left 10px, white, black),"
                + " radial-gradient(closest-corner at 25% 75%, white, black),"
                + " radial-gradient(at right, white, black); }");
            NodeBox area = w.Box;
            Assert.Equal(4, area.Layers.Count);
            Assert.True(area.Layers[0].Gradient.Circle);
            Assert.Equal(BoxRadialExtent.ClosestSide, area.Layers[0].Gradient.Extent);
            BoxGradient second = area.Layers[1].Gradient;
            Assert.False(second.Circle);
            Assert.Equal(BoxRadialExtent.FarthestSide, second.Extent);
            Assert.True(Near(second.CenterX.Resolve(100.0f), 0.0f));
            Assert.True(Near(second.CenterY.Resolve(50.0f), 10.0f));
            Assert.Equal(BoxRadialExtent.ClosestCorner, area.Layers[2].Gradient.Extent);
            Assert.True(Near(area.Layers[2].Gradient.CenterX.Resolve(100.0f), 25.0f));
            Assert.True(Near(area.Layers[2].Gradient.CenterY.Resolve(50.0f), 37.5f));
            Assert.True(Near(area.Layers[3].Gradient.CenterX.Resolve(100.0f), 100.0f));
            Assert.True(Near(area.Layers[3].Gradient.CenterY.Resolve(50.0f), 25.0f));
        }

        // An explicit size, a shape or extent given twice, and an unknown word are refused, never
        // drawn as something else.
        string[] refused =
        [
            "circle 40px", "circle circle", "closest-side farthest-side", "nearest-side", "circle at",
        ];
        foreach (string lead in refused)
        {
            Assert.Empty(Styled($"box {{ background-image: radial-gradient({lead}, white, black); }}")
                .Box.Layers);
        }

        // The radii, in a 100 x 50 box.
        Float2 size = new Float2(100.0f, 50.0f);
        Float2 centre = new Float2(50.0f, 25.0f);
        static bool NearBoth(Float2 r, float x, float y) => Near(r.X, x, 1e-3f) && Near(r.Y, y, 1e-3f);
        Assert.True(NearBoth(BoxGradient.RadialRadii(true, BoxRadialExtent.ClosestSide, centre, size), 25.0f, 25.0f));
        Assert.True(NearBoth(BoxGradient.RadialRadii(true, BoxRadialExtent.FarthestSide, centre, size), 50.0f, 50.0f));
        Assert.True(NearBoth(BoxGradient.RadialRadii(false, BoxRadialExtent.ClosestSide, centre, size), 50.0f, 25.0f));
        float diagonal = CoreMath.Sqrt((50.0f * 50.0f) + (25.0f * 25.0f));
        Assert.True(NearBoth(BoxGradient.RadialRadii(true, BoxRadialExtent.FarthestCorner, centre, size),
            diagonal, diagonal));

        // An ellipse to a corner keeps the sides' ratio and passes through the corner: sqrt 2 times
        // them.
        Assert.True(NearBoth(BoxGradient.RadialRadii(false, BoxRadialExtent.FarthestCorner, centre, size),
            50.0f * CoreMath.Sqrt(2.0f), 25.0f * CoreMath.Sqrt(2.0f)));

        // Off centre the closest and farthest differ.
        Float2 off = new Float2(10.0f, 10.0f);
        Assert.True(NearBoth(BoxGradient.RadialRadii(true, BoxRadialExtent.ClosestSide, off, size), 10.0f, 10.0f));
        Assert.True(NearBoth(BoxGradient.RadialRadii(true, BoxRadialExtent.FarthestSide, off, size), 90.0f, 90.0f));
        Assert.True(NearBoth(BoxGradient.RadialRadii(false, BoxRadialExtent.FarthestSide, off, size), 90.0f, 40.0f));
        Assert.True(NearBoth(BoxGradient.RadialRadii(true, BoxRadialExtent.ClosestCorner, off, size),
            CoreMath.Sqrt(200.0f), CoreMath.Sqrt(200.0f)));
        Float2 far = BoxGradient.RadialRadii(false, BoxRadialExtent.FarthestCorner, off, size);
        Assert.True(Near((90.0f / far.X * (90.0f / far.X)) + (40.0f / far.Y * (40.0f / far.Y)), 1.0f, 1e-4f));
        Assert.True(Near(far.X / far.Y, 90.0f / 40.0f, 1e-4f));

        // At an edge a closest side is no size.
        Assert.True(NearBoth(BoxGradient.RadialRadii(false, BoxRadialExtent.ClosestSide,
            new Float2(0.0f, 25.0f), size), 0.0f, 25.0f));

        // An ellipse's ring is 1 at each radius on its axis.
        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(50.0f, 25.0f), 40.0f) { RadiusY = 10.0f };
        Rectangle bounds = new Rectangle(0.0f, 0.0f, 100.0f, 50.0f);
        Assert.True(Near(fill.GetParameterAt(new Float2(90.0f, 25.0f), bounds), 1.0f));
        Assert.True(Near(fill.GetParameterAt(new Float2(50.0f, 35.0f), bounds), 1.0f));
        Assert.True(Near(fill.GetParameterAt(new Float2(50.0f, 30.0f), bounds), 0.5f));

        // Drawn, including one off centre.
        UIWidget drawn = Styled(
            "box { background-image: radial-gradient(circle farthest-side at 20% 30%, white, black); }");
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        drawn.Draw(dc);
        Assert.NotEmpty(canvas.GetBatch().Vertices);
    }

    [Fact]
    public void ABorderPerSideEachItsOwnWidthStyleAndColour()
    {
        UIWidget w = Styled(
            "box { border: 1px solid #808080; border-top: 3px solid red;"
            + " border-left: 4px dashed blue; border-bottom-style: none;"
            + " border-radius: 2 4 6 8; }");

        NodeBox area = w.Box;
        Assert.True(Near(area.BorderWidths.Top, 3.0f));
        Assert.True(Near(area.BorderWidths.Right, 1.0f));

        // Style none: no border.
        Assert.True(Near(area.BorderWidths.Bottom, 0.0f));
        Assert.True(Near(area.BorderWidths.Left, 4.0f));
        Assert.True(Near(area.BorderColors.Top.R, 1.0f));
        Assert.True(Near(area.BorderColors.Left.B, 1.0f));
        Assert.True(Near(area.BorderColors.Right.R, 128.0f / 255.0f));
        Assert.True(Near(area.Radii.TopLeft, 2.0f));
        Assert.True(Near(area.Radii.TopRight, 4.0f));
        Assert.True(Near(area.Radii.BottomRight, 6.0f));
        Assert.True(Near(area.Radii.BottomLeft, 8.0f));

        // border-width and border-color take one to four values, in CSS's side order.
        UIWidget sides = Styled(
            "box { border-style: solid; border-width: 1 2 3; border-color: red blue; }");

        // Three values: left is right.
        Assert.True(Near(sides.Box.BorderWidths.Left, 2.0f));
        Assert.True(Near(sides.Box.BorderWidths.Bottom, 3.0f));

        // Two values: bottom is top.
        Assert.True(Near(sides.Box.BorderColors.Bottom.R, 1.0f));
        Assert.True(Near(sides.Box.BorderColors.Left.B, 1.0f));

        // A radius in percent is of the box's smaller side.
        UIWidget round = Styled("box { border-radius: 50%; background-color: red; }");
        Assert.True(Near(round.Box.Radii.TopLeft, 25.0f));
    }

    [Fact]
    public void ARepeatingGradientRepeatsTheSpanOfItsStops()
    {
        // Stops over the first quarter: the line is cut to that quarter, so across the box the
        // gradient parameter runs to 4 (four repeats), on VG's repeat spread.
        UIWidget w = Styled(
            "box { background: repeating-linear-gradient(90deg, red 0%, blue 25%); }");

        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        w.Draw(dc);
        bool repeating = false;
        foreach (VGCommand cmd in canvas.GetBatch().Commands)
        {
            repeating = repeating || (cmd.GradientSpread == VGGradientSpread.Repeat);
        }

        Assert.True(repeating);
        float maxU = 0.0f;
        foreach (VGVertex v in canvas.GetBatch().Vertices)
        {
            maxU = CoreMath.Max(maxU, v.TexCoord.X);
        }

        // Approx(4) with an epsilon of 0.05.
        Assert.True(CoreMath.Abs(maxU - 4.0f) < 0.05f * (1.0f + 4.0f));
    }

    [Fact]
    public void ASharpOuterRingPaintsOnlyOutsideTheBoxSoABoxWithNoBackgroundShowsWhatIsBehindIt()
    {
        // A focus ring on a field with no background (a search field inside its frame).
        UIWidget w = Styled("box { box-shadow: 0 0 0 2px #ff00ff; }");
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        w.Draw(dc);
        VGBatch batch = canvas.GetBatch();
        int ringTriangles = 0;
        int inside = 0;
        for (int i = 0; i + 2 < batch.Indices.Count; i += 3)
        {
            VGVertex a = batch.Vertices[(int)batch.Indices[i]];
            VGVertex b = batch.Vertices[(int)batch.Indices[i + 1]];
            VGVertex c = batch.Vertices[(int)batch.Indices[i + 2]];
            if ((a.Color.R != 1.0f) || (a.Color.G != 0.0f) || (a.Color.B != 1.0f))
            {
                continue;
            }

            ringTriangles++;
            Float2 centre = new Float2(
                (a.Position.X + b.Position.X + c.Position.X) / 3.0f,
                (a.Position.Y + b.Position.Y + c.Position.Y) / 3.0f);

            // Inside the 100 x 50 box by more than the anti-aliasing fringe.
            if ((centre.X > 1.0f) && (centre.X < 99.0f)
                && (centre.Y > 1.0f) && (centre.Y < 49.0f))
            {
                inside++;
            }
        }

        Assert.True(ringTriangles > 0);
        Assert.Equal(0, inside);
    }

    /// Two shapes smoothed along one outer curve leave the background's colour outside the border.
    [Fact]
    public void ABackgroundUnderASolidBorderIsOneBoxWithItSoNoBackgroundShowsPastARoundedCorner()
    {
        UIWidget w = Styled(
            "box { background-color: #ff0000; border: 3px solid #000000; border-radius: 6px; }");

        VGContext canvas = new VGContext();
        canvas.SetAnalyticBoxes(true);
        DrawContext dc = new DrawContext(canvas);
        w.Draw(dc);
        VGBatch batch = canvas.GetBatch();

        // One quad.
        Assert.Equal(6, batch.BoxVertices.Count);
        Assert.True(CoreMath.Abs(batch.BoxVertices[0].Fill.R - 1.0f) < 0.001f);
        Assert.True(CoreMath.Abs(batch.BoxVertices[0].BorderTop.A - 1.0f) < 0.001f);

        // A dashed border is drawn apart, over the background.
        UIWidget dashed = Styled(
            "box { background-color: #ff0000; border: 3px dashed #000000; border-radius: 6px; }");

        VGContext other = new VGContext();
        other.SetAnalyticBoxes(true);
        DrawContext odc = new DrawContext(other);
        dashed.Draw(odc);

        // The background alone.
        Assert.Equal(6, other.GetBatch().BoxVertices.Count);
        Assert.True(CoreMath.Abs(other.GetBatch().BoxVertices[0].BorderTop.A) < 0.001f);
    }
}
