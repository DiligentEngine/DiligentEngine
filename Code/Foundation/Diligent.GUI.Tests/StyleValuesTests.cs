using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The typed style values: colours in every notation, var() substitution, and the value grammars
/// the box properties need, which are angles, shadows, filters, transforms, gradients, background
/// layers and side lists.
///
/// FOUR OF THESE CASES ARE THE BEEF'S, the three colour ones and the variables one.
/// StyleValuesTests.bf keeps nine, every one of which goes through StyleValue the CLASS,
/// ParseStyleValue or ExpandStyleShorthand, all three of them in StyleProperties.bf, and four of
/// those nine are already answered here by LayoutStyleTests and MotionTests.
///
/// THE REST ARE MINE, because StyleValue.bf's own parsers had no reachable test: the Beef reached
/// them through ParseStyleValue, which is StyleProperties', or through BoxStyleTests, which builds
/// a widget and a sheet. Landing 917 lines of parser on four cases that touch one of its functions
/// would not have been porting it.
public class StyleValuesTests
{
    private static bool Near(float a, float b, float epsilon = 1.0e-5f) =>
        MathF.Abs(a - b) <= epsilon;

    private static bool SameColor(Color? c, float r, float g, float b, float a) =>
        c.HasValue && Near(c.Value.R, r) && Near(c.Value.G, g) && Near(c.Value.B, b)
        && Near(c.Value.A, a);

    [Fact]
    public void NamedColorsParse()
    {
        Assert.Equal(Color.Red, CSSValues.ParseColor("red")!.Value);
        Assert.Equal(Color.Transparent, CSSValues.ParseColor(" transparent ")!.Value);
        Assert.Equal(new Color(1.0f, 0.647f, 0.0f, 1.0f), CSSValues.ParseColor("orange")!.Value);
        Assert.Equal(new Color(0.5f, 0.5f, 0.5f, 1.0f), CSSValues.ParseColor("grey")!.Value);
        Assert.Null(CSSValues.ParseColor("chartreuse"));
        Assert.Null(CSSValues.ParseColor(string.Empty));
    }

    [Fact]
    public void HexColorsParseInEachLength()
    {
        Assert.Equal(new Color(1.0f, 0.0f, 0.0f, 1.0f), CSSValues.ParseColor("#f00")!.Value);
        Assert.Equal(new Color(0.0f, 128.0f / 255.0f, 1.0f, 1.0f),
            CSSValues.ParseColor("#0080ff")!.Value);
        Assert.Equal(
            new Color(17.0f / 255.0f, 34.0f / 255.0f, 51.0f / 255.0f, 68.0f / 255.0f),
            CSSValues.ParseColor("#11223344")!.Value);
        Assert.Equal(new Color(171.0f / 255.0f, 205.0f / 255.0f, 239.0f / 255.0f, 1.0f),
            CSSValues.ParseColor("#ABCDEF")!.Value);

        Assert.Null(CSSValues.ParseColor("#12"));
        Assert.Null(CSSValues.ParseColor("#ggg"));
        Assert.Null(CSSValues.ParseColor("#12345"));
    }

    [Fact]
    public void RgbAndHslFunctionsParse()
    {
        Assert.Equal(new Color(1.0f, 0.0f, 0.0f, 1.0f),
            CSSValues.ParseColor("rgb(255, 0, 0)")!.Value);
        Assert.Equal(new Color(0.0f, 0.0f, 1.0f, 0.5f),
            CSSValues.ParseColor("rgba(0, 0, 255, 0.5)")!.Value);
        Assert.Null(CSSValues.ParseColor("rgb(255, x, 0)"));

        // hsl: hue in degrees, saturation and lightness as percentages; a space list with a slash
        // before the alpha too.
        Assert.True(SameColor(CSSValues.ParseColor("hsl(120, 100%, 50%)"), 0.0f, 1.0f, 0.0f, 1.0f));
        Assert.True(SameColor(CSSValues.ParseColor("hsla(0deg 100% 50% / 50%)"), 1.0f, 0.0f, 0.0f,
            0.5f));
        Assert.True(SameColor(CSSValues.ParseColor("hsl(240, 100%, 25%)"), 0.0f, 0.0f, 0.5f, 1.0f));
        Assert.True(SameColor(CSSValues.ParseColor("hsl(0, 0%, 100%)"), 1.0f, 1.0f, 1.0f, 1.0f));
        Assert.Null(CSSValues.ParseColor("hsl(120, 100%)"));

        // color-mix: half and half by default, or by the percentages given.
        Assert.True(SameColor(CSSValues.ParseColor("color-mix(in srgb, red, blue)"), 0.5f, 0.0f,
            0.5f, 1.0f));
        Assert.True(SameColor(CSSValues.ParseColor("color-mix(in srgb, red 25%, blue)"), 0.25f,
            0.0f, 0.75f, 1.0f));
        Assert.Null(CSSValues.ParseColor("color-mix(in hsl, red, blue)"));
    }

    [Fact]
    public void VariablesSubstituteNestedAndWithFallbacks()
    {
        VariableLookup lookup = (name, outValue) =>
        {
            if (name.Equals("--a", StringComparison.Ordinal))
            {
                outValue.Append("10px");
                return true;
            }

            if (name.Equals("--b", StringComparison.Ordinal))
            {
                outValue.Append("var(--a)");
                return true;
            }

            return false;
        };

        StringBuilder text = new StringBuilder();
        Assert.True(StyleValues.SubstituteVariables("calc(var(--a) + var(--missing, 4px))", lookup,
            text));
        Assert.Equal("calc(10px + 4px)", text.ToString());

        Assert.True(StyleValues.SubstituteVariables("1px var(--b)", lookup, text));
        Assert.Equal("1px 10px", text.ToString());

        Assert.False(StyleValues.SubstituteVariables("var(--missing)", lookup, text));
    }

    [Fact]
    public void AnAngleReadsEveryUnitAndABareZero()
    {
        Assert.True(Near(StyleValues.ParseAngle("90deg")!.Value, MathF.PI / 2.0f));
        Assert.True(Near(StyleValues.ParseAngle("200grad")!.Value, MathF.PI));
        Assert.True(Near(StyleValues.ParseAngle("1.5rad")!.Value, 1.5f));
        Assert.True(Near(StyleValues.ParseAngle("0.25turn")!.Value, MathF.PI / 2.0f));
        Assert.True(Near(StyleValues.ParseAngle(" 0 ")!.Value, 0.0f));

        // A bare number other than zero is not an angle, and nor is a unit it does not know.
        Assert.Null(StyleValues.ParseAngle("90"));
        Assert.Null(StyleValues.ParseAngle("90degs"));
        Assert.Null(StyleValues.ParseAngle("deg"));
        Assert.Null(StyleValues.ParseAngle(string.Empty));
    }

    [Fact]
    public void ShadowsTakeTheirLengthsInOrderAndTheKeywordAndColourAnywhere()
    {
        List<ShadowValue> shadows = [];

        // none parses and adds nothing, which is not the same as failing.
        Assert.True(StyleValues.ParseShadows("none", shadows));
        Assert.Empty(shadows);

        Assert.True(StyleValues.ParseShadows("inset 2px 3px 4px 5px red", shadows));
        ShadowValue s = Assert.Single(shadows);
        Assert.True(s.Inset);
        Assert.Equal(new LengthValue(2.0f, LengthUnit.Px), s.OffsetX);
        Assert.Equal(new LengthValue(3.0f, LengthUnit.Px), s.OffsetY);
        Assert.Equal(new LengthValue(4.0f, LengthUnit.Px), s.Blur);
        Assert.Equal(new LengthValue(5.0f, LengthUnit.Px), s.Spread);
        Assert.Equal(Color.Red, s.ShadowColor);

        // The keyword and the colour may come in either place, and a comma list is several.
        shadows.Clear();
        Assert.True(StyleValues.ParseShadows("red 1px 2px inset, 0 0 3px", shadows));
        Assert.Equal(2, shadows.Count);
        Assert.True(shadows[0].Inset);
        Assert.Equal(Color.Red, shadows[0].ShadowColor);

        // Unsaid, the colour is half-black and the spread is zero, which is why the struct is made
        // rather than defaulted.
        Assert.False(shadows[1].Inset);
        Assert.Equal(new Color(0.0f, 0.0f, 0.0f, 0.5f), shadows[1].ShadowColor);
        Assert.Equal(new LengthValue(), shadows[1].Spread);

        // One offset is not a shadow; five lengths, two colours and a negative blur are not
        // either, and a failed parse adds nothing.
        foreach (string bad in (string[])["2px", "1px 2px 3px 4px 5px", "red 1px 2px blue",
            "1px 2px -3px"])
        {
            List<ShadowValue> none = [];
            Assert.False(StyleValues.ParseShadows(bad, none), bad);
            Assert.Empty(none);
        }
    }

    [Fact]
    public void AFilterIsBlurAloneAndAPercentageIsNoAmount()
    {
        List<FilterFunction> filters = [];
        Assert.True(StyleValues.ParseFilters("none", filters));
        Assert.Empty(filters);

        Assert.True(StyleValues.ParseFilters("blur(4px)", filters));
        FilterFunction f = Assert.Single(filters);
        Assert.Equal(FilterKind.Blur, f.Kind);
        Assert.Equal(new LengthValue(4.0f, LengthUnit.Px), f.Amount);

        // No length is zero, and two blurs are a space list.
        filters.Clear();
        Assert.True(StyleValues.ParseFilters("blur() blur(2px)", filters));
        Assert.Equal(2, filters.Count);
        Assert.Equal(0.0f, filters[0].Amount.Value);

        // A percentage, a negative amount, an unknown function and a bare word are all invalid.
        foreach (string bad in (string[])["blur(50%)", "blur(-1px)", "brightness(2)", "blur"])
        {
            List<FilterFunction> none = [];
            Assert.False(StyleValues.ParseFilters(bad, none), bad);
            Assert.Empty(none);
        }
    }

    [Fact]
    public void TextEffectSizesRideAsSpreadOrBlurWithTheirOwnColour()
    {
        List<ShadowValue> outline = [];
        Assert.True(StyleValues.ParseTextEffectShadow("2px", true, outline));
        ShadowValue o = Assert.Single(outline);

        // An outline's width rides as the spread, and its colour is black unless said.
        Assert.Equal(new LengthValue(2.0f, LengthUnit.Px), o.Spread);
        Assert.Equal(new LengthValue(), o.Blur);
        Assert.Equal(new Color(0.0f, 0.0f, 0.0f, 1.0f), o.ShadowColor);

        List<ShadowValue> glow = [];
        Assert.True(StyleValues.ParseTextEffectShadow("red 6px", false, glow));
        ShadowValue g = Assert.Single(glow);

        // A glow's radius rides as the blur, and its own colour is white.
        Assert.Equal(new LengthValue(6.0f, LengthUnit.Px), g.Blur);
        Assert.Equal(new LengthValue(), g.Spread);
        Assert.Equal(Color.Red, g.ShadowColor);

        List<ShadowValue> plain = [];
        Assert.True(StyleValues.ParseTextEffectShadow("3px", false, plain));
        Assert.Equal(new Color(1.0f, 1.0f, 1.0f, 1.0f), plain[0].ShadowColor);

        // none adds nothing; a colour with no size, or a negative size, is invalid.
        List<ShadowValue> empty = [];
        Assert.True(StyleValues.ParseTextEffectShadow("none", true, empty));
        Assert.Empty(empty);
        Assert.False(StyleValues.ParseTextEffectShadow("red", true, empty));
        Assert.False(StyleValues.ParseTextEffectShadow("-1px", true, empty));
    }

    [Fact]
    public void TransformsParseEachFunctionAndComposeLeftToRight()
    {
        List<TransformFunction> fns = [];
        Assert.True(StyleValues.ParseTransforms("none", fns));
        Assert.Empty(fns);

        Assert.True(StyleValues.ParseTransforms("translate(10px, 50%) rotate(90deg)", fns));
        Assert.Equal(2, fns.Count);
        Assert.Equal(TransformKind.Translate, fns[0].Kind);
        Assert.Equal(new LengthValue(10.0f, LengthUnit.Px), fns[0].A);
        Assert.Equal(new LengthValue(50.0f, LengthUnit.Percent), fns[0].B);
        Assert.Equal(TransformKind.Rotate, fns[1].Kind);
        Assert.True(Near(fns[1].Angle, MathF.PI / 2.0f));

        // Composed for a 200 by 100 box: the translation's percentage is of the height, and the
        // rotation turns the axes.
        Transform2D m = StyleValues.ComposeTransforms(fns, new Float2(200.0f, 100.0f));
        Assert.True(Near(m.Tx, 10.0f));
        Assert.True(Near(m.Ty, 50.0f));
        Assert.True(Near(m.A, 0.0f));
        Assert.True(Near(m.B, 1.0f));

        // scale with one argument scales both ways; the axis forms set one each.
        fns.Clear();
        Assert.True(StyleValues.ParseTransforms("scale(2)", fns));
        Assert.Equal(2.0f, fns[0].ScaleX);
        Assert.Equal(2.0f, fns[0].ScaleY);

        fns.Clear();
        Assert.True(StyleValues.ParseTransforms("scaleY(3) translateX(4px) skewY(0.5rad)", fns));
        Assert.Equal(1.0f, fns[0].ScaleX);
        Assert.Equal(3.0f, fns[0].ScaleY);
        Assert.Equal(new LengthValue(4.0f, LengthUnit.Px), fns[1].A);
        Assert.Equal(new LengthValue(), fns[1].B);
        Assert.True(Near(fns[2].AngleY, 0.5f));
        Assert.Equal(0.0f, fns[2].Angle);

        // matrix takes its six numbers in order.
        fns.Clear();
        Assert.True(StyleValues.ParseTransforms("matrix(1, 2, 3, 4, 5, 6)", fns));
        Assert.Equal(TransformKind.Matrix, fns[0].Kind);
        Assert.Equal(6.0f, fns[0].M[5]);
        Transform2D made = StyleValues.ComposeTransforms(fns, new Float2(1.0f, 1.0f));
        Assert.Equal(5.0f, made.Tx);
        Assert.Equal(6.0f, made.Ty);

        // An unknown function, a wrong count and a missing argument are all invalid.
        foreach (string bad in (string[])["wobble(1)", "translate(1px, 2px, 3px)", "rotate()",
            "matrix(1, 2, 3)"])
        {
            List<TransformFunction> none = [];
            Assert.False(StyleValues.ParseTransforms(bad, none), bad);
            Assert.Empty(none);
        }
    }

    [Fact]
    public void ATransformsMatrixIsTheIdentityWhenMadeAndZeroWhenDefaulted()
    {
        // The trap the model layer fell into, asserted here: this struct's M is the identity, so
        // `default` is not what any sheet means. A defaulted one would compose to a zero matrix.
        TransformFunction made = new TransformFunction();
        Assert.Equal(1.0f, made.M[0]);
        Assert.Equal(1.0f, made.M[3]);
        Assert.Equal(1.0f, made.ScaleX);
        Assert.Equal(1.0f, made.ScaleY);

        TransformFunction zeroed = default;
        Assert.Equal(0.0f, zeroed.M[0]);
        Assert.Equal(0.0f, zeroed.ScaleX);
    }

    [Fact]
    public void TransformOriginIsTheCentreUntilSaidAndTakesItsKeywordsEitherWay()
    {
        TransformOriginValue middle = new TransformOriginValue();
        Assert.Equal(new LengthValue(50.0f, LengthUnit.Percent), middle.X);
        Assert.Equal(new LengthValue(50.0f, LengthUnit.Percent), middle.Y);

        TransformOriginValue? corner = StyleValues.ParseTransformOrigin("left top");
        Assert.NotNull(corner);
        Assert.Equal(new LengthValue(0.0f, LengthUnit.Percent), corner!.Value.X);
        Assert.Equal(new LengthValue(0.0f, LengthUnit.Percent), corner.Value.Y);

        // The vertical keyword may come first, since each names its own axis.
        TransformOriginValue? swapped = StyleValues.ParseTransformOrigin("bottom right");
        Assert.Equal(new LengthValue(100.0f, LengthUnit.Percent), swapped!.Value.X);
        Assert.Equal(new LengthValue(100.0f, LengthUnit.Percent), swapped.Value.Y);

        // center leaves its axis at the middle, and one length sets the horizontal only.
        TransformOriginValue? one = StyleValues.ParseTransformOrigin("10px");
        Assert.Equal(new LengthValue(10.0f, LengthUnit.Px), one!.Value.X);
        Assert.Equal(new LengthValue(50.0f, LengthUnit.Percent), one.Value.Y);

        TransformOriginValue? centred = StyleValues.ParseTransformOrigin("center 25%");
        Assert.Equal(new LengthValue(50.0f, LengthUnit.Percent), centred!.Value.X);
        Assert.Equal(new LengthValue(25.0f, LengthUnit.Percent), centred.Value.Y);

        Assert.Null(StyleValues.ParseTransformOrigin(string.Empty));
        Assert.Null(StyleValues.ParseTransformOrigin("1px 2px 3px"));
        Assert.Null(StyleValues.ParseTransformOrigin("sideways"));
    }

    [Fact]
    public void StopsSettleToCssPositionsSpacedEvenlyAndNeverBackwards()
    {
        // Nothing said: the first at 0, the last at 1, the ones between spaced evenly.
        List<GradientStopValue> stops =
        [
            new GradientStopValue(Color.Red, -1.0f),
            new GradientStopValue(Color.Green, -1.0f),
            new GradientStopValue(Color.Blue, -1.0f),
            new GradientStopValue(Color.White, -1.0f),
        ];

        List<GradientStopValue> settled = [];
        StyleValues.SettleStops(stops, settled);
        Assert.Equal(4, settled.Count);
        Assert.True(Near(settled[0].Position, 0.0f));
        Assert.True(Near(settled[1].Position, 1.0f / 3.0f));
        Assert.True(Near(settled[2].Position, 2.0f / 3.0f));
        Assert.True(Near(settled[3].Position, 1.0f));

        // One that would go backwards is held at the one before it.
        List<GradientStopValue> backwards =
        [
            new GradientStopValue(Color.Red, 0.5f),
            new GradientStopValue(Color.Blue, 0.2f),
        ];
        List<GradientStopValue> held = [];
        StyleValues.SettleStops(backwards, held);
        Assert.True(Near(held[1].Position, 0.5f));

        // A single stop keeps its own place at 0, and an empty list settles to nothing.
        List<GradientStopValue> one = [new GradientStopValue(Color.Red, -1.0f)];
        List<GradientStopValue> alone = [];
        StyleValues.SettleStops(one, alone);
        Assert.True(Near(Assert.Single(alone).Position, 0.0f));

        List<GradientStopValue> empty = [];
        StyleValues.SettleStops([], empty);
        Assert.Empty(empty);
    }

    [Fact]
    public void GradientsReadTheirDirectionShapeAndStops()
    {
        GradientValue g = new GradientValue();
        Assert.True(StyleValues.ParseGradient("linear-gradient(to right, red, blue 80%)", g));
        Assert.Equal(GradientKind.Linear, g.Kind);
        Assert.False(g.Repeating);

        // The CSS angle: 0 points up and turns clockwise, so "to right" is a quarter turn.
        Assert.True(Near(g.Angle, MathF.PI / 2.0f));
        Assert.Equal(2, g.Stops.Count);
        Assert.Equal(Color.Red, g.Stops[0].StopColor);
        Assert.True(Near(g.Stops[1].Position, 0.8f));

        // An angle may be written out, and the default for a linear one is downward.
        Assert.True(StyleValues.ParseGradient("linear-gradient(45deg, red, blue)", g));
        Assert.True(Near(g.Angle, MathF.PI / 4.0f));
        Assert.True(StyleValues.ParseGradient("linear-gradient(red, blue)", g));
        Assert.True(Near(g.Angle, MathF.PI));

        // A conic one starts at 0 unless `from` says otherwise, and repeating- is a prefix.
        Assert.True(StyleValues.ParseGradient("conic-gradient(red, blue)", g));
        Assert.Equal(GradientKind.Conic, g.Kind);
        Assert.True(Near(g.Angle, 0.0f));
        Assert.True(StyleValues.ParseGradient("repeating-conic-gradient(from 90deg, red, blue)",
            g));
        Assert.True(g.Repeating);
        Assert.True(Near(g.Angle, MathF.PI / 2.0f));

        Assert.True(StyleValues.ParseGradient("radial-gradient(circle, red, blue)", g));
        Assert.Equal(GradientKind.Radial, g.Kind);

        // Fewer than two stops, a stop in pixels, an unknown kind and a bad direction all fail,
        // and the gradient given is left as it was.
        GradientValue kept = new GradientValue();
        Assert.True(StyleValues.ParseGradient("linear-gradient(red, blue)", kept));
        foreach (string bad in (string[])["linear-gradient(red)", "linear-gradient(to nowhere, red, blue)",
            "linear-gradient(red 4px, blue)", "spiral-gradient(red, blue)", "red"])
        {
            Assert.False(StyleValues.ParseGradient(bad, kept), bad);
            Assert.Equal(2, kept.Stops.Count);
        }
    }

    [Fact]
    public void BackgroundLayersAreColoursGradientsOrUrls()
    {
        List<BackgroundLayer> layers = [];
        Assert.True(StyleValues.ParseBackgroundLayers("none", layers));
        Assert.Empty(layers);

        Assert.True(StyleValues.ParseBackgroundLayers(
            "linear-gradient(red, blue), url('a.png'), #102030", layers));
        Assert.Equal(3, layers.Count);
        Assert.Equal(BackgroundKind.Gradient, layers[0].Kind);
        Assert.Equal(2, layers[0].Gradient.Stops.Count);

        // The quotes come off the path, and bare ones are taken too.
        Assert.Equal(BackgroundKind.Image, layers[1].Kind);
        Assert.Equal("a.png", layers[1].Image);
        Assert.Equal(BackgroundKind.Color, layers[2].Kind);

        layers.Clear();
        Assert.True(StyleValues.ParseBackgroundLayers("url(b.png)", layers));
        Assert.Equal("b.png", Assert.Single(layers).Image);

        // A layer that is none of the three fails the whole value.
        List<BackgroundLayer> none = [];
        Assert.False(StyleValues.ParseBackgroundLayers("red, wobble(1)", none));
    }

    [Fact]
    public void SidesFillInTheCssWay()
    {
        SideParser<LengthValue> parse = token => CSSValues.ParseLengthValue(token);

        // One value is every side; two are vertical then horizontal; three leave the left to the
        // right; four are top, right, bottom, left.
        List<LengthValue> one = [];
        Assert.True(StyleValues.ParseSides("1px", parse, one));
        Assert.Equal(4, one.Count);
        Assert.All(one, v => Assert.Equal(new LengthValue(1.0f, LengthUnit.Px), v));

        List<LengthValue> two = [];
        Assert.True(StyleValues.ParseSides("1px 2px", parse, two));
        Assert.Equal(new LengthValue(1.0f, LengthUnit.Px), two[0]);
        Assert.Equal(new LengthValue(2.0f, LengthUnit.Px), two[1]);
        Assert.Equal(new LengthValue(1.0f, LengthUnit.Px), two[2]);
        Assert.Equal(new LengthValue(2.0f, LengthUnit.Px), two[3]);

        List<LengthValue> three = [];
        Assert.True(StyleValues.ParseSides("1px 2px 3px", parse, three));
        Assert.Equal(new LengthValue(3.0f, LengthUnit.Px), three[2]);
        Assert.Equal(new LengthValue(2.0f, LengthUnit.Px), three[3]);

        List<LengthValue> four = [];
        Assert.True(StyleValues.ParseSides("1px 2px 3px 4px", parse, four));
        Assert.Equal(new LengthValue(4.0f, LengthUnit.Px), four[3]);

        // Nothing, five values, or a token that does not parse: nothing is added.
        foreach (string bad in (string[])[string.Empty, "1px 2px 3px 4px 5px", "1px wide"])
        {
            List<LengthValue> fails = [];
            Assert.False(StyleValues.ParseSides(bad, parse, fails), bad);
            Assert.Empty(fails);
        }
    }
}
