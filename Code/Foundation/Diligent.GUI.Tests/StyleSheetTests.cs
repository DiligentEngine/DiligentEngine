using System;
using Xunit;

namespace Diligent.GUI.Tests;

/// StyleRule and the StyleSheet cascade: declaration blocks, the rule index, and resolution
/// ordered by specificity and then by source order.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class StyleSheetTests
{
    [Fact]
    public void SetAndOverrideDeclarations()
    {
        StyleRule r = new StyleRule("button");
        r.SetProperty("color", "black");
        r.SetProperty("padding", "4");
        Assert.Equal(2, r.PropertyCount);

        // An override, not an append.
        r.SetProperty("color", "white");
        Assert.Equal(2, r.PropertyCount);

        Assert.Equal(1, r.Specificity);
    }

    [Fact]
    public void ResolvedStyleSetGetHasOverride()
    {
        ResolvedStyle s = new ResolvedStyle();
        Assert.False(s.Has("color"));
        s.Set("color", "red");
        s.Set("color", "blue");
        Assert.Equal(1, s.Count);
        Assert.True(s.Has("color"));
        Assert.Equal("blue", s.Get("color"));
        Assert.Equal("fallback", s.Get("missing", "fallback"));
    }

    [Fact]
    public void HigherSpecificityWins()
    {
        UIWidget w = StyleFixtures.Widget("button");
        w.AddClass("primary");

        StyleSheet sheet = new StyleSheet();
        StyleRule tagRule = new StyleRule("button");
        tagRule.SetProperty("color", "black");
        tagRule.SetProperty("padding", "4");

        // A class at 1024 beats a tag at 1.
        StyleRule classRule = new StyleRule(".primary");
        classRule.SetProperty("color", "white");

        sheet.AddRule(tagRule);
        sheet.AddRule(classRule);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        Assert.Equal("white", rs.Get("color"));

        // Only in the tag rule, so it survives.
        Assert.Equal("4", rs.Get("padding-top"));
        Assert.False(rs.Has("margin"));
    }

    [Fact]
    public void IdBeatsClassBeatsTag()
    {
        UIWidget w = StyleFixtures.Widget("button", "ok");
        w.AddClass("primary");

        StyleSheet sheet = new StyleSheet();
        StyleRule t = new StyleRule("button");
        t.SetProperty("color", "tag");
        StyleRule c = new StyleRule(".primary");
        c.SetProperty("color", "class");
        StyleRule i = new StyleRule("#ok");
        i.SetProperty("color", "id");

        sheet.AddRule(t);

        // The id rule is added BEFORE the class rule, to prove the order is by specificity rather
        // than by the order they were added in.
        sheet.AddRule(i);
        sheet.AddRule(c);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        Assert.Equal("id", rs.Get("color"));
    }

    [Fact]
    public void EqualSpecificityResolvesBySourceOrderLastWins()
    {
        UIWidget w = StyleFixtures.Widget("button");
        w.AddClass("x");

        StyleSheet sheet = new StyleSheet();
        StyleRule a = new StyleRule(".x");
        a.SetProperty("color", "red");
        StyleRule b = new StyleRule(".x");
        b.SetProperty("color", "blue");
        sheet.AddRule(a);
        sheet.AddRule(b);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        // The later source wins the tie.
        Assert.Equal("blue", rs.Get("color"));
    }

    [Fact]
    public void NonMatchingRulesContributeNothing()
    {
        UIWidget w = StyleFixtures.Widget("button");
        StyleSheet sheet = new StyleSheet();
        StyleRule other = new StyleRule("span");
        other.SetProperty("color", "nope");
        sheet.AddRule(other);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        Assert.Equal(0, rs.Count);
    }

    [Fact]
    public void RulesFoundThroughDifferentKeysStillTieBySourceOrder()
    {
        // The index files .a and .b apart, and the element lists b first, so .b's rule is FOUND
        // first; .a came first in the sheet, and the later .b must still win. That is what the
        // stable sort on source order is for.
        UIWidget w = StyleFixtures.Widget("button");
        w.AddClass("b");
        w.AddClass("a");

        StyleSheet sheet = new StyleSheet();
        StyleRule a = new StyleRule(".a");
        a.SetProperty("color", "red");
        StyleRule b = new StyleRule(".b");
        b.SetProperty("color", "blue");
        sheet.AddRule(a);
        sheet.AddRule(b);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        Assert.Equal("blue", rs.Get("color"));
    }

    [Fact]
    public void EachKeyKindFindsItsRulesAndARuleAddedAfterAResolveIsSeen()
    {
        UIWidget w = StyleFixtures.Widget("button", "ok");
        w.AddClass("primary");
        StyleSheet sheet = new StyleSheet();

        Add("#ok", "padding-left");

        // Keyed by its SUBJECT's class, not the ancestor's.
        Add("panel .primary", "padding-top");

        // Keyed by tag, and then the state turns it away.
        Add("button:hover", "padding-right");

        Add("*", "padding-bottom");

        // No id, class or tag of its own, so it is tried on everything.
        Add("[id=ok]", "margin-left");

        Add("#other", "margin-top");
        Add("label", "margin-right");

        // Matches nothing at all, so it is in no list.
        Add("button:no-such-state", "margin-bottom");

        ResolvedStyle first = new ResolvedStyle();
        sheet.Resolve(w, first);
        Assert.True(first.Has("padding-left"));

        // No panel above it.
        Assert.False(first.Has("padding-top"));

        Assert.False(first.Has("padding-right"));
        Assert.True(first.Has("padding-bottom"));
        Assert.True(first.Has("margin-left"));
        Assert.False(first.Has("margin-top"));
        Assert.False(first.Has("margin-right"));
        Assert.False(first.Has("margin-bottom"));

        // A rule added after a resolve is seen, the index having been invalidated by the add.
        Add("button.primary", "border-left-width");
        ResolvedStyle second = new ResolvedStyle();
        sheet.Resolve(w, second);
        Assert.True(second.Has("border-left-width"));

        void Add(ReadOnlySpan<char> selector, ReadOnlySpan<char> name)
        {
            StyleRule rule = new StyleRule(selector);
            rule.SetProperty(name, "1px");
            sheet.AddRule(rule);
        }
    }
}
