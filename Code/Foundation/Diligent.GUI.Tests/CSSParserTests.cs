using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// CSSParser: `.css` text into a StyleSheet (comments, selector lists, declaration blocks), then
/// resolved end to end against a UIWidget.
///
/// ALL TEN CASES OF THE BEEF SUITE, which needed nothing the port lacks.
public class CSSParserTests
{
    [Fact]
    public void RulesSelectorListsAndComments()
    {
        string css = """
            /* theme */
            button { color: black; padding: 4; }
            .primary, .secondary { color: white; } /* two selectors share the block */
            #ok:hover { color: green; }
            """;

        // button, .primary, .secondary, #ok:hover.
        Assert.Equal(4, StyleFixtures.RuleCountOf(css));
    }

    [Fact]
    public void EndToEndResolveOnAWidget()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("button { color: black; padding: 4; } .primary { color: white; }", sheet);

        UIWidget w = StyleFixtures.Widget("button");
        w.AddClass("primary");

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        // .primary beats button.
        Assert.Equal("white", rs.Get("color"));

        // The shorthand, as its longhands.
        Assert.Equal("4", rs.Get("padding-top"));
        Assert.Equal("4", rs.Get("padding-left"));
    }

    [Fact]
    public void AShorthandsValuesReachItsSidesTrailingSemicolonOptional()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("box { margin: 1 2 3 4; color: red }", sheet);
        Assert.Equal(1, sheet.RuleCount);

        UIWidget w = StyleFixtures.Widget("box");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);

        // The shorthand's four values reach their four sides.
        Assert.Equal("1", rs.Get("margin-top"));
        Assert.Equal("2", rs.Get("margin-right"));
        Assert.Equal("3", rs.Get("margin-bottom"));
        Assert.Equal("4", rs.Get("margin-left"));

        // The last declaration, with no semicolon after it.
        Assert.Equal("red", rs.Get("color"));
    }

    [Fact]
    public void CommentStrippingInsideBlocksAndSelectors()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("/* a */ button /* b */ { color: /* c */ red; }", sheet);

        UIWidget w = StyleFixtures.Widget("button");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        Assert.Equal("red", rs.Get("color"));
    }

    [Fact]
    public void DescendantChildSelectorsSurviveParsing()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".panel > button { color: blue; } .panel label { color: gray; }", sheet);
        Assert.Equal(2, sheet.RuleCount);

        UIWidget panel = new UIWidget();
        panel.AddClass("panel");
        UIWidget button = StyleFixtures.Widget("button");
        panel.AddChild(button);

        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(button, rs);

        // `.panel > button` matches a direct child.
        Assert.Equal("blue", rs.Get("color"));
    }

    [Fact]
    public void EmptyAndMalformedInputIsTolerated()
    {
        Assert.Equal(0, StyleFixtures.RuleCountOf(""));
        Assert.Equal(0, StyleFixtures.RuleCountOf("   \n  "));

        // An empty block is a rule.
        Assert.Equal(1, StyleFixtures.RuleCountOf(".x {}"));

        // An unterminated block, read as far as it goes.
        Assert.Equal(1, StyleFixtures.RuleCountOf("button { color"));
    }

    [Fact]
    public void EachRuleKeepsItsSheetsNameItsSelectorAsWrittenAndItsLinePastCommentsOverLines()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "/* a comment\n"
            + "   over two lines */\n"
            + "button { color: red; }\n"
            + "\n"
            + ".a, .b > label\n"
            + "{ color: blue; }\n"
            + "@media (min-width: 10px) {\n"
            + "  /* inside */ panel:hover { opacity: 0.5; }\n"
            + "}\n",
            "pages/demo.css",
            sheet);

        Assert.Equal("pages/demo.css", sheet.Name);
        Assert.Equal(4, sheet.RuleCount);

        Assert.Equal("button", sheet.Rules[0].SelectorText);
        Assert.Equal(3u, sheet.Rules[0].Line);

        // Both rules of the list keep the line the list was written on.
        Assert.Equal(".a", sheet.Rules[1].SelectorText);
        Assert.Equal(5u, sheet.Rules[1].Line);
        Assert.Equal(".b > label", sheet.Rules[2].SelectorText);
        Assert.Equal(5u, sheet.Rules[2].Line);

        // Past a comment, inside an @media block.
        Assert.Equal("panel:hover", sheet.Rules[3].SelectorText);
        Assert.Equal(8u, sheet.Rules[3].Line);

        StyleSheet unnamed = new StyleSheet();
        CSSParser.Parse("a { color: red; }", unnamed);
        Assert.Empty(unnamed.Name);
    }

    [Fact]
    public void AQuotedStringAndParenthesesKeepTheirSemicolonsBracesAndCommentOpeners()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".a { background-image: url(\"data:image/svg+xml,"
            + "<svg style='fill:red;stroke:none'>{}/*x*/</svg>\"); color: red; }\n"
            + ".b { background-image: url(data:image/svg+xml;base64,PHN2Zy8+); color: blue; }\n"
            + "@media (min-width: 1px) { .c { content: \"}\"; color: green; } }\n"
            + ".d { content: 'it\\'s; } still'; color: black; }\n",
            sheet);

        Assert.Equal(4, sheet.RuleCount);

        IReadOnlyList<StyleProperty> a = sheet.Rules[0].Properties;
        Assert.Equal(2, a.Count);
        Assert.Equal(
            "url(\"data:image/svg+xml,<svg style='fill:red;stroke:none'>{}/*x*/</svg>\")",
            a[0].Value);
        Assert.Equal("color", a[1].Name);

        IReadOnlyList<StyleProperty> b = sheet.Rules[1].Properties;
        Assert.Equal(2, b.Count);
        Assert.Equal("url(data:image/svg+xml;base64,PHN2Zy8+)", b[0].Value);

        IReadOnlyList<StyleProperty> c = sheet.Rules[2].Properties;
        Assert.Equal(2, c.Count);
        Assert.Equal("\"}\"", c[0].Value);
        Assert.Equal(".c", sheet.Rules[2].SelectorText);

        IReadOnlyList<StyleProperty> d = sheet.Rules[3].Properties;
        Assert.Equal(2, d.Count);
        Assert.Equal("black", d[1].Value);
    }

    /// A stray closing brace is skipped and the rules after it read, where stopping at it would
    /// drop every rule that follows.
    [Fact]
    public void AStrayClosingBraceIsSkipped()
    {
        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".a { color: red; } } .b { color: blue; }", default, said, sheet);

        Assert.Equal(2, sheet.RuleCount);
        Assert.Equal(".b", sheet.Rules[1].SelectorText);
        Assert.Single(said);
    }

    /// @media nested past the limit is skipped rather than recursed into: each level is a native
    /// call, and a sheet of deeply nested @media ran the stack out.
    [Fact]
    public void MediaNestedPastTheLimitIsSkipped()
    {
        const int Depth = 100000;
        StringBuilder css = new StringBuilder();
        for (int i = 0; i < Depth; i++)
        {
            css.Append("@media (min-width: 1px) { ");
        }

        css.Append(".deep { color: red; }");
        for (int i = 0; i < Depth; i++)
        {
            css.Append(" }");
        }

        css.Append(" @media (min-width: 1px) { @media (min-width: 2px) "
            + "{ .shallow { color: blue; } } }");

        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css.ToString(), default, said, sheet);

        // The shallow rule; the deep one is past the limit.
        Assert.Equal(1, sheet.RuleCount);
        Assert.Equal(".shallow", sheet.Rules[0].SelectorText);
        Assert.Single(said);
    }
}
