using System;
using Xunit;

namespace Diligent.GUI.Tests;

/// @media conditions evaluated against a MediaContext: one feature, a conjunction, height, the
/// empty query, resolution and input, a feature it cannot test, and a query's deep copy.
///
/// SIX CASES FROM TWO BEEF SUITES. Four are MediaQueryTests' own; the other two, resolution with
/// input and unknown features, and a query's copy, are the two EventsTests cases that were waiting
/// on this file, and they must not be ported again. MediaQueryTests.bf keeps six that need a
/// StyleSheet, a CSSParser or a widget to resolve against, and EventsTests.bf keeps five.
public class MediaQueryTests
{
    private static bool Matches(ReadOnlySpan<char> query, MediaContext context) =>
        new MediaQuery(query).Evaluate(context);

    [Fact]
    public void SingleFeature()
    {
        MediaQuery mq = new MediaQuery("(min-width: 600px)");
        Assert.Equal(1, mq.FeatureCount);
        Assert.True(mq.Evaluate(new MediaContext(800.0f, 0.0f, 96.0f)));
        Assert.False(mq.Evaluate(new MediaContext(400.0f, 0.0f, 96.0f)));

        // Inclusive.
        Assert.True(mq.Evaluate(new MediaContext(600.0f, 0.0f, 96.0f)));
    }

    [Fact]
    public void ConjunctionAnd()
    {
        MediaQuery mq = new MediaQuery("(min-width: 600px) and (max-width: 900px)");
        Assert.Equal(2, mq.FeatureCount);
        Assert.True(mq.Evaluate(new MediaContext(800.0f, 0.0f, 96.0f)));

        // Over the max, then under the min.
        Assert.False(mq.Evaluate(new MediaContext(1000.0f, 0.0f, 96.0f)));
        Assert.False(mq.Evaluate(new MediaContext(500.0f, 0.0f, 96.0f)));
    }

    [Fact]
    public void HeightFeatures()
    {
        MediaQuery mq = new MediaQuery("(max-height: 480px)");
        Assert.True(mq.Evaluate(new MediaContext(0.0f, 400.0f, 96.0f)));
        Assert.False(mq.Evaluate(new MediaContext(0.0f, 600.0f, 96.0f)));
    }

    [Fact]
    public void EmptyAlwaysMatches()
    {
        MediaQuery empty = new MediaQuery();
        Assert.True(empty.IsEmpty);
        Assert.True(empty.Evaluate(new MediaContext(0.0f, 0.0f, 0.0f)));
    }

    /// From the Beef's EventsTests, which could not reach MediaQuery until now.
    [Fact]
    public void MediaQueriesReadResolutionInputAndUnknownFeatures()
    {
        MediaContext context = new MediaContext(800.0f, 600.0f, 192.0f);
        Assert.True(Matches("(min-resolution: 2dppx)", context));
        Assert.True(Matches("(resolution: 192dpi)", context));
        Assert.True(Matches("(min-resolution: 2x)", context));
        Assert.False(Matches("(max-resolution: 1x)", context));

        context.Dpi = 96.0f;
        Assert.True(Matches("(max-resolution: 1x)", context));

        // A value it cannot read.
        Assert.False(Matches("(min-width: abc)", context));
        Assert.True(Matches("only screen and (min-width: 600px)", context));
        Assert.False(Matches("tv", context));

        // The pointer by default.
        Assert.True(Matches("(input: pointer)", context));
        context.Input = InputKind.Pad;
        Assert.True(Matches("(input: pad)", context));
        Assert.False(Matches("(input: keyboard)", context));
        Assert.False(Matches("(input: gamepad)", context));

        MediaContext wide = new MediaContext(800.0f, 600.0f, 96.0f);
        Assert.False(Matches("(aspect-ratio: 16/9)", wide));
        Assert.False(Matches("(prefers-reduced-motion)", wide));
        Assert.False(Matches("(min-width: 600px) and (hover: hover)", wide));

        // Dark by default.
        Assert.True(Matches("(prefers-color-scheme: dark)", wide));

        Assert.Equal(new MediaContext(800.0f, 600.0f, 96.0f), wide);
        Assert.NotEqual(context, wide);
    }

    /// From the Beef's EventsTests, as above.
    [Fact]
    public void AMediaQueryCopyIsItsOwn()
    {
        MediaQuery source = new MediaQuery("(min-width: 600px) and (max-width: 900px), print");
        MediaQuery copy = new MediaQuery("(orientation: portrait)");
        copy.Set(source);

        Assert.Equal(2, copy.FeatureCount);
        Assert.True(copy.Evaluate(new MediaContext(800.0f, 0.0f, 96.0f)));
        Assert.False(copy.Evaluate(new MediaContext(1000.0f, 0.0f, 96.0f)));

        copy.Set(new MediaQuery());
        Assert.True(copy.IsEmpty);
        Assert.Equal(2, source.FeatureCount);
    }

    /// Not the Beef's. A MediaContext made rather than defaulted, which is the trap the model
    /// layer fell into: its Dpi is 96 and its DarkScheme true, so `default` would describe a
    /// viewport no host has, and a dark-scheme query would read the wrong way round.
    [Fact]
    public void AMadeContextIsNotADefaultedOne()
    {
        MediaContext made = new MediaContext();
        Assert.Equal(96.0f, made.Dpi);
        Assert.True(made.DarkScheme);
        Assert.Equal(InputKind.Pointer, made.Input);
        Assert.Equal(ContrastPreference.NoPreference, made.Contrast);
        Assert.True(Matches("(prefers-color-scheme: dark)", made));

        MediaContext zeroed = default;
        Assert.Equal(0.0f, zeroed.Dpi);
        Assert.False(zeroed.DarkScheme);
        Assert.NotEqual(made, zeroed);
    }
}
