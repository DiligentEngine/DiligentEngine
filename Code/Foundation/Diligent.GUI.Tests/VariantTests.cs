using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A cell's value: what each kind reads back as, how it is written for display, and how two of
/// them order, which is what a sorted column depends on.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef checks Variant through ModelTests, which builds models,
/// and Model sits inside the module's cycle. Variant is the currency of the whole MVC layer and
/// its comparison decides every sort, so it is checked here directly.
public class VariantTests
{
    [Fact]
    public void ADefaultVariantIsEmptyAndReadsAsNothing()
    {
        Variant empty = default;
        Assert.Equal(VariantType.Empty, empty.Kind);
        Assert.True(empty.IsEmpty);
        Assert.False(empty.AsBool);
        Assert.Equal(0L, empty.AsInt);
        Assert.Equal(0.0, empty.AsFloat);
        Assert.Equal(string.Empty, empty.AsString);
        Assert.Empty(empty.ToString());
    }

    [Fact]
    public void EachKindReadsBackWhatItWasGiven()
    {
        Assert.True(new Variant(true).AsBool);
        Assert.Equal(VariantType.Bool, new Variant(true).Kind);

        Assert.Equal(7L, new Variant(7L).AsInt);
        Assert.Equal(VariantType.Int, new Variant(7L).Kind);

        Assert.Equal(2.5, new Variant(2.5).AsFloat);
        Assert.Equal(VariantType.Float, new Variant(2.5).Kind);

        Assert.Equal("hello", new Variant("hello").AsString);
        Assert.Equal(VariantType.String, new Variant("hello").Kind);

        Color red = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Assert.Equal(red, new Variant(red).AsColor);
        Assert.Equal(VariantType.Color, new Variant(red).Kind);

        CurveKey[] keys = [new CurveKey(0.0f, 1.0f), new CurveKey(1.0f, 2.0f)];
        Assert.Equal(2, Variant.FromCurve(keys).AsCurve.Length);
        Assert.Equal(VariantType.Curve, Variant.FromCurve(keys).Kind);

        ColorGradient gradient = new ColorGradient();
        Assert.Same(gradient, new Variant(gradient).AsGradient);
        Assert.Equal(VariantType.Gradient, new Variant(gradient).Kind);

        // Only an empty one is empty: a false and a zero are values.
        Assert.False(new Variant(false).IsEmpty);
        Assert.False(new Variant(0L).IsEmpty);
        Assert.False(new Variant(string.Empty).IsEmpty);
    }

    [Fact]
    public void ANumberReadsAsEitherKindOfNumber()
    {
        // So a column holding both sorts and displays as numbers.
        Assert.Equal(3.0, new Variant(3L).AsFloat);
        Assert.Equal(2L, new Variant(2.75).AsInt);
        Assert.Equal(-2L, new Variant(-2.75).AsInt);

        // An int reads as a bool, which a checkbox column depends on; nothing else does.
        Assert.True(new Variant(1L).AsBool);
        Assert.False(new Variant(0L).AsBool);
        Assert.False(new Variant(1.0).AsBool);
        Assert.False(new Variant("true").AsBool);
    }

    [Fact]
    public void TextAndCurveAndGradientAnswerEmptyForAnotherKind()
    {
        Variant number = new Variant(1L);
        Assert.Equal(string.Empty, number.AsString);
        Assert.True(number.AsCurve.IsEmpty);

        // The empty gradient is shared, so two of them are the same object and neither is to be
        // changed.
        ColorGradient first = number.AsGradient;
        Assert.Empty(first.Colors);
        Assert.Same(first, new Variant(true).AsGradient);
    }

    [Fact]
    public void ADisplayStringIsWrittenForEveryKind()
    {
        Assert.Equal("true", new Variant(true).ToString());
        Assert.Equal("false", new Variant(false).ToString());
        Assert.Equal("-12", new Variant(-12L).ToString());
        Assert.Equal("hello", new Variant("hello").ToString());

        CurveKey[] keys = [new CurveKey(0.0f, 1.0f), new CurveKey(1.0f, 2.0f)];
        Assert.Equal("2 keys", Variant.FromCurve(keys).ToString());

        ColorGradient gradient = new ColorGradient();
        gradient.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        gradient.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        gradient.Alphas.Add(new GradientAlphaStop { Time = 0.0f, Alpha = 1.0f });
        Assert.Equal("2 colours, 1 alphas", new Variant(gradient).ToString());
    }

    [Fact]
    public void AFloatIsWrittenCompactAndTruncatedNotRounded()
    {
        Assert.Equal("2", new Variant(2.0).ToString());
        Assert.Equal("1.5", new Variant(1.5).ToString());
        Assert.Equal("0.125", new Variant(0.125).ToString());
        Assert.Equal("-0.25", new Variant(-0.25).ToString());

        // Three decimals at most, and the fourth is DROPPED rather than rounded into the third:
        // 0.0625 exactly, which a format string such as "0.###" would write as 0.063.
        Assert.Equal("0.062", new Variant(0.0625).ToString());
    }

    [Fact]
    public void AColourIsWrittenAsAHexCode()
    {
        Assert.Equal("#FF0000FF", new Variant(new Color(1.0f, 0.0f, 0.0f, 1.0f)).ToString());
        Assert.Equal("#00000000", new Variant(new Color(0.0f, 0.0f, 0.0f, 0.0f)).ToString());
        Assert.Equal("#008000FF", new Variant(new Color(0.0f, 0.5f, 0.0f, 1.0f)).ToString());
    }

    [Fact]
    public void NumbersCompareAcrossIntAndFloat()
    {
        Assert.Equal(-1, new Variant(1L).Compare(new Variant(2.5)));
        Assert.Equal(1, new Variant(3.5).Compare(new Variant(3L)));
        Assert.Equal(0, new Variant(4L).Compare(new Variant(4.0)));

        // And within a kind.
        Assert.Equal(-1, new Variant(1L).Compare(new Variant(2L)));
        Assert.Equal(0, new Variant(2L).Compare(new Variant(2L)));
        Assert.Equal(1, new Variant(2.0).Compare(new Variant(1.0)));
    }

    [Fact]
    public void DifferentKindsCompareByTheirKindsOrder()
    {
        // Not a meaningful order, but a total one, so a column of mixed cells sorts stably rather
        // than however the sort happens to visit them.
        Assert.Equal(-1, new Variant(true).Compare(new Variant("a")));
        Assert.Equal(1, new Variant("a").Compare(new Variant(true)));
        Assert.Equal(0, default(Variant).Compare(default));
        Assert.Equal(-1, default(Variant).Compare(new Variant(false)));

        // Bools: false before true. Strings: by their code units.
        Assert.Equal(-1, new Variant(false).Compare(new Variant(true)));
        Assert.Equal(0, new Variant(true).Compare(new Variant(true)));
        Assert.Equal(-1, new Variant("apple").Compare(new Variant("banana")));
        Assert.Equal(-1, new Variant("app").Compare(new Variant("apple")));
        Assert.Equal(0, new Variant("same").Compare(new Variant("same")));
    }

    [Fact]
    public void ColoursCompareChannelByChannel()
    {
        Variant dark = new Variant(new Color(0.5f, 0.0f, 0.0f, 1.0f));
        Variant bright = new Variant(new Color(0.5f, 0.25f, 0.0f, 1.0f));

        // Equal in red, so green decides: two colours are equal only when every channel is.
        Assert.Equal(-1, dark.Compare(bright));
        Assert.Equal(1, bright.Compare(dark));
        Assert.Equal(0, dark.Compare(new Variant(new Color(0.5f, 0.0f, 0.0f, 1.0f))));
        Assert.NotEqual(0, dark.Compare(new Variant(new Color(0.5f, 0.0f, 0.0f, 0.5f))));
    }

    [Fact]
    public void CurvesCompareByCountThenFieldByField()
    {
        CurveKey[] one = [new CurveKey(0.0f, 1.0f)];
        CurveKey[] two = [new CurveKey(0.0f, 1.0f), new CurveKey(1.0f, 2.0f)];
        Assert.Equal(-1, Variant.FromCurve(one).Compare(Variant.FromCurve(two)));

        CurveKey[] higher = [new CurveKey(0.0f, 5.0f)];
        Assert.Equal(-1, Variant.FromCurve(one).Compare(Variant.FromCurve(higher)));
        Assert.Equal(0, Variant.FromCurve(one)
            .Compare(Variant.FromCurve([new CurveKey(0.0f, 1.0f)])));

        // A tangent is a field like any other, so two curves that differ only there do not read
        // as equal.
        CurveKey[] tangent = [new CurveKey(0.0f, 1.0f, CurveKeyInterpolation.Linear, 0.5f)];
        Assert.NotEqual(0, Variant.FromCurve(one).Compare(Variant.FromCurve(tangent)));
    }

    [Fact]
    public void GradientsCompareFieldByField()
    {
        ColorGradient plain = new ColorGradient();
        plain.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));

        ColorGradient later = new ColorGradient();
        later.Colors.Add(new GradientColorStop(0.5f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));

        Assert.Equal(-1, new Variant(plain).Compare(new Variant(later)));

        ColorGradient twoStops = new ColorGradient();
        twoStops.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        twoStops.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        Assert.Equal(-1, new Variant(plain).Compare(new Variant(twoStops)));

        // The interpolation is compared BEFORE the stops, so two gradients over the same colours
        // that blend them differently order by the blend: Srgb comes before OkLab.
        ColorGradient blended = new ColorGradient();
        blended.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        blended.Interpolation = GradientInterpolation.OkLab;
        Assert.Equal(-1, new Variant(plain).Compare(new Variant(blended)));

        // A gradient equals itself, and an alpha stop counts as much as a colour one.
        Assert.Equal(0, new Variant(plain).Compare(new Variant(plain)));

        ColorGradient faded = new ColorGradient();
        faded.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        faded.Alphas.Add(new GradientAlphaStop { Time = 0.0f, Alpha = 0.5f });
        Assert.Equal(-1, new Variant(plain).Compare(new Variant(faded)));

        plain.Alphas.Add(new GradientAlphaStop { Time = 0.0f, Alpha = 0.5f });
        Assert.Equal(0, new Variant(plain).Compare(new Variant(faded)));

        // And the same alpha stop at a different alpha is a different gradient.
        faded.Alphas[0] = new GradientAlphaStop { Time = 0.0f, Alpha = 0.25f };
        Assert.Equal(1, new Variant(plain).Compare(new Variant(faded)));
    }

    [Fact]
    public void ACopyIsIndependentAndAPlainOneIsAView()
    {
        CurveKey[] keys = [new CurveKey(0.0f, 1.0f)];
        Variant view = Variant.FromCurve(keys);
        Variant snapshot = view.Copy();

        keys[0].Value = 9.0f;

        // The view is of the caller's keys, as the Beef's borrowed one was, and the copy is not.
        Assert.Equal(9.0f, view.AsCurve[0].Value);
        Assert.Equal(1.0f, snapshot.AsCurve[0].Value);

        ColorGradient gradient = new ColorGradient();
        gradient.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        Variant borrowed = new Variant(gradient);
        Variant owned = borrowed.Copy();

        gradient.Colors.Add(new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        Assert.Equal(2, borrowed.AsGradient.Colors.Count);
        Assert.Single(owned.AsGradient.Colors);
        Assert.NotSame(gradient, owned.AsGradient);

        // Text needs no copying, being immutable, and a kind with nothing to copy copies as
        // itself.
        Variant text = new Variant("hello");
        Assert.Equal("hello", text.Copy().AsString);
        Assert.Equal(5L, new Variant(5L).Copy().AsInt);
    }

    [Fact]
    public void AGradientKnowsWhetherItHoldsTheSameStops()
    {
        ColorGradient first = new ColorGradient();
        first.Colors.Add(new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        first.Alphas.Add(new GradientAlphaStop { Time = 1.0f, Alpha = 0.25f });

        ColorGradient second = new ColorGradient();
        Assert.False(first.Equals(second));

        second.Set(first);
        Assert.True(first.Equals(second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.False(first.Equals(null));

        // Set replaces what was there rather than adding to it, and setting from itself is a
        // no-op rather than a cleared gradient.
        second.Colors.Add(new GradientColorStop(0.5f, new Color(0.0f, 1.0f, 0.0f, 1.0f)));
        second.Set(first);
        Assert.Single(second.Colors);
        first.Set(first);
        Assert.Single(first.Colors);

        // The same stops blended differently are not the same gradient.
        second.Interpolation = GradientInterpolation.LinearLight;
        Assert.False(first.Equals(second));
    }

    [Fact]
    public void AGradientEvaluatesThroughCoresOwnGradient()
    {
        Color red = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Color blue = new Color(0.0f, 0.0f, 1.0f, 1.0f);

        ColorGradient gradient = new ColorGradient();
        gradient.Colors.Add(new GradientColorStop(0.0f, red));
        gradient.Colors.Add(new GradientColorStop(1.0f, blue));
        gradient.Interpolation = GradientInterpolation.Constant;

        // Constant holds a stop's colour until the next, which is the plainest thing to assert
        // without restating Core's blending here: Core's own tests cover that.
        Assert.Equal(red, gradient.Evaluate(0.0f));
        Assert.Equal(red, gradient.Evaluate(0.5f));
        Assert.Equal(blue, gradient.Evaluate(1.0f));
    }
}
