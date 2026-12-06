using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG.Tests;

/// Parsing transform attributes.
public class SVGTransformParserTests
{
    [Fact]
    public void AnEmptyTransformIsIdentity()
    {
        Assert.True(SVGTransformParser.Parse("").TryGetValue(out Float4x4 matrix));
        Assert.Equal(Float4x4.Identity(), matrix);
    }

    [Fact]
    public void TranslateMovesThePoint()
    {
        Assert.True(NearPoint(Apply("translate(10, 20)", new Float2(0, 0)), new Float2(10, 20)));
        Assert.True(NearPoint(Apply("translate(10,20)", new Float2(5, 5)), new Float2(15, 25)));
    }

    /// One argument moves along X only, and the Y defaults to zero.
    [Fact]
    public void TranslateDefaultsItsSecondArgumentToZero() =>
        Assert.True(NearPoint(Apply("translate(10)", new Float2(0, 0)), new Float2(10, 0)));

    [Fact]
    public void ScaleMultipliesThePoint() =>
        Assert.True(NearPoint(Apply("scale(2, 3)", new Float2(1, 1)), new Float2(2, 3)));

    /// One argument scales UNIFORMLY, which is the opposite of translate's default and the kind of
    /// asymmetry that is easy to get wrong.
    [Fact]
    public void ScaleDefaultsToUniform() =>
        Assert.True(NearPoint(Apply("scale(2)", new Float2(1, 1)), new Float2(2, 2)));

    [Fact]
    public void RotateTurnsAboutTheOrigin()
    {
        Assert.True(NearPoint(Apply("rotate(90)", new Float2(1, 0)), new Float2(0, 1)));
        Assert.True(NearPoint(Apply("rotate(180)", new Float2(1, 0)), new Float2(-1, 0)));
    }

    /// With a centre it turns about THAT point, which is three factors rather than one.
    [Fact]
    public void RotateAboutAPointLeavesThatPointAlone()
    {
        Float2 centre = new Float2(50, 50);
        Assert.True(NearPoint(Apply("rotate(90, 50, 50)", centre), centre));

        // And a point beside it swings around.
        Assert.True(NearPoint(Apply("rotate(90, 50, 50)", new Float2(51, 50)),
            new Float2(50, 51)));
    }

    [Fact]
    public void SkewShearsAlongOneAxis()
    {
        // A skew along X displaces X by Y, so a point on the X axis does not move.
        Assert.True(NearPoint(Apply("skewX(45)", new Float2(1, 0)), new Float2(1, 0)));
        Assert.True(NearPoint(Apply("skewX(45)", new Float2(0, 1)), new Float2(1, 1)));

        Assert.True(NearPoint(Apply("skewY(45)", new Float2(0, 1)), new Float2(0, 1)));
        Assert.True(NearPoint(Apply("skewY(45)", new Float2(1, 0)), new Float2(1, 1)));
    }

    /// The six values are the linear part in column order, then the translation.
    [Fact]
    public void MatrixTakesItsSixValues()
    {
        // A scale of two with a translation of ten and twenty.
        Assert.True(NearPoint(Apply("matrix(2, 0, 0, 2, 10, 20)", new Float2(1, 1)),
            new Float2(12, 22)));
        Assert.True(NearPoint(Apply("matrix(1,0,0,1,0,0)", new Float2(3, 4)), new Float2(3, 4)),
            "the identity");
    }

    /// Functions COMPOSE left to right as written: the leftmost is applied last, so translate then
    /// scale scales the point and then moves it.
    [Fact]
    public void FunctionsComposeLeftToRight()
    {
        Assert.True(NearPoint(Apply("translate(10, 0) scale(2)", new Float2(1, 0)),
            new Float2(12, 0)));

        // The other order scales the translation too.
        Assert.True(NearPoint(Apply("scale(2) translate(10, 0)", new Float2(1, 0)),
            new Float2(22, 0)));
    }

    [Fact]
    public void SeparatorsAreFlexible()
    {
        Float2 expected = new Float2(12, 22);
        Assert.True(NearPoint(Apply("translate(10,20) scale(2)", new Float2(1, 1)), expected));
        Assert.True(NearPoint(Apply("translate(10 20) scale(2)", new Float2(1, 1)), expected));
        Assert.True(NearPoint(Apply("  translate( 10 , 20 )   scale( 2 )  ", new Float2(1, 1)),
            expected));
        Assert.True(NearPoint(Apply("translate(10,20)\n\tscale(2)", new Float2(1, 1)), expected));
    }

    [Fact]
    public void NegativeAndFractionalValuesParse()
    {
        Assert.True(NearPoint(Apply("translate(-10, -20)", new Float2(0, 0)),
            new Float2(-10, -20)));
        Assert.True(NearPoint(Apply("scale(0.5)", new Float2(4, 4)), new Float2(2, 2)));
        Assert.True(NearPoint(Apply("translate(1e2, 0)", new Float2(0, 0)), new Float2(100, 0)));
    }

    /// A malformed transform FAILS rather than being partly applied, so an importer does not place
    /// an element somewhere arbitrary.
    [Theory]
    [InlineData("translate")]
    [InlineData("translate(")]
    [InlineData("translate(10")]
    [InlineData("translate(10, 20")]
    [InlineData("rotate()")]
    [InlineData("matrix(1,2,3)")]
    [InlineData("wobble(10)")]
    [InlineData("scale(abc)")]
    public void MalformedTransformsFail(string text) =>
        Assert.True(SVGTransformParser.Parse(text).IsError, $"'{text}' should not parse");

    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    private static bool NearPoint(Float2 a, Float2 b, float epsilon = 0.001f)
        => Near(a.X, b.X, epsilon) && Near(a.Y, b.Y, epsilon);

    /// Where a point lands after the transform, which is the only thing a transform is for.
    private static Float2 Apply(string transform, Float2 point)
    {
        Assert.True(SVGTransformParser.Parse(transform).TryGetValue(out Float4x4 matrix),
            $"'{transform}' did not parse");
        return TransformPoint2D(point, matrix);
    }
}
