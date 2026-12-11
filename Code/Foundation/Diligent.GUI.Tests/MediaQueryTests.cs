using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// @media conditions evaluated against a MediaContext: one feature, a conjunction, height, the
/// empty query, orientation, `not`, comma lists and media types, the host's preferences,
/// resolution and input, a feature it cannot test, and a query's deep copy; and @media blocks
/// parsed, gating resolution, and restyling only what reads the viewport.
///
/// ALL TEN CASES OF THE BEEF SUITE, and two more from EventsTests: resolution with input and
/// unknown features, and a query's copy, which were waiting on this file and must not be ported
/// again from there.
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

    /// The `color` `sheet` resolves to on a button under `context`; empty when it sets none.
    private static string ButtonColor(StyleSheet sheet, MediaContext context)
    {
        UIWidget w = StyleFixtures.Widget("button");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, context, rs);
        return rs.Get("color");
    }

    /// How many widgets of four buttons a frame of a window's resize restyles under `css`, one of
    /// them with an inline `width: 10vw` when `inlineVw`.
    private static uint RestyledByResize(string css, bool inlineVw)
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        for (int i = 0; i < 4; i++)
        {
            UIWidget w = StyleFixtures.Widget("button");
            root.AddChild(w);
            if (inlineVw && (i == 2))
            {
                w.SetInlineStyle("width", "10vw");
            }
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        StyleManager styles = new StyleManager(sheet);
        styles.MediaContext = root.MediaContext;
        styles.ApplyTree(root);

        // A frame of a window's resize.
        root.Size = new Float2(820.0f, 610.0f);
        styles.MediaContext = root.MediaContext;
        styles.ApplyTree(root);
        return styles.LastRestyleCount;
    }

    [Fact]
    public void OrientationNotCommaListsAndMediaTypes()
    {
        MediaContext wide = new MediaContext(800.0f, 600.0f, 96.0f);
        MediaContext tall = new MediaContext(600.0f, 800.0f, 96.0f);
        Assert.True(Matches("(orientation: landscape)", wide));
        Assert.False(Matches("(orientation: landscape)", tall));
        Assert.True(Matches("(orientation: portrait)", tall));
        Assert.True(Matches("not (orientation: portrait)", wide));
        Assert.False(Matches("not all and (min-width: 700px)", wide));

        // The second.
        Assert.True(Matches("screen and (max-width: 500px), (orientation: portrait)", tall));
        Assert.False(Matches("screen and (max-width: 500px), (orientation: portrait)", wide));
        Assert.False(Matches("print", wide));

        // A feature it cannot test: not either.
        Assert.False(Matches("not (hover: hover)", wide));

        // Another in the list still can.
        Assert.True(Matches("(hover: hover), (min-width: 1px)", wide));
    }

    [Fact]
    public void AtMediaBlockParsesAndGatesResolution()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "button { color: black; } @media (min-width: 600px) { button { color: red; } }",
            sheet);

        Assert.Equal(2, sheet.RuleCount);

        // Wide viewport: the @media rule is active and (later source) wins.
        Assert.Equal("red", ButtonColor(sheet, new MediaContext(800.0f, 600.0f, 96.0f)));

        // Narrow viewport: the @media rule is inactive; the base rule stands.
        Assert.Equal("black", ButtonColor(sheet, new MediaContext(400.0f, 600.0f, 96.0f)));
    }

    [Fact]
    public void MultipleRulesInsideOneAtMediaBlock()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@media (min-width: 600px) { button { color: red; } .box { padding: 8; } }", sheet);

        Assert.Equal(2, sheet.RuleCount);

        UIWidget btn = StyleFixtures.Widget("button");
        ResolvedStyle wide = new ResolvedStyle();
        sheet.Resolve(btn, new MediaContext(800.0f, 0.0f, 96.0f), wide);
        Assert.Equal("red", wide.Get("color"));
        ResolvedStyle narrow = new ResolvedStyle();
        sheet.Resolve(btn, new MediaContext(400.0f, 0.0f, 96.0f), narrow);
        Assert.False(narrow.Has("color"));
    }

    [Fact]
    public void AFeatureItDoesNotKnowMatchesNothingRatherThanEverything()
    {
        MediaContext wide = new MediaContext(800.0f, 600.0f, 96.0f);
        Assert.False(Matches("(aspect-ratio: 16/9)", wide));

        // Known now: the context does not ask for it.
        Assert.False(Matches("(prefers-reduced-motion)", wide));
        Assert.False(Matches("(min-width: 600px) and (hover: hover)", wide));
        Assert.True(Matches("(min-width: 600px)", wide));
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "button { color: black; } @media (pointer: coarse) { button { color: red; } }", sheet);

        Assert.Equal("black", ButtonColor(sheet, wide));
    }

    [Fact]
    public void TheHostsPreferencesColourSchemeContrastReducedMotion()
    {
        MediaContext context = new MediaContext(800.0f, 600.0f, 96.0f);

        // Dark by default.
        Assert.True(Matches("(prefers-color-scheme: dark)", context));
        context.DarkScheme = false;
        Assert.True(Matches("(prefers-color-scheme: light)", context));
        Assert.True(Matches("(prefers-contrast: no-preference)", context));
        Assert.False(Matches("(prefers-contrast)", context));
        context.Contrast = ContrastPreference.More;
        Assert.True(Matches("(prefers-contrast: more)", context));
        Assert.True(Matches("(prefers-contrast)", context));
        Assert.False(Matches("(prefers-reduced-motion: reduce)", context));
        context.ReducedMotion = true;
        Assert.True(Matches("(prefers-reduced-motion)", context));

        // From the GUI to a sheet: a root's media context carries the host's flags.
        SceneRoot root = SceneFixtures.NewScene();
        GUIContext gui = root.Context;
        UIWidget w = StyleFixtures.Widget("button");
        root.AddChild(w);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "button { opacity: 1; } @media (prefers-color-scheme: light) and"
            + " (prefers-contrast: more) { button { opacity: 0.5; } }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.MediaContext = root.MediaContext;
        styles.ApplyTree(root);
        Assert.True(NodeFixtures.Near(w.Alpha, 1.0f));
        gui.DarkScheme = false;
        gui.ContrastPreference = ContrastPreference.More;

        // The host passes it each frame: a change restyles.
        styles.MediaContext = root.MediaContext;
        styles.ApplyTree(root);
        Assert.True(NodeFixtures.Near(w.Alpha, 0.5f));
    }

    [Fact]
    public void AResizeRestylesOnlyWhatReadsTheViewport()
    {
        // Nothing reads the size.
        Assert.Equal(0u, RestyledByResize("button { opacity: 0.5; }", false));

        // No flip.
        Assert.Equal(
            0u,
            RestyledByResize(
                "button { opacity: 0.5; } @media (min-width: 1000px) { button { opacity: 1; } }",
                false));

        // Flips.
        Assert.True(
            RestyledByResize(
                "button { opacity: 0.5; } @media (min-width: 810px) { button { opacity: 1; } }",
                false) >= 4);

        Assert.True(RestyledByResize("button { width: 50vw; }", false) >= 4);
        Assert.True(RestyledByResize(
            ":root { --side: calc(100vh - 20px); } button { opacity: 0.5; }", false) >= 4);

        // Its own inline vw.
        Assert.Equal(1u, RestyledByResize("button { opacity: 0.5; }", true));
    }
}
