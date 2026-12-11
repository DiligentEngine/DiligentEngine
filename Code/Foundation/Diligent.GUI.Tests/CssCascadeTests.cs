using System;
using Xunit;

namespace Diligent.GUI.Tests;

/// CSS !important and custom properties, end to end through the parser, the cascade and the
/// resolve.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class CssCascadeTests
{
    /// The `color` that `css` resolves to on a button, of the class `cls` when one is given.
    private static string ColorOf(ReadOnlySpan<char> css, ReadOnlySpan<char> cls)
    {
        UIWidget w = StyleFixtures.Widget("button");
        if (cls.Length != 0)
        {
            w.AddClass(cls);
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        return rs.Get("color");
    }

    [Fact]
    public void ImportantOverridesHigherSpecificity()
    {
        // .primary at 1024 beats button at 1 normally, but button's !important wins.
        Assert.Equal("blue",
            ColorOf(".primary { color: red; } button { color: blue !important; }", "primary"));
    }

    [Fact]
    public void ImportantBeatsImportantBySpecificity()
    {
        // Between two important declarations, specificity decides again.
        Assert.Equal("green",
            ColorOf("button { color: red !important; } .primary { color: green !important; }",
                "primary"));
    }

    [Fact]
    public void NormalDeclarationCannotOverrideAnImportantOne()
    {
        // button's important is applied first at low specificity, then .primary's normal value at
        // higher: the later, more specific one must NOT win.
        Assert.Equal("red",
            ColorOf("button { color: red !important; } .primary { color: green; }", "primary"));
    }

    [Fact]
    public void VarResolvesAgainstACustomProperty()
    {
        UIWidget w = StyleFixtures.Widget("button");
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("button { --accent: #00ff00; color: var(--accent); }", sheet);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        Assert.Equal("#00ff00", rs.Get("color"));

        // The custom property itself is kept, not consumed by the substitution.
        Assert.Equal("#00ff00", rs.Get("--accent"));
    }

    [Fact]
    public void FallbackUsedWhenTheVariableIsMissing()
    {
        Assert.Equal("blue", ColorOf("button { color: var(--missing, blue); }", ""));
    }

    [Fact]
    public void CascadeOfTheVariableDrivesTheResolvedValue()
    {
        // .primary overrides --accent, and `color: var(--accent)` takes the cascaded value, which
        // is why every custom property is settled before any declaration is read.
        Assert.Equal("blue",
            ColorOf("button { --accent: red; color: var(--accent); } .primary { --accent: blue; }",
                "primary"));
    }

    [Fact]
    public void VarEndToEndThroughTheApplier()
    {
        UIWidget w = StyleFixtures.Widget("button");
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("button { --bg: #0000ff; background-color: var(--bg); }", sheet);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        StyleApplier.ApplyStyle(w, rs);

        // var(--bg) to #0000ff to blue.
        Assert.True(TextFixtures.Near(w.Box.BackgroundColor.B, 1.0f));
    }

    [Fact]
    public void AChildWithNoVariablesOfItsOwnSharesItsParentsAndAWriteCopiesThem()
    {
        ResolvedStyle parent = new ResolvedStyle();
        parent.Set("--accent", "red");
        parent.Set("--space", "4px");
        parent.Set("opacity", "0.5");

        // Nothing of its own: the SAME set, not a copy, since a theme has hundreds of tokens and
        // every node would otherwise carry them.
        ResolvedStyle child = new ResolvedStyle();
        child.Set("opacity", "1");
        child.InheritCustomProperties(parent);
        Assert.Same(parent.Customs, child.Customs);

        // opacity and the two variables.
        Assert.Equal(3, child.Count);
        Assert.Equal("red", child.Get("--accent"));
        Assert.True(ResolvedStyle.SameCustomProperties(child, parent));

        // A write of its own copies first, so the parent keeps its value.
        child.Set("--accent", "blue");
        Assert.NotSame(parent.Customs, child.Customs);
        Assert.Equal("blue", child.Get("--accent"));
        Assert.Equal("4px", child.Get("--space"));
        Assert.Equal("red", parent.Get("--accent"));
        Assert.False(ResolvedStyle.SameCustomProperties(child, parent));

        // A child with variables of its own takes the parent's that it lacks, its own winning.
        ResolvedStyle own = new ResolvedStyle();
        own.Set("--accent", "green");
        own.InheritCustomProperties(parent);
        Assert.Equal("green", own.Get("--accent"));
        Assert.Equal("4px", own.Get("--space"));
        Assert.Equal(2, parent.Customs!.Count);
    }
}
