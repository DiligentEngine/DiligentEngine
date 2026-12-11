using Xunit;

namespace Diligent.GUI.Tests;

/// calc(): a length as a sum of units, + and - between terms, * and / by plain numbers,
/// parentheses and nested calc(); resolved where its units are, and a transition between a calc()
/// and a plain length blending each unit.
///
/// ALL THREE CASES OF THE BEEF SUITE. The third, that a transition between a calc() and a plain
/// length blends each unit, waited on StyleInterpolationDetail.MixLength and lands with it.
public class CalcTests
{
    [Fact]
    public void SumsOfUnitsParseIntoTheirTerms()
    {
        LengthValue? a = CSSValues.ParseLengthValue("calc(100% - 20px)");
        Assert.True(a.HasValue);
        Assert.Equal(LengthUnit.Calc, a!.Value.Unit);
        Assert.True(Near(Term(a.Value, LengthUnit.Percent), 100.0f));
        Assert.True(Near(Term(a.Value, LengthUnit.Px), -20.0f));

        LengthValue? b = CSSValues.ParseLengthValue("calc(2 * (10px + 5px) - calc(1em / 2))");
        Assert.True(b.HasValue);
        Assert.True(Near(Term(b!.Value, LengthUnit.Px), 30.0f));
        Assert.True(Near(Term(b.Value, LengthUnit.Em), -0.5f));
        Assert.True(CSSValues.ParseLengthValue("calc(-2rem + 50vw)").HasValue);

        // What CSS refuses: a length times a length, a number plus a length, dividing by a length
        // or by zero, unbalanced parentheses, an unknown unit.
        string[] bad =
        [
            "calc(10px * 2px)", "calc(10px + 2)", "calc(10px / 1px)", "calc(10px / 0)",
            "calc((10px + 2px)", "calc(10pt)", "calc()",
        ];

        foreach (string text in bad)
        {
            Assert.False(CSSValues.ParseLengthValue(text).HasValue, text);
        }
    }

    [Fact]
    public void ItResolvesEachUnitAgainstItsOwnBase()
    {
        LengthContext ctx = new LengthContext
        {
            RootFontSize = 10.0f,
            ElementFontSize = 20.0f,
            ViewportWidth = 800.0f,
            ViewportHeight = 600.0f,
        };

        LengthValue v = CSSValues
            .ParseLengthValue("calc(50% + 1em + 2rem + 10vw - 5vh + 3px)")!.Value;

        // 50% of 200, 20, 20, 80, -30, 3.
        Assert.True(Near(CSSValues.ResolveLengthValue(v, ctx, 200.0f),
            100.0f + 20.0f + 20.0f + 80.0f - 30.0f + 3.0f));
        Assert.True(Near(v.PercentPart, 50.0f));

        // Base 0: the percent drops out.
        Assert.True(Near(CSSValues.ResolveLengthValue(v, ctx, 0.0f), 93.0f));
    }

    private static float Term(LengthValue v, LengthUnit unit) => v.Terms[(int)unit];

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0f + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    [Fact]
    public void ATransitionBetweenACalcAndAPlainLengthBlendsEachUnit()
    {
        LengthValue from = CSSValues.ParseLengthValue("calc(100% - 40px)")!.Value;
        LengthValue to = CSSValues.ParseLengthValue("20px")!.Value;
        Assert.True(StyleInterpolationDetail.MixLength(from, to, 0.5f, out LengthValue mid));
        Assert.Equal(LengthUnit.Calc, mid.Unit);
        Assert.True(Near(Term(mid, LengthUnit.Percent), 50.0f));
        Assert.True(Near(Term(mid, LengthUnit.Px), -10.0f));
    }
}
