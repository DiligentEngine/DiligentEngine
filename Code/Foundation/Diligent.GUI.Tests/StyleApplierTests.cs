using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

// CSS value parsers + typed property application: parse value strings into Color/length/bool/
// Thickness, and apply a resolved (or parsed) stylesheet onto a widget.

/// The CSS value parsers, and a resolved style applied onto a widget's box, layout and states.
///
/// ALL SEVENTEEN CASES OF THE BEEF SUITE.
public class StyleApplierTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// `css` resolved for `w` (the pseudo-classes applied when `applyPseudo`).
    private static ResolvedStyle ResolveFor(string css, UIWidget w, bool applyPseudo = true)
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        ResolvedStyle outStyle = new ResolvedStyle();
        sheet.Resolve(w, new MediaContext(), applyPseudo, default, null, outStyle);
        return outStyle;
    }

    // === value parsers ===

    [Fact]
    public void CssValuesParseLength()
    {
        Assert.True(Near(CSSValues.ParseLength("4")!.Value, 4.0f));
        Assert.True(Near(CSSValues.ParseLength("2.5")!.Value, 2.5f));

        // Unit ignored.
        Assert.True(Near(CSSValues.ParseLength("10px")!.Value, 10.0f));
        Assert.True(Near(CSSValues.ParseLength("-3")!.Value, -3.0f));
        Assert.False(CSSValues.ParseLength("abc").HasValue);
        Assert.False(CSSValues.ParseLength("").HasValue);
    }

    [Fact]
    public void CssValuesParseColorHexNamedRgb()
    {
        Assert.True(Near(CSSValues.ParseColor("#ff0000")!.Value.R, 1.0f));
        Assert.True(Near(CSSValues.ParseColor("#00ff00")!.Value.G, 1.0f));

        // Shorthand.
        Assert.True(Near(CSSValues.ParseColor("#f00")!.Value.R, 1.0f));

        // Alpha.
        Assert.True(Near(CSSValues.ParseColor("#0000ff80")!.Value.A, 128.0f / 255.0f));
        Assert.True(Near(CSSValues.ParseColor("white")!.Value.R, 1.0f));
        Assert.True(Near(CSSValues.ParseColor("blue")!.Value.B, 1.0f));
        Assert.True(Near(CSSValues.ParseColor("rgb(0,0,255)")!.Value.B, 1.0f));
        Assert.True(Near(CSSValues.ParseColor("rgba(255,0,0,0.5)")!.Value.A, 0.5f));
        Assert.False(CSSValues.ParseColor("#zz").HasValue);
        Assert.False(CSSValues.ParseColor("notacolor").HasValue);
    }

    [Fact]
    public void CssValuesParseBool()
    {
        Assert.True(CSSValues.ParseBool("true")!.Value);
        Assert.False(CSSValues.ParseBool("false")!.Value);
        Assert.True(CSSValues.ParseBool("1")!.Value);
        Assert.False(CSSValues.ParseBool("0")!.Value);
        Assert.False(CSSValues.ParseBool("maybe").HasValue);
    }

    [Fact]
    public void CssValuesParseThicknessShorthandTopRightBottomLeft()
    {
        Thickness one = CSSValues.ParseThickness("4")!.Value;
        Assert.Equal(4.0f, one.Left);
        Assert.Equal(4.0f, one.Top);
        Assert.Equal(4.0f, one.Right);
        Assert.Equal(4.0f, one.Bottom);

        // vertical=2, horizontal=6.
        Thickness two = CSSValues.ParseThickness("2 6")!.Value;
        Assert.Equal(2.0f, two.Top);
        Assert.Equal(2.0f, two.Bottom);
        Assert.Equal(6.0f, two.Left);
        Assert.Equal(6.0f, two.Right);

        // top right bottom left.
        Thickness four = CSSValues.ParseThickness("1 2 3 4")!.Value;
        Assert.Equal(1.0f, four.Top);
        Assert.Equal(2.0f, four.Right);
        Assert.Equal(3.0f, four.Bottom);
        Assert.Equal(4.0f, four.Left);
    }

    // === application ===

    [Fact]
    public void StyleApplierBackgroundColorPaddingOpacity()
    {
        UIWidget w = StyleFixtures.Widget("button");
        StyleApplier.ApplyStyle(
            w, ResolveFor("button { background-color: #0000ff; padding: 4; opacity: 0.5; }", w));

        // Blue.
        Assert.True(Near(w.Box.BackgroundColor.B, 1.0f));
        Assert.True(w.IsBoxFromStyle);
        Assert.True(Near(w.Padding.Left, 4.0f));
        Assert.True(Near(w.Alpha, 0.5f));
    }

    [Fact]
    public void StyleApplierWidthHeightEnabledVisibilityMargin()
    {
        UIWidget w = StyleFixtures.Widget("button");
        StyleApplier.ApplyStyle(w, ResolveFor(
            "button { width: 120; height: 40; enabled: false; visibility: hidden;"
            + " margin: 1 2 3 4; }", w, false));

        // The size is the layout's, from the style.
        _ = w.UpdateLayout();

        Assert.True(Near(w.Size.X, 120.0f));
        Assert.True(Near(w.Size.Y, 40.0f));
        Assert.False(w.Enabled);
        Assert.False(w.Visible);
        Assert.True(Near(w.Margin.Top, 1.0f));
        Assert.True(Near(w.Margin.Left, 4.0f));
    }

    [Fact]
    public void StyleApplierCascadeDrivesTheAppliedValue()
    {
        UIWidget w = StyleFixtures.Widget("button");
        w.AddClass("primary");
        StyleApplier.ApplyStyle(w, ResolveFor(
            "button { background-color: black; } .primary { background-color: red; }", w));

        // .primary (red) beats button (black).
        Assert.True(Near(w.Box.BackgroundColor.R, 1.0f));
        Assert.True(Near(w.Box.BackgroundColor.G, 0.0f));
    }

    [Fact]
    public void StyleApplierSizesMinAndMaxPercentagesAndAutoReachTheLayoutStyle()
    {
        UIWidget w = StyleFixtures.Widget("box");
        StyleApplier.ApplyStyle(w, ResolveFor(
            "box { min-width: 50; max-width: 100; min-height: 20; max-height: 80; width: 50%;"
            + " height: auto; }", w, false));

        LayoutStyle s = w.LayoutStyle;
        Assert.Equal(LayoutLengthKind.Percent, s.Width.Kind);
        Assert.True(Near(s.Width.Value, 50.0f));
        Assert.True(s.Height.IsAuto);
        Assert.True(Near(s.MinWidth.Value, 50.0f));
        Assert.True(Near(s.MaxHeight.Value, 80.0f));
    }

    [Fact]
    public void NodeASizeFromCodeIsItsWidthAndHeightMinAndMaxKeepItWithinThem()
    {
        UIWidget w = new UIWidget();
        w.EditLayoutStyle(s =>
        {
            s.MaxWidth = LayoutLength.Px(100.0f);
            s.MinHeight = LayoutLength.Px(60.0f);
        });

        w.Size = new Float2(200.0f, 50.0f);
        _ = w.UpdateLayout();
        Assert.True(Near(w.LayoutStyle.Width.Value, 200.0f));

        // Within max, then within min.
        Assert.True(Near(w.Size.X, 100.0f));
        Assert.True(Near(w.Size.Y, 60.0f));
    }

    [Fact]
    public void CssValuesParseCornerRadiiOneAndFourValues()
    {
        CornerRadii? one = CSSValues.ParseCornerRadii("6");
        Assert.True(one.HasValue);
        Assert.True(Near(one.Value.TopLeft, 6.0f));
        Assert.True(Near(one.Value.BottomRight, 6.0f));

        CornerRadii? four = CSSValues.ParseCornerRadii("1 2 3 4");
        Assert.True(four.HasValue);
        Assert.True(Near(four.Value.TopLeft, 1.0f));
        Assert.True(Near(four.Value.TopRight, 2.0f));
        Assert.True(Near(four.Value.BottomRight, 3.0f));
        Assert.True(Near(four.Value.BottomLeft, 4.0f));
    }

    [Fact]
    public void CssValuesParseBorderWidthStyleColorAnyOrder()
    {
        BorderShorthand? b = CSSValues.ParseBorder("2 solid #ff0000");
        Assert.True(b.HasValue);
        Assert.True(Near(b.Value.Width, 2.0f));
        Assert.True(Near(b.Value.LineColor.R, 1.0f));

        BorderShorthand? reordered = CSSValues.ParseBorder("red 3");
        Assert.True(reordered.HasValue);
        Assert.True(Near(reordered.Value.Width, 3.0f));
        Assert.True(Near(reordered.Value.LineColor.R, 1.0f));

        BorderShorthand? none = CSSValues.ParseBorder("none");
        Assert.True(none.HasValue);
        Assert.True(Near(none.Value.Width, 0.0f));
    }

    [Fact]
    public void StyleApplierBorderAndBorderRadiusMakeTheNodesBox()
    {
        UIWidget w = StyleFixtures.Widget("box");
        StyleApplier.ApplyStyle(w, ResolveFor(
            "box { background-color: #ffffff; border-radius: 6; border: 2 solid #ff0000; }",
            w, false));

        NodeBox area = w.Box;
        Assert.True(Near(area.BackgroundColor.R, 1.0f));
        Assert.True(Near(area.Radii.TopLeft, 6.0f));
        Assert.True(Near(area.Radii.BottomRight, 6.0f));
        Assert.True(Near(area.BorderWidths.Top, 2.0f));
        Assert.True(Near(area.BorderWidths.Left, 2.0f));
        Assert.True(Near(area.BorderColors.Top.R, 1.0f));
        Assert.True(area.BorderColors.IsUniform);
    }

    [Fact]
    public void StyleApplierBorderLonghandsOverrideTheShorthandAndABorderWithNoStyleDrawsNone()
    {
        string css = "box { border-width: 4; border-color: blue; }"
            + " .styled { border-style: solid; border-left-color: red; }";

        UIWidget w = StyleFixtures.Widget("box");
        StyleApplier.ApplyStyle(w, ResolveFor(css, w, false));

        // No border-style: none (CSS).
        Assert.True(w.Box.BorderWidths.IsZero);

        w.AddClass("styled");
        StyleApplier.ApplyStyle(w, ResolveFor(css, w, false));
        Assert.True(Near(w.Box.BorderWidths.Top, 4.0f));
        Assert.True(Near(w.Box.BorderColors.Top.B, 1.0f));

        // Its own colour.
        Assert.True(Near(w.Box.BorderColors.Left.R, 1.0f));
    }

    [Fact]
    public void CssValuesParseLengthValueRecognizesUnits()
    {
        Assert.Equal(LengthUnit.Px, CSSValues.ParseLengthValue("12")!.Value.Unit);
        Assert.True(Near(CSSValues.ParseLengthValue("12px")!.Value.Value, 12.0f));
        Assert.Equal(LengthUnit.Rem, CSSValues.ParseLengthValue("1.5rem")!.Value.Unit);
        Assert.Equal(LengthUnit.Em, CSSValues.ParseLengthValue("2em")!.Value.Unit);
        Assert.Equal(LengthUnit.Vw, CSSValues.ParseLengthValue("50vw")!.Value.Unit);
        Assert.Equal(LengthUnit.Vh, CSSValues.ParseLengthValue("80vh")!.Value.Unit);
        Assert.Equal(LengthUnit.Percent, CSSValues.ParseLengthValue("25%")!.Value.Unit);

        // Unknown unit.
        Assert.False(CSSValues.ParseLengthValue("10pt").HasValue);
    }

    [Fact]
    public void CssValuesResolveLengthResolvesUnitsAgainstAContext()
    {
        LengthContext ctx = new LengthContext
        {
            RootFontSize = 10.0f,
            ElementFontSize = 20.0f,
            ViewportWidth = 1000.0f,
            ViewportHeight = 400.0f,
        };

        // 3 * root(10), 2 * elem(20), 50% of 1000, 25% of 400, the percent base, px as it is.
        Assert.True(Near(CSSValues.ResolveLength("3rem", ctx)!.Value, 30.0f));
        Assert.True(Near(CSSValues.ResolveLength("2em", ctx)!.Value, 40.0f));
        Assert.True(Near(CSSValues.ResolveLength("50vw", ctx)!.Value, 500.0f));
        Assert.True(Near(CSSValues.ResolveLength("25vh", ctx)!.Value, 100.0f));
        Assert.True(Near(CSSValues.ResolveLength("50%", ctx, 200.0f)!.Value, 100.0f));
        Assert.True(Near(CSSValues.ResolveLength("12", ctx)!.Value, 12.0f));
    }

    [Fact]
    public void StyleApplierWidthHeightResolveRemAndVhViaTheLengthContext()
    {
        UIWidget w = StyleFixtures.Widget("box");
        LengthContext ctx = new LengthContext
        {
            // 2rem is 20; 50vh is 100.
            RootFontSize = 10.0f,
            ViewportHeight = 200.0f,
        };

        StyleApplier.ApplyStyle(
            w, ResolveFor("box { width: 2rem; height: 50vh; }", w, false), null, null, ctx);

        _ = w.UpdateLayout();
        Assert.True(Near(w.Size.X, 20.0f));
        Assert.True(Near(w.Size.Y, 100.0f));
    }

    [Fact]
    public void TextAlignAndVerticalAlignReachALabel()
    {
        // Label's constructor tags it "label".
        Label l = new Label();
        StyleApplier.ApplyStyle(
            l, ResolveFor("label { text-align: center; vertical-align: bottom; }", l, false));

        Assert.Equal(TextHAlign.Center, l.TextAlignH);
        Assert.Equal(TextVAlign.Bottom, l.TextAlignV);

        StyleApplier.ApplyStyle(l, ResolveFor("label { text-align: right; }", l, false));
        Assert.Equal(TextHAlign.Right, l.TextAlignH);

        // No longer set: the label's own again.
        Assert.Equal(TextVAlign.Middle, l.TextAlignV);
    }
}
