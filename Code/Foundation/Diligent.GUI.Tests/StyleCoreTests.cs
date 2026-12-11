using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A library's widget with a property of its own, styled by the name it declares.
[GuiReflect]
public partial class StyleCoreGauge : UIWidget
{
    [GuiProperty("needle-color")]
    public Color NeedleColor { get; set; }

    [GuiProperty("needle-width")]
    public float NeedleWidth { get; set; } = 1.0f;
}

/// The cascade's core: var() anywhere in a value, custom properties inherited, shorthands
/// cascading as their longhands, and a declaration parsed once.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class StyleCoreTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void VarResolvesAnywhereInAValueNestedAndWithFallbacks()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "box { --x: 3px; --shade: rgba(0, 0, 0, 0.5); --outer: var(--x); "
            + "box-shadow: var(--outer) 4px 6px var(--shade), inset 0 0 2px var(--missing, red); "
            + "border: var(--w, 2px) solid var(--c, blue); }", sheet);

        UIWidget w = StyleFixtures.Widget("box");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        StyleValue? shadows = rs.Value("box-shadow");
        Assert.NotNull(shadows);
        Assert.Equal(2, shadows.Shadows.Count);

        // var() to var() to 3px.
        Assert.True(Near(shadows.Shadows[0].OffsetX.Value, 3.0f));

        // A var() inside rgba's place.
        Assert.True(Near(shadows.Shadows[0].ShadowColor.A, 0.5f));
        Assert.True(shadows.Shadows[1].Inset);

        // The fallback.
        Assert.True(Near(shadows.Shadows[1].ShadowColor.R, 1.0f));

        // A shorthand built of var()s expands after they resolve.
        Assert.Equal("2px", rs.Get("border-left-width"));
        Assert.True(Near(rs.Value("border-top-color")!.ColorValue.B, 1.0f));

        // A reference with no value and no fallback leaves its declaration out.
        StyleSheet broken = new StyleSheet();
        CSSParser.Parse("box { opacity: var(--nothing); }", broken);
        ResolvedStyle none = new ResolvedStyle();
        broken.Resolve(w, none);
        Assert.False(none.Has("opacity"));
    }

    [Fact]
    public void CustomPropertiesInheritFromTheParentsStyle()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "panel { --accent: #00ff00; } button { color: var(--accent); }", sheet);

        UIWidget panel = StyleFixtures.Widget("panel");
        UIWidget button = StyleFixtures.Widget("button");
        ResolvedStyle parent = new ResolvedStyle();
        sheet.Resolve(panel, parent);
        ResolvedStyle alone = new ResolvedStyle();
        sheet.Resolve(button, alone);

        // Alone, --accent is unset.
        Assert.False(alone.Has("color"));
        ResolvedStyle child = new ResolvedStyle();
        sheet.Resolve(button, new MediaContext(), true, default, parent, child);
        Assert.NotNull(child.Value("color"));
        Assert.True(Near(child.Value("color")!.ColorValue.G, 1.0f));
    }

    [Fact]
    public void AShorthandCascadesAsItsLonghands()
    {
        // A later, more specific longhand overrides one side of an earlier shorthand; the others
        // stay.
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "box { border: 1px solid red; padding: 2 4; }"
            + " .warn { border-left-color: yellow; padding-top: 9; }", sheet);

        UIWidget w = StyleFixtures.Widget("box");
        w.AddClass("warn");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        // Yellow.
        Assert.True(Near(rs.Value("border-left-color")!.ColorValue.G, 1.0f));

        // Still red.
        Assert.True(Near(rs.Value("border-right-color")!.ColorValue.G, 0.0f));
        Assert.Equal("9", rs.Get("padding-top"));
        Assert.Equal("4", rs.Get("padding-right"));
        Assert.Equal("2", rs.Get("padding-bottom"));

        // Only longhands are resolved.
        Assert.False(rs.Has("border"));
    }

    [Fact]
    public void ADeclarationWithoutVarIsParsedOnceAndOnceMoreAfterItChanges()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("box { transform: rotate(90deg) scale(2); }", sheet);
        UIWidget w = StyleFixtures.Widget("box");
        ResolvedStyle first = new ResolvedStyle();
        sheet.Resolve(w, first);
        StyleProperty declared = sheet.Rules[0].Properties[0];
        Assert.True(declared.Cached);
        Assert.True(declared.CacheValid);
        Assert.Single(declared.Longhands);
        Assert.Equal(StyleValueKind.Transforms, declared.Longhands[0].Value.Kind);
        Assert.Equal(2, declared.Longhands[0].Value.Transforms.Count);

        // A second cascade reads the cached value (the same parse, the same result).
        ResolvedStyle second = new ResolvedStyle();
        sheet.Resolve(w, second);
        StyleValue? again = second.Value("transform");
        Assert.NotNull(again);
        Assert.True(Near(again.Transforms[0].Angle, 1.5707963f));

        // A declaration with a var() is substituted on every cascade instead.
        StyleSheet withVar = new StyleSheet();
        CSSParser.Parse("box { --a: 0.25; opacity: var(--a); }", withVar);
        ResolvedStyle third = new ResolvedStyle();
        withVar.Resolve(w, third);
        Assert.False(withVar.Rules[0].Properties[1].CacheValid);
    }

    [Fact]
    public void AWidgetsReflectedPropertyTakesTheCssNameItDeclares()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("gauge { needle-color: #ff8000; needle-width: 0.5rem; }", sheet);
        StyleCoreGauge gauge = new StyleCoreGauge
        {
            Tag = "gauge",
        };

        LengthContext lengths = new LengthContext
        {
            RootFontSize = 16.0f,
        };

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(gauge, rs);
        StyleApplier.ApplyStyle(gauge, rs, null, null, lengths);
        Assert.True(Near(gauge.NeedleColor.R, 1.0f));
        Assert.True(Near(gauge.NeedleColor.G, 128.0f / 255.0f));

        // A length, resolved.
        Assert.True(Near(gauge.NeedleWidth, 8.0f));
    }

    [Fact]
    public void TheBoxBelongsToTheSheetARestyleWithoutBoxPropertiesClearsIt()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".card { background-color: red; box-shadow: 0 2px 4px black; }", sheet);
        UIWidget w = StyleFixtures.Widget("box");
        w.AddClass("card");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        StyleApplier.ApplyStyle(w, rs);
        Assert.True(Near(w.Box.BackgroundColor.R, 1.0f));
        Assert.Single(w.Box.Shadows);
        w.RemoveClass("card");
        sheet.Resolve(w, rs);
        StyleApplier.ApplyStyle(w, rs);
        Assert.True(w.Box.IsEmpty);

        // A box set natively is the node's own: a sheet with no box properties leaves it.
        UIWidget native = StyleFixtures.Widget("box");
        NodeBox nativeBox = new NodeBox
        {
            BackgroundColor = new Color(0.0f, 0.0f, 1.0f, 1.0f),
        };

        native.SetBox(nativeBox);
        sheet.Resolve(native, rs);
        StyleApplier.ApplyStyle(native, rs);
        Assert.True(Near(native.Box.BackgroundColor.B, 1.0f));
    }

    [Fact]
    public void TheStyleManagerGivesEachWidgetItsAncestorsCustomProperties()
    {
        // A var() set on a row reaches its children through ApplyTree (it was dropped when the
        // manager resolved each widget alone).
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget row = StyleFixtures.Widget("row");
        UIWidget card = StyleFixtures.Widget("card");
        root.AddChild(row);
        row.AddChild(card);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "row { --glow: #00ff00; } card { box-shadow: 0 0 4px var(--glow); }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        Assert.Single(card.Box.Shadows);
        Assert.True(Near(card.Box.Shadows[0].ShadowColor.G, 1.0f));
    }

    /// A var() that expands past the size cap leaves its declaration out. Each variable naming the
    /// one before twice doubles per level: within the depth limit a short sheet expanded to
    /// megabytes.
    [Fact]
    public void AVarExpandingPastTheSizeCapLeavesItsDeclarationOut()
    {
        StringBuilder css = new StringBuilder("box { --a0: xxxxxxxx; ");
        for (int i = 1; i <= 13; i++)
        {
            _ = css.Append($"--a{i}: var(--a{i - 1}) var(--a{i - 1}); ");
        }

        _ = css.Append("font-family: var(--a13); }");
        UIWidget w = StyleFixtures.Widget("box");

        StyleSheet big = new StyleSheet();
        CSSParser.Parse(css.ToString(), big);
        ResolvedStyle large = new ResolvedStyle();
        big.Resolve(w, large);

        // 73 KB, past 64 KB.
        Assert.False(large.Has("font-family"));

        StyleSheet small = new StyleSheet();
        CSSParser.Parse(
            "box { --a0: serif; --a1: var(--a0) var(--a0); font-family: var(--a1); }", small);

        ResolvedStyle fits = new ResolvedStyle();
        small.Resolve(w, fits);
        Assert.True(fits.Has("font-family"));
    }
}
