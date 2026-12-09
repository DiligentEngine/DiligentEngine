using System;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// The small types: what each one sets out to do, checked on its own.
public class PrimitivesTests
{
    /// An op enqueued while the queue drains waits for the next drain, so a drain always ends.
    [Fact]
    public void AMutationQueuedDuringADrainRunsOnTheNext()
    {
        MutationQueue queue = new MutationQueue();
        List<int> ran = [];
        queue.Enqueue(() =>
        {
            ran.Add(1);
            queue.Enqueue(() => ran.Add(2));
        });

        Assert.False(queue.IsEmpty);
        queue.Drain();
        Assert.Single(ran);
        Assert.False(queue.IsEmpty, "the one queued inside waits");
        queue.Drain();
        Assert.Equal(2, ran.Count);
        Assert.Equal(2, ran[1]);
        Assert.True(queue.IsEmpty);
    }

    [Fact]
    public void ARangeSnapsAndKeepsWithinUnlessAllowed()
    {
        RangeValue range = new RangeValue
        {
            Min = 0.0,
            Max = 10.0,
            Step = 0.5,
        };

        Assert.Equal(3.5, range.Constrain(3.3));
        Assert.Equal(0.0, range.Constrain(-2.0));
        Assert.Equal(10.0, range.Constrain(12.0));
        range.AllowGreater = true;
        Assert.Equal(12.0, range.Constrain(12.0));
        Assert.Equal(1, range.Decimals);
        Assert.Equal(0.5, range.KeyStep);
        Assert.Equal(1.0, range.PageStep);

        // A scroll bar: the page is shown, so the value goes no further than the maximum less it.
        RangeValue bar = new RangeValue
        {
            Max = 100.0,
            Page = 20.0,
            PageShown = true,
        };

        Assert.Equal(80.0, bar.Upper);
        bar.Value = 40.0;
        Assert.Equal(0.5, bar.Ratio);
        Assert.Equal(20.0, bar.FromRatio(0.25));
    }

    [Fact]
    public void AnExponentialRangePlacesByLogarithm()
    {
        RangeValue range = new RangeValue
        {
            Min = 1.0,
            Max = 100.0,
            Exponential = true,
        };

        Assert.True(System.Math.Abs(range.RatioOf(10.0) - 0.5) < 1e-5);
        Assert.True(System.Math.Abs(range.FromRatio(0.5) - 10.0) < 1e-4);

        RangeValue continuous = new RangeValue();
        Assert.Equal(3, continuous.Decimals);
    }

    [Fact]
    public void FrameStatsDescribeTheirPhasesAndReasons()
    {
        FrameStats stats = new FrameStats();
        StringBuilder text = new StringBuilder();
        stats.Describe(text);
        Assert.EndsWith("; asked by: nothing", text.ToString(), StringComparison.Ordinal);

        stats.StyleMs = 0.25;
        stats.Restyled = 3;
        stats.Reasons.Layout = true;
        stats.Reasons.Animation = true;
        stats.AnimatedNode = "spinner";
        _ = text.Clear();
        stats.Describe(text);
        Assert.StartsWith("style 250 us (3 restyled)", text.ToString(),
            StringComparison.Ordinal);
        Assert.EndsWith("; asked by: layout animation (spinner)", text.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AnIdentifierReadsLettersDigitsDashesAndUnderscores()
    {
        int i = 0;
        Assert.True(ParseUtil.ReadIdent("font-size_2: 3px", ref i).SequenceEqual("font-size_2"));
        Assert.Equal(11, i);
        int at = 0;
        Assert.True(ParseUtil.ReadIdent(":hover", ref at).IsEmpty);
        Assert.Equal(0, at);
    }

    [Fact]
    public void TheOverlayPresetsTurnOnTheirHalf()
    {
        Assert.False(new DebugOverlay().Any);
        Assert.True(DebugOverlay.Layout.AnyLayout);
        Assert.False(DebugOverlay.Layout.AnyInput);
        Assert.True(DebugOverlay.Input.AnyInput);
        Assert.False(DebugOverlay.Input.AnyLayout);
        Assert.Equal(DebugOverlay.Layout, DebugOverlay.Layout);
        Assert.NotEqual(DebugOverlay.Layout, DebugOverlay.Input);
    }

    [Fact]
    public void TheDefaultThemeIsWrittenInTokens()
    {
        string css = Theme.DefaultThemeCSS;
        Assert.Contains(":root {", css, StringComparison.Ordinal);
        Assert.Contains("--accent: #33507a;", css, StringComparison.Ordinal);
        Assert.Contains("@media (prefers-color-scheme: light)", css, StringComparison.Ordinal);
        Assert.Contains("@media (prefers-reduced-motion: reduce)", css, StringComparison.Ordinal);

        // The names CSS spells with `box`, which Beef keeps as a keyword: intact in the sheet.
        Assert.Contains("box-shadow: 0 14px 36px var(--shadow-color);", css,
            StringComparison.Ordinal);
        Assert.Contains("checkbox::box  { border-color: var(--checkbox-box, var(--outline)); }",
            css, StringComparison.Ordinal);
        Assert.DoesNotContain("area-shadow", css, StringComparison.Ordinal);
        Assert.DoesNotContain("::area", css, StringComparison.Ordinal);
    }
}
