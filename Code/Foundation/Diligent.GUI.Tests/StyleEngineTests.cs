using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// A widget with a property a sheet sets by its CSS name (`gauge-level`), its own value 5.
[GuiReflect]
public partial class EngineGauge : UIWidget
{
    public EngineGauge() => Tag = "gauge";

    [GuiProperty("gauge-level")]
    public float Level { get; set; } = 5.0f;
}

/// The style engine end to end: the applier's reflected properties and code's pins, the restore of
/// a node's own value, transitions and keyframes on a GUI's clock, tweens, springs, data tweens,
/// and a style pass that restyles only what changed.
///
/// ALL NINE CASES OF THE BEEF SUITE.
public class StyleEngineTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// `css` resolved for `widget` and applied to it.
    private static void Apply(string css, UIWidget widget)
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(widget, new MediaContext(), false, default, null, rs);
        StyleApplier.ApplyStyle(widget, rs);
    }

    /// A scene holding one `box` widget, styled by `css`.
    private sealed class EngineBed
    {
        public EngineBed(string css)
        {
            Root = SceneFixtures.NewScene(200.0f, 100.0f);
            Box = StyleFixtures.Widget("box");
            Root.AddChild(Box);
            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(css, sheet);
            Styles = new StyleManager
            {
                StyleSheet = sheet,
            };

            Styles.ApplyTree(Root);
        }

        public SceneRoot Root { get; }

        public UIWidget Box { get; }

        public StyleManager Styles { get; }

        public void Frame(double seconds)
        {
            Root.Context.Update(SceneFixtures.Seconds(seconds));
            Styles.ApplyTree(Root);
        }
    }

    [Fact]
    public void ASheetsDeclarationReachesAReflectedPropertyAndCodePinsItOverTheSheet()
    {
        EngineGauge g = new EngineGauge();
        string css = "gauge { gauge-level: 12; } gauge.low { gauge-level: 3; }";
        Apply(css, g);
        Assert.True(Near(g.Level, 12.0f));
        g.AddClass("low");
        Apply(css, g);

        // The sheet's, while the sheet sets it.
        Assert.True(Near(g.Level, 3.0f));

        // Code takes it.
        g.Level = 7.0f;
        Apply(css, g);
        Assert.True(Near(g.Level, 7.0f));
        g.RemoveClass("low");
        Apply(css, g);

        // Code's from now on.
        Assert.True(Near(g.Level, 7.0f));
    }

    [Fact]
    public void TheOwnValueReturnsWhenTheRuleStopsMatching()
    {
        EngineGauge g = new EngineGauge();
        string css = "gauge.set { gauge-level: 12; opacity: 0.5; }";
        g.AddClass("set");
        Apply(css, g);
        Assert.True(Near(g.Level, 12.0f));
        Assert.True(Near(g.Alpha, 0.5f));
        g.RemoveClass("set");
        Apply(css, g);

        // Its own value back.
        Assert.True(Near(g.Level, 5.0f));
        Assert.True(Near(g.Alpha, 1.0f));

        // A setter's property pinned by code stays code's until unpinned.
        g.AddClass("set");
        g.Alpha = 0.8f;
        Apply(css, g);
        Assert.True(Near(g.Alpha, 0.8f));
        g.UnpinStyle(StyleSlots.SlotBit(StyleSlot.SlotOpacity));
        Apply(css, g);
        Assert.True(Near(g.Alpha, 0.5f));
    }

    [Fact]
    public void ATransitionStartsOnAChangeWithItsDurationAndEasing()
    {
        EngineBed bed = new EngineBed(
            "box { opacity: 1; transition: opacity 1s linear; } box.dim { opacity: 0; }");

        int ends = 0;
        _ = bed.Box.AddEventListener(EventType.TransitionEnd, e => ends++);
        Assert.True(Near(bed.Box.Alpha, 1.0f));
        bed.Box.AddClass("dim");
        bed.Styles.ApplyTree(bed.Root);

        // It starts where it showed.
        Assert.True(Near(bed.Box.Alpha, 1.0f));
        bed.Frame(0.25);
        Assert.True(Near(bed.Box.Alpha, 0.75f));
        bed.Frame(0.25);
        Assert.True(Near(bed.Box.Alpha, 0.5f));
        bed.Frame(0.5);
        Assert.True(Near(bed.Box.Alpha, 0.0f));
        Assert.Equal(1, ends);
    }

    [Fact]
    public void ATransitionsDelayHoldsTheOldValueAndItsEasingShapesTheMove()
    {
        EngineBed bed = new EngineBed(
            "box { opacity: 1; transition: opacity 1s ease-in-quad 0.5s; }"
            + " box.dim { opacity: 0; }");

        bed.Box.AddClass("dim");
        bed.Styles.ApplyTree(bed.Root);
        bed.Frame(0.25);

        // Waiting.
        Assert.True(Near(bed.Box.Alpha, 1.0f));

        // Half way through the move: eased in, a quarter of it.
        bed.Frame(0.75);
        Assert.True(Near(bed.Box.Alpha, 0.75f));
    }

    [Fact]
    public void KeyframesRunTheirIterationsInTheirDirection()
    {
        EngineBed bed = new EngineBed(
            "@keyframes fade { from { opacity: 1; } to { opacity: 0; } }"
            + " box { animation: fade 1s linear 2 alternate; }");

        int ends = 0;
        _ = bed.Box.AddEventListener(EventType.AnimationEnd, e => ends++);
        Assert.True(Near(bed.Box.Alpha, 1.0f));
        bed.Frame(0.25);

        // The first run, forwards.
        Assert.True(Near(bed.Box.Alpha, 0.75f));
        bed.Frame(1.0);

        // The second, back: a quarter of the way from the end.
        Assert.True(Near(bed.Box.Alpha, 0.25f));
        bed.Frame(1.0);

        // Ended, no fill: the node's own.
        Assert.True(Near(bed.Box.Alpha, 1.0f));
        Assert.Equal(1, ends);
    }

    [Fact]
    public void ATweenEasesAndTheNextOnTheSamePropertyReplacesIt()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = SceneFixtures.NewNode(0.0f, 0.0f, 10.0f, 10.0f, root);
        Tween first = node.Animate("x", "100", 1.0f, "ease-in-quad");
        root.Context.Update(SceneFixtures.Seconds(0.5));

        // Eased in: a quarter at half time.
        Assert.True(Near(node.X, 25.0f));
        Tween second = node.Animate("x", "0", 1.0f, "linear");

        // Replaced.
        Assert.True(first.IsDone);
        root.Context.Update(SceneFixtures.Seconds(0.5));

        // From where the first left it.
        Assert.True(Near(node.X, 12.5f));
        Assert.True(node.StopAnimation("x"));
        Assert.True(second.IsDone);
    }

    [Fact]
    public void ASpringSettlesAtItsEndAndALooseOneOvershootsFirst()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = SceneFixtures.NewNode(0.0f, 0.0f, 10.0f, 10.0f, root);
        Tween spring = node.SpringTo("x", "100");
        Tween loose = node.SpringTo("y", "100", 300.0f, 5.0f, 1.0f);
        root.Context.Update(SceneFixtures.Frame);
        Assert.True((node.X > 0.0f) && (node.X < 100.0f));
        float highest = 0.0f;

        // Ten seconds of frames.
        for (int i = 0; i < 625; i++)
        {
            root.Context.Update(SceneFixtures.Frame);
            highest = CoreMath.Max(highest, node.Y);
        }

        Assert.True(spring.IsDone);

        // Settled exactly at its end.
        Assert.Equal(100.0f, node.X);

        // Little damping rings past it.
        Assert.True(highest > 100.0f);
        Assert.True(loose.IsDone);
        Assert.Equal(100.0f, node.Y);

        // A spring already moving a property turns toward the new end rather than starting again.
        Tween again = node.SpringTo("x", "0");
        Tween turned = node.SpringTo("x", "50");
        Assert.Same(again, turned);
    }

    [Fact]
    public void ADataTweenClaimsItsNameAndKeepsTheValuesType()
    {
        SceneRoot root = SceneFixtures.NewScene();
        GUIContext context = root.Context;
        Tween first = context.AnimateData("score", 100.0, 1.0f, "linear");
        context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(GuiValue.TryNumber(context.Data.Get("score"), out double half));
        Assert.True(Near((float)half, 50.0f));
        Tween second = context.AnimateData("score", 0.0, 1.0f, "linear");
        context.Update(SceneFixtures.Seconds(0.5));

        // The second took the name.
        Assert.True(first.IsDone);
        Assert.True(GuiValue.TryNumber(context.Data.Get("score"), out double quarter));
        Assert.True(Near((float)quarter, 25.0f));
        Assert.NotNull(second);

        // A whole number counts in whole numbers.
        _ = context.Data.Set("coins", 3);
        Tween coins = context.AnimateData("coins", 10.0, 1.0f, "linear");
        Assert.NotNull(coins);
        context.Update(SceneFixtures.Seconds(0.5));
        object? value = context.Data.Get("coins");
        Assert.IsType<int>(value);

        // 6.5, to the nearest.
        Assert.Equal(7, (int)value);
    }

    [Fact]
    public void TheStylePassRestylesOnlyWhatAChangeTouched()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        UIWidget a = StyleFixtures.Widget("box");
        UIWidget a1 = StyleFixtures.Widget("box");
        UIWidget b = StyleFixtures.Widget("box");
        root.AddChild(a);
        a.AddChild(a1);
        root.AddChild(b);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("box { opacity: 1; } box.x { opacity: 0.5; }", sheet);
        StyleManager styles = new StyleManager
        {
            StyleSheet = sheet,
        };

        styles.ApplyTree(root);
        Assert.Equal(3u, styles.LastRestyleCount);
        Assert.Equal(3, styles.CachedWidgetCount);
        styles.ApplyTree(root);

        // Nothing changed.
        Assert.Equal(0u, styles.LastRestyleCount);
        b.AddClass("x");
        styles.ApplyTree(root);
        Assert.Equal(1u, styles.LastRestyleCount);
        Assert.True(Near(b.Alpha, 0.5f));
        a.AddClass("x");
        styles.ApplyTree(root);

        // Its subtree with it.
        Assert.Equal(2u, styles.LastRestyleCount);
        Assert.True(Near(a.Alpha, 0.5f));
        Assert.True(Near(a1.Alpha, 1.0f));
    }
}
