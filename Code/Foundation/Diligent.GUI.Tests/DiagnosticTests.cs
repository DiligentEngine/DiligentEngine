using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// What a sheet or a loader says about its input: the CSS parser's lines, and the check over a
/// sheet's property names against the style table and the registered element types.
///
/// ALL FIVE CASES OF THE BEEF SUITE.
public class DiagnosticTests
{
    [Fact]
    public void TheCssParserSaysWhatItSkipsEachWithItsLine()
    {
        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@charset \"utf-8\";\n"
            + ".a { color: red; width 10px; }\n"
            + ".b:hovr { color: blue; }\n"
            + "@unknown { x: y; }\n"
            + ".c { color: green; }\n"
            + ".d",
            "test.css", said, sheet);

        // .a, .b (never matching), .c.
        Assert.Equal(3, sheet.Rules.Count);
        Assert.True(StyleFixtures.Says(said, "@charset"));
        Assert.True(StyleFixtures.Says(said, "width 10px"));
        Assert.True(StyleFixtures.Says(said, ".b:hovr"));
        Assert.True(StyleFixtures.Says(said, "@unknown"));
        Assert.True(StyleFixtures.Says(said, ".d"));
        foreach (GuiDiagnostic d in said)
        {
            Assert.Equal(GuiDiagnostic.Severity.Warning, d.Level);
        }

        foreach (GuiDiagnostic d in said)
        {
            if (d.Message.Contains("width 10px", StringComparison.Ordinal))
            {
                Assert.Equal(2u, d.Line);
            }
            else if (d.Message.Contains(".b:hovr", StringComparison.Ordinal))
            {
                Assert.Equal(3u, d.Line);
            }
        }

        List<GuiDiagnostic> none = [];
        StyleSheet ok = new StyleSheet();
        CSSParser.Parse(
            "@import \"other.css\"; @media (max-width: 600px) { .a { color: red; } }"
            + " @keyframes k { from { opacity: 0; } }",
            "ok.css", none, ok);

        Assert.Empty(none);
    }

    [Fact]
    public void MarkupThatDoesNotParseIsAnErrorWithItsLineAnUnknownElementAndAttributeAreWarnings()
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();
        List<GuiDiagnostic> said = [];
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDiagnostics(said);
        Assert.Null(loader.LoadFromString("<Panel>\n  <Label text=\"a\">\n</Panel>"));
        Assert.Single(said);
        Assert.Equal(GuiDiagnostic.Severity.Error, said[0].Level);
        Assert.True(said[0].Line >= 2);

        said.Clear();
        Node? made = loader.LoadFromString(
            "<Panel><Lable text=\"typo\"/><Label txet=\"x\"/></Panel>");

        Assert.NotNull(made);

        // The unknown element left out, the Label kept.
        Assert.Equal(1, made.ChildCount);
        Assert.Equal(2, said.Count);
        Assert.Equal(GuiDiagnostic.Severity.Warning, said[0].Level);
        Assert.True(MarkupFixtures.Says(said, "<Lable>"));
        Assert.True(MarkupFixtures.Says(said, "'txet'"));

        said.Clear();
        Assert.Null(loader.LoadFromString("<?xml version=\"1.0\"?>"));
        Assert.Single(said);

        // Each warning names its line: the dropped element's, the unknown attribute's own (on a
        // line of its own here), so an editor marks it and a cook's warning says where.
        said.Clear();
        Node? lined = loader.LoadFromString(
            "<Panel>\n  <Lable text=\"typo\"/>\n  <Label text=\"ok\"\n         txet=\"x\"/>\n</Panel>");

        Assert.NotNull(lined);
        Assert.Equal(2, said.Count);
        foreach (GuiDiagnostic d in said)
        {
            if (MarkupFixtures.Has(d.Message, "<Lable>"))
            {
                Assert.Equal(2u, d.Line);
            }
            else if (MarkupFixtures.Has(d.Message, "'txet'"))
            {
                Assert.Equal(4u, d.Line);
            }
        }
    }

    [Fact]
    public void ASheetsPropertyNamesAreCheckedAgainstTheStyleTableAndTheRegisteredElementTypes()
    {
        ElementTypes.RegisterGuiElements();
        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".a { colour: red; color: red; --accent: #fff; margin: 4px; }\n"
            + "button { nav-up: #b; }\n"
            + "@keyframes k { from { opactiy: 0; } to { opacity: 1; } }",
            sheet);

        StyleCheck.CheckStyleSheetNames(sheet, said);
        Assert.Equal(2, said.Count);
        Assert.True(StyleFixtures.Says(said, "'colour'"));
        Assert.Equal(1u, said[0].Line);
        Assert.True(StyleFixtures.Says(said, "'opactiy'"));

        // An element type takes it by its CSS name.
        Assert.False(StyleFixtures.Says(said, "nav-up"));
    }

    [Fact]
    public void AShorthandWhoseValueHoldsVarIsKnownByItsNameInASheetAndInMarkup()
    {
        ElementTypes.RegisterGuiElements();
        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ":root { --ink: #2B2350; --lift: 6px; }\n"
            + ".a { border: 4px solid var(--ink); padding: var(--lift) 12px;"
            + " transition: transform 120ms var(--curve, ease-out);"
            + " boder: 1px solid var(--ink); }",
            sheet);

        StyleCheck.CheckStyleSheetNames(sheet, said);
        Assert.Single(said);

        // A typo stays a typo, var() or not.
        Assert.True(StyleFixtures.Says(said, "'boder'"));

        // The same shorthands from markup, where an attribute holding var() is known by its name
        // too.
        said.Clear();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        loader.SetDiagnostics(said);
        Node? made = loader.LoadFromString(
            "<Panel border=\"4px solid var(--ink)\" padding=\"var(--lift)\"/>");

        Assert.NotNull(made);
        Assert.Empty(said);
    }

    /// The check knows shorthands by name, so the table and the expansion must agree.
    [Fact]
    public void EveryShorthandNamedInTheTableIsOneTheExpansionExpands()
    {
        // A value each parses.
        static string Sample(string name)
        {
            if (string.Equals(name, "transition", StringComparison.Ordinal)
                || string.Equals(name, "animation", StringComparison.Ordinal))
            {
                return "opacity 1s";
            }

            if (name is "flex" or "overflow" or "gap" or "padding" or "margin" or "inset"
                or "border-width" or "border-radius" or "padding-inline" or "margin-inline"
                or "inset-inline")
            {
                return "4px";
            }

            if (string.Equals(name, "flex-flow", StringComparison.Ordinal))
            {
                return "row wrap";
            }

            if (name is "border-color" or "background")
            {
                return "red";
            }

            if (string.Equals(name, "border-style", StringComparison.Ordinal))
            {
                return "solid";
            }

            // Border and its sides.
            return "1px solid red";
        }

        foreach (string shorthand in StyleProperties.StyleShorthands)
        {
            List<StyleLonghand> longhands = [];
            Assert.True(StyleProperties.ExpandStyleShorthand(shorthand, Sample(shorthand),
                longhands), shorthand);

            Assert.NotEmpty(longhands);
            Assert.False((longhands.Count == 1)
                && string.Equals(longhands[0].Name, shorthand, StringComparison.Ordinal),
                shorthand);
        }

        Assert.False(StyleProperties.IsStyleShorthand("color"));
        Assert.False(StyleProperties.IsStyleShorthand("border-top-width"));
    }
}
