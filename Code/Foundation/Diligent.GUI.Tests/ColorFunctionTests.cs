using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// Colour functions: hsl() and hsla(), color-mix() in sRGB (premultiplied, percentages normalized),
// and currentColor, the nearest declared colour.

/// hsl() and hsla() in each of their spellings, and color-mix() in srgb.
///
/// ALL THREE CASES OF THE BEEF SUITE.
public class ColorFunctionTests
{
    private static void CheckColor(Color? c, float r, float g, float b, float a)
    {
        Assert.True(c.HasValue);
        Assert.True(
            NodeFixtures.Near(c.Value.R, r, 0.002f), $"r {c.Value.R}, expected {r}");

        Assert.True(
            NodeFixtures.Near(c.Value.G, g, 0.002f), $"g {c.Value.G}, expected {g}");

        Assert.True(
            NodeFixtures.Near(c.Value.B, b, 0.002f), $"b {c.Value.B}, expected {b}");

        Assert.True(
            NodeFixtures.Near(c.Value.A, a, 0.002f), $"a {c.Value.A}, expected {a}");
    }

    [Fact]
    public void HslAndHslaCommasOrSpacesAnAlphaAsANumberOrAPercentage()
    {
        CheckColor(CSSValues.ParseColor("hsl(120, 100%, 50%)"), 0.0f, 1.0f, 0.0f, 1.0f);
        CheckColor(CSSValues.ParseColor("hsl(0 100% 50% / 0.5)"), 1.0f, 0.0f, 0.0f, 0.5f);
        CheckColor(CSSValues.ParseColor("hsla(240deg, 100%, 25%, 25%)"), 0.0f, 0.0f, 0.5f, 0.25f);

        // A hue round the circle.
        CheckColor(CSSValues.ParseColor("hsl(-120, 100%, 50%)"), 0.0f, 0.0f, 1.0f, 1.0f);

        // No saturation: grey.
        CheckColor(CSSValues.ParseColor("hsl(30, 0%, 40%)"), 0.4f, 0.4f, 0.4f, 1.0f);
        Assert.False(CSSValues.ParseColor("hsl(10, 20%)").HasValue);
    }

    [Fact]
    public void ColorMixInSrgbPremultipliedItsPercentagesNormalized()
    {
        CheckColor(
            CSSValues.ParseColor("color-mix(in srgb, red 25%, blue)"), 0.25f, 0.0f, 0.75f, 1.0f);

        CheckColor(
            CSSValues.ParseColor("color-mix(in srgb, red, blue 75%)"), 0.25f, 0.0f, 0.75f, 1.0f);

        // Over 100: scaled down.
        CheckColor(
            CSSValues.ParseColor("color-mix(in srgb, red 60%, blue 60%)"), 0.5f, 0.0f, 0.5f, 1.0f);

        // Under: the alpha.
        CheckColor(
            CSSValues.ParseColor("color-mix(in srgb, red 20%, blue 20%)"), 0.5f, 0.0f, 0.5f, 0.4f);

        // Premultiplied.
        CheckColor(
            CSSValues.ParseColor("color-mix(in srgb, red, transparent)"), 1.0f, 0.0f, 0.0f, 0.5f);

        CheckColor(
            CSSValues.ParseColor("color-mix(in srgb, hsl(120, 100%, 50%), #000)"),
            0.0f, 0.5f, 0.0f, 1.0f);

        Assert.False(CSSValues.ParseColor("color-mix(red, blue)").HasValue);
    }

    [Fact]
    public void CurrentColorIsTheNearestDeclaredColourADescendantsTooOnColorTheParents()
    {
        static bool Near(float a, float b) => NodeFixtures.Near(a, b);
        SceneRoot root = SceneFixtures.NewScene();
        Panel outer = new Panel();
        Panel inner = new Panel();
        Label text = new Label();
        root.AddChild(outer);
        outer.AddChild(inner);
        inner.AddChild(text);
        outer.AddClass("outer");
        inner.AddClass("inner");
        text.AddClass("text");
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            ".outer { border-color: currentColor; border-width: 1px; color: #ff0000; }"
            + ".inner { background-color: color-mix(in srgb, currentColor 50%, transparent); }"
            + ".text { color: currentColor; background-color: currentColor; }");

        styles.ApplyTree(root);

        // Declared after it in the rule, the colour still applies to the border (the cascade's
        // winner).
        Assert.True(Near(outer.Box.BorderColors.Top.R, 1.0f));
        Assert.True(Near(outer.Box.BorderColors.Top.G, 0.0f));

        // A descendant that declares none reads its ancestor's.
        Assert.True(Near(inner.Box.BackgroundColor.R, 1.0f));
        Assert.True(Near(inner.Box.BackgroundColor.A, 0.5f));

        // color: currentColor is the inherited one.
        Assert.True(Near(text.TextColor.R, 1.0f));
        Assert.True(Near(text.Box.BackgroundColor.R, 1.0f));

        // A theme's retint reaches every currentColor.
        WidgetFixtures.UseSheet(
            styles,
            ".outer { color: hsl(240, 100%, 50%); } .inner { background-color: currentColor; }");

        styles.ApplyTree(root);
        Assert.True(Near(inner.Box.BackgroundColor.B, 1.0f));
    }
}
