using System;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget with a reflected property of its own, read by attribute selectors by its CSS name.
[GuiReflect]
public partial class FieldWidget : UIWidget
{
    [GuiProperty("placeholder")]
    public string Hint { get; set; } = string.Empty;
}

/// An element type a library registers, with a property a sheet may set by its CSS name.
[GuiReflect(true, "sheet-gauge")]
public partial class SheetGauge : UIWidget
{
    [GuiProperty("needle-width")]
    public float NeedleWidth { get; set; }
}

/// What the selectors, sheets and the parser do that the ported cases leave unchecked: attribute
/// tests against reflected properties, the state and language pseudo-classes, the An+B forms, what a
/// selector reads through its relations, the CSS-wide keywords, currentColor, origins, inline style
/// and the trace of a cascade, nested @media, imports, spritesheets, the parser's lines, and the
/// check of a sheet's names.
///
/// ALL EIGHTEEN CASES OF THE BEEF SUITE.
public class SheetsTests
{
    private static bool Sel(string selector, UIWidget element) =>
        StyleFixtures.Selects(selector, element);

    private static long Spec(string selector) => StyleFixtures.SpecificityOf(selector);

    [Fact]
    public void AttributesReadReflectedPropertiesByTheirCssNames()
    {
        FieldWidget field = new FieldWidget();
        UIWidget plain = new UIWidget();
        field.Hint = "search the list";
        field.AddClass("dark-mode");
        Assert.True(Sel("[placeholder]", field));

        // Its type has no such property.
        Assert.False(Sel("[placeholder]", plain));
        Assert.True(Sel("[placeholder=\"search the list\"]", field));
        Assert.True(Sel("[placeholder='search the list']", field));
        Assert.False(Sel("[placeholder=search]", field));
        Assert.True(Sel("[placeholder^=search]", field));
        Assert.False(Sel("[placeholder^=list]", field));
        Assert.True(Sel("[placeholder$=list]", field));
        Assert.True(Sel("[placeholder*=\"the l\"]", field));

        // An empty substring matches nothing.
        Assert.False(Sel("[placeholder*=\"\"]", field));
        Assert.True(Sel("[placeholder~=the]", field));

        // "dark-mode": dark followed by a dash.
        Assert.True(Sel("[class|=dark]", field));
        Assert.False(Sel("[class|=mode]", field));
        Assert.False(Sel("[no-such-attribute]", field));

        // No id set.
        Assert.False(Sel("[id]", field));
        field.Id = "q";
        Assert.True(Sel("[id=q]", field));

        // A bool reads as true or false; a base type's property is the derived one's too.
        Assert.True(Sel("[aria-hidden=false]", plain));
        plain.AccessHidden = true;
        Assert.True(Sel("[aria-hidden=true]", plain));
        Assert.True(Sel("[drag=auto]", field));
        plain.Tooltip = "Save";
        Assert.True(Sel("[tooltip=Save]", plain));
        Assert.False(Sel("[tooltip=Save]", field));

        // Not closed: matches nothing.
        Assert.False(Sel("[placeholder", field));
        Assert.Equal(2 * 1024, Spec("[a][b=c]"));
    }

    [Fact]
    public void PseudoClassesReadTheWidgetsStateAndWhatTheInspectorForces()
    {
        UIWidget w = StyleFixtures.Widget("button");
        Assert.False(Sel(":hover", w));
        w.Hovered = true;
        Assert.True(Sel(":hover", w));
        w.Hovered = false;
        Assert.False(Sel(":active", w));
        w.Pressed = true;
        Assert.True(Sel("button:active", w));
        w.Pressed = false;
        Assert.True(Sel(":enabled", w));
        Assert.False(Sel(":disabled", w));
        w.Enabled = false;
        Assert.True(Sel(":disabled", w));
        Assert.False(Sel(":enabled", w));
        w.Enabled = true;

        // Forced (the inspector): it reads as set; forced disabled is not enabled; forced
        // focus-visible counts as focus too.
        w.ForcedStyleStates = Node.StateHover | Node.StateDisabled | Node.StateFocusVisible;
        Assert.True(Sel(":hover", w));
        Assert.True(Sel(":disabled", w));
        Assert.False(Sel(":enabled", w));
        Assert.True(Sel(":focus", w));
        Assert.True(Sel(":focus-visible", w));
        w.ForcedStyleStates = 0;
        Assert.False(Sel(":hover", w));

        // applyPseudo false: what follows interaction is ignored, the structure is not.
        StyleSelector s = new StyleSelector("button:hover:focus");
        Assert.False(s.Select(w));
        Assert.True(s.Select(w, false));
        StyleSelector structural = new StyleSelector("button:hover:empty");
        UIWidget inside = StyleFixtures.Widget("x");
        w.AddChild(inside);
        Assert.False(structural.Select(w, false));

        // A widget's own states.
        CheckedWidget checkedOne = new CheckedWidget();
        Assert.True(Sel(":checked", checkedOne));
        Assert.False(Sel(":checked", w));

        // Nothing it reports is editable.
        Assert.True(Sel(":read-only", w));
        Assert.False(Sel(":read-write", w));
        Assert.False(Sel(":selected", w));
        Assert.False(Sel(":placeholder-shown", w));
        w.ForcedStyleStates = Node.StateChecked;

        // Forced checked reads as set.
        Assert.True(Sel(":checked", w));
        w.ForcedStyleStates = 0;
    }

    [Fact]
    public void FocusFocusWithinAndRoot()
    {
        UIWidget panel = StyleFixtures.Widget("panel");
        UIWidget input = StyleFixtures.Widget("input");
        panel.AddChild(input);
        Assert.False(Sel(":focus", input));
        Assert.False(Sel("panel:focus-within", panel));
        input.HandleFocusGained();
        Assert.True(Sel("input:focus", input));
        Assert.True(Sel("panel:focus-within", panel));
        Assert.True(Sel("input:focus-within", input));
        Assert.False(Sel("panel:focus", panel));

        // Not by the keyboard.
        Assert.False(Sel(":focus-visible", input));
        input.HandleFocusLost();
        Assert.False(Sel("panel:focus-within", panel));

        // :root: under no widget (a plain node above it still leaves it the top widget).
        Assert.True(Sel(":root", panel));
        Assert.False(Sel(":root", input));
        Node holder = new Node();
        holder.AddChild(panel);
        Assert.True(Sel(":root", panel));

        // The combinators step over a plain node: it is no widget to match.
        Assert.False(Sel(":root > panel", panel));
    }

    [Fact]
    public void LangMatchesALanguageAndItsRegionsInheritedFromAbove()
    {
        UIWidget parent = StyleFixtures.Widget("panel");
        UIWidget child = StyleFixtures.Widget("label");
        parent.AddChild(child);
        parent.Lang = "PT_br";

        // Its parent's, any case, _ as -.
        Assert.True(Sel(":lang(pt)", child));
        Assert.True(Sel(":lang(pt-BR)", child));

        // A prefix that is not a whole subtag.
        Assert.False(Sel(":lang(p)", child));
        Assert.False(Sel(":lang(en)", child));
        Assert.True(Sel(":lang(en, pt)", child));
        child.Lang = "en";
        Assert.True(Sel(":lang(en)", child));

        // An empty list matches nothing.
        Assert.False(Sel(":lang()", child));

        // The list counts once.
        Assert.Equal(1024, Spec(":lang(en, fr)"));
    }

    [Fact]
    public void NthFormsAndTheMatchesAlias()
    {
        Row row = new Row("bbbbb");

        // 5, 3, 1.
        Assert.True(Sel(":nth-child(-2n+5)", row[0]));
        Assert.False(Sel(":nth-child(-2n+5)", row[1]));
        Assert.True(Sel(":nth-child(-2n+5)", row[4]));
        Assert.True(Sel(":nth-child(n)", row[3]));
        Assert.True(Sel(":nth-child(+3)", row[2]));

        // White space inside.
        Assert.True(Sel(":nth-child( 2n + 1 )", row[4]));
        Assert.True(Sel(":nth-child(3n)", row[2]));
        Assert.False(Sel(":nth-child(3n)", row[3]));
        Assert.True(Sel(":nth-last-child(2n)", row[3]));

        // Not an+b: matches nothing.
        Assert.False(Sel(":nth-child(2x+1)", row[0]));
        Assert.False(Sel(":nth-child()", row[0]));

        // :is's old name.
        Assert.True(Sel(":matches(button)", row[0]));

        // An empty list matches nothing.
        Assert.False(Sel(":is()", row[0]));
        Assert.Equal(2 * 1024, Spec(":nth-child(2):first-child"));
    }

    [Fact]
    public void WhatASelectorReadsThroughItsRelations()
    {
        static uint Ancestor(string selector)
        {
            uint ancestor = 0;
            uint sibling = 0;
            StyleSelector s = new StyleSelector(selector);
            s.CollectRelationStates(ref ancestor, ref sibling);
            return ancestor;
        }

        static uint Sibling(string selector)
        {
            uint ancestor = 0;
            uint sibling = 0;
            StyleSelector s = new StyleSelector(selector);
            s.CollectRelationStates(ref ancestor, ref sibling);
            return sibling;
        }

        Assert.Equal(Pseudo.Hover, Ancestor(":hover x"));
        Assert.Equal(0u, Sibling(":hover x"));
        Assert.Equal(Pseudo.FocusWithin, Ancestor(":focus-within > x"));
        Assert.Equal(Pseudo.Checked, Sibling(":checked + x"));
        Assert.Equal(0u, Ancestor(":checked + x"));

        // The subject's own state is not a relation's.
        Assert.Equal(0u, Ancestor("x:hover"));
        Assert.Equal(0u, Sibling("x:hover"));

        // Nested in an ancestor's compound, then nested in the subject.
        Assert.Equal(Pseudo.Hover, Ancestor(":not(:hover) x"));
        Assert.Equal(Pseudo.Active, Ancestor("x:is(:active y)"));

        // Structure is no state.
        Assert.Equal(0u, Ancestor("a:first-child x"));

        static bool Reads(string selector) => new StyleSelector(selector).ReadsSiblings;

        Assert.True(Reads("li:nth-child(odd)"));
        Assert.True(Reads("a + b"));
        Assert.True(Reads("a ~ b"));
        Assert.True(Reads("x:not(:first-child)"));
        Assert.False(Reads("a b"));
        Assert.False(Reads("a > b:hover"));

        static int Above(string selector, StringBuilder outFirstClass)
        {
            int count = 0;
            StyleSelector s = new StyleSelector(selector);
            s.ForEachSiblingReadAbove(compound =>
            {
                if ((count == 0) && (compound.Classes.Count != 0))
                {
                    _ = outFirstClass.Append(compound.Classes[0]);
                }

                count++;
            });

            return count;
        }

        StringBuilder first = new StringBuilder();
        Assert.Equal(1, Above(".row:first-child .label", first));
        Assert.Equal("row", first.ToString());

        // The subject alone: its children's place.
        Assert.Equal(0, Above("li:nth-child(odd)", new StringBuilder()));
        Assert.Equal(0, Above(".a + .b", new StringBuilder()));
        _ = first.Clear();
        Assert.Equal(2, Above(".a + .b .c", first));
        Assert.Equal("a", first.ToString());
    }

    [Fact]
    public void MatchesIdentityAsksNeitherStateNorPosition()
    {
        Row row = new Row("bb");
        row[1].AddClass("a");
        StyleSelector s = new StyleSelector("button.a:hover:first-child");
        Assert.True(s.RuleAt(0).MatchesIdentity(row[1]));
        Assert.False(s.RuleAt(0).Matches(row[1]));

        // No class a.
        Assert.False(s.RuleAt(0).MatchesIdentity(row[0]));
        StyleSelector never = new StyleSelector("button.a:frob");
        Assert.False(never.RuleAt(0).MatchesIdentity(row[1]));
        Assert.True(never.IsNever);
        StyleSelector parsed = new StyleSelector("panel > #ok.x::thumb");
        Assert.Equal(2, parsed.RuleCount);
        Assert.Equal(Combinator.Child, parsed.RuleAt(1).Combinator);
        Assert.Equal("ok", parsed.RuleAt(1).Id);
        Assert.Equal("x", parsed.RuleAt(1).Classes[0]);
        Assert.Equal("thumb", parsed.PseudoElement);
        Assert.Equal("panel", parsed.RuleAt(0).Tag);

        // A pseudo-element counts as a tag.
        Assert.Equal(1 + 1048576 + 1024 + 1, parsed.Specificity);

        // A copy is whole: it matches as the original does.
        StyleSelector copy = new StyleSelector();
        copy.Set(s);
        Assert.Equal(s.Specificity, copy.Specificity);
        row[1].Hovered = true;

        // Not first.
        Assert.False(copy.Select(row[1]));
        Assert.True(copy.RuleAt(0).MatchesIdentity(row[1]));
    }

    [Fact]
    public void TheCssWideKeywordsSettleAgainstTheTableAndTheParent()
    {
        ResolvedStyle parent = new ResolvedStyle();
        parent.Set("opacity", "0.5");
        parent.Set("color", "red");
        parent.Finalize();
        ResolvedStyle child = new ResolvedStyle();

        // Not an inherited property: the parent's value.
        child.Set("opacity", "inherit");

        // Inherited: it inherits, so it goes.
        child.Set("color", "unset");

        // The table's initial value.
        child.Set("visibility", "initial");

        // Not inherited: unset is initial.
        child.Set("padding-top", "unset");

        // No initial value, not inherited: the node's own.
        child.Set("vertical-align", "initial");

        // No initial value, inherited: kept, stops inheriting.
        child.Set("font-family", "initial");

        // The parent has none: it goes.
        child.Set("width", " inherit ");
        child.SettleKeywords(parent);
        Assert.Equal("0.5", child.Get("opacity"));
        Assert.True(NodeFixtures.Near(child.Value("opacity")!.Number, 0.5f));
        Assert.False(child.Has("color"));
        Assert.Equal("visible", child.Get("visibility"));
        Assert.Equal("visible", child.Value("visibility")!.Keyword);
        Assert.Equal("0", child.Get("padding-top"));
        Assert.False(child.Has("vertical-align"));
        Assert.Equal("initial", child.Get("font-family"));
        Assert.Null(child.Value("font-family"));
        Assert.False(child.Has("width"));
    }

    [Fact]
    public void SetFinalizeOverrideAndRemove()
    {
        ResolvedStyle s = new ResolvedStyle();

        // Empty: settled.
        Assert.True(s.IsFinalized);
        s.Set("--gap", "3px");
        s.Set("padding", "var(--gap) 1px");
        s.Set("margin-top", "var(--none)");
        Assert.False(s.IsFinalized);
        Assert.False(s.Has("padding-top"));
        s.Finalize();
        Assert.True(s.IsFinalized);

        // Its longhands instead.
        Assert.False(s.Has("padding"));
        Assert.Equal("3px", s.Get("padding-top"));
        Assert.Equal("1px", s.Get("padding-left"));

        // A var() with no value drops its declaration.
        Assert.False(s.Has("margin-top"));
        Assert.Equal("3px", s.Get("--gap"));

        // var() falls back to the inherited style's custom properties.
        ResolvedStyle parent = new ResolvedStyle();
        parent.Set("--tint", "blue");
        ResolvedStyle child = new ResolvedStyle();
        child.Set("color", "var(--tint)");
        child.Finalize(parent);
        Assert.Equal("blue", child.Get("color"));

        // An important value resists a later normal one, not a later important one.
        s.Set("opacity", "0.1", true);
        s.Set("opacity", "0.9");
        Assert.Equal("0.1", s.Get("opacity"));
        s.Set("opacity", "0.7", true);
        Assert.Equal("0.7", s.Get("opacity"));

        StyleValue value = new StyleValue
        {
            Kind = StyleValueKind.Number,
            Number = 0.25f,
        };

        s.Override("opacity", value);
        Assert.True(NodeFixtures.Near(s.Value("opacity")!.Number, 0.25f));

        // Its text stays.
        Assert.Equal("0.7", s.Get("opacity"));

        // A property it did not have.
        s.Override("z-tween", value);
        Assert.True(s.Has("z-tween"));
        s.Remove("opacity");
        Assert.False(s.Has("opacity"));

        ResolvedStyle copy = new ResolvedStyle();
        copy.Set(s);
        Assert.Equal(s.Count, copy.Count);
        Assert.Equal("3px", copy.Get("padding-top"));
        copy.Clear();
        Assert.Equal(0, copy.Count);
        Assert.True(copy.IsFinalized);
    }

    [Fact]
    public void CurrentColorReadsTheNearestDeclaredColor()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "panel { color: blue; } "
            + "button { color: red; border-top-color: currentColor; } "
            + "label { background-color: CurrentColor; } "
            + "tag { color: currentcolor; }", sheet);

        UIWidget panel = StyleFixtures.Widget("panel");
        ResolvedStyle parent = new ResolvedStyle();
        sheet.Resolve(panel, parent);

        UIWidget button = StyleFixtures.Widget("button");
        ResolvedStyle own = new ResolvedStyle();
        sheet.Resolve(button, new MediaContext(), true, default, parent, own);

        // Its own colour.
        Assert.Equal("red", own.Get("border-top-color"));

        UIWidget label = StyleFixtures.Widget("label");
        ResolvedStyle inheriting = new ResolvedStyle();
        sheet.Resolve(label, new MediaContext(), true, default, parent, inheriting);

        // The parent's, in any case.
        Assert.Equal("blue", inheriting.Get("background-color"));
        ResolvedStyle alone = new ResolvedStyle();
        sheet.Resolve(label, alone);

        // No colour anywhere: it goes.
        Assert.False(alone.Has("background-color"));

        UIWidget tag = StyleFixtures.Widget("tag");
        ResolvedStyle colorItself = new ResolvedStyle();
        sheet.Resolve(tag, new MediaContext(), true, default, parent, colorItself);

        // color: currentColor is the parent's.
        Assert.Equal("blue", colorItself.Get("color"));

        Assert.True(ResolvedStyle.HasCurrentColor("1px solid CURRENTCOLOR"));
        Assert.False(ResolvedStyle.HasCurrentColor("red"));
    }

    [Fact]
    public void OriginsInlineStyleAndTheTraceOfACascade()
    {
        UIWidget w = StyleFixtures.Widget("button", "ok");
        w.AddClass("a");
        StyleSheet low = new StyleSheet();
        CSSParser.Parse(
            "#ok { opacity: 0.1; } .a { color: red; } button { color: blue !important; }"
            + " .a { padding: 1; }", low);

        StyleSheet high = new StyleSheet();
        CSSParser.Parse("button { opacity: 0.9; }", high);
        List<StyleRuleMatch> matches = [];
        low.CollectMatches(w, new MediaContext(), true, default, 0, matches);
        high.CollectMatches(w, new MediaContext(), true, default, 1, matches);
        Assert.Equal(5, matches.Count);

        List<InlineStyleDeclaration> inlineStyle = [];
        void Inline(string name, string value) => inlineStyle.Add(new InlineStyleDeclaration
        {
            Name = name,
            Value = value,
        });

        Inline("color", "green");
        Inline("padding-left", "7");

        ResolvedStyle rs = new ResolvedStyle();
        StyleSheet.Cascade(matches, null, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(inlineStyle), rs);

        // A later origin wins over an id; !important over the inline style; the inline style over
        // the rules.
        Assert.Equal("0.9", rs.Get("opacity"));
        Assert.Equal("blue", rs.Get("color"));
        Assert.Equal("7", rs.Get("padding-left"));
        Assert.Equal("1", rs.Get("padding-top"));

        List<LonghandTrace> traces = [];
        StyleSheet.Trace(matches, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(inlineStyle), traces);
        LonghandTrace? Find(string name)
        {
            foreach (LonghandTrace t in traces)
            {
                if (t.Name == name)
                {
                    return t;
                }
            }

            return null;
        }

        LonghandTrace? color = Find("color");
        Assert.NotNull(color);
        Assert.Equal(3, color.Declarations.Count);

        // The winner first.
        Assert.Equal("blue", color.Declarations[0].Value);
        Assert.True(color.Declarations[0].Important);

        // Inline: no rule.
        Assert.Equal("green", color.Declarations[1].Value);
        Assert.Null(color.Declarations[1].Rule);
        Assert.Equal("red", color.Declarations[2].Value);
        Assert.NotNull(color.Declarations[2].Rule);
        LonghandTrace? opacity = Find("opacity");
        Assert.NotNull(opacity);
        Assert.Equal(2, opacity.Declarations.Count);
        Assert.Equal("0.9", opacity.Declarations[0].Value);
        Assert.Equal(1u, opacity.Declarations[0].Origin);
        LonghandTrace? paddingLeft = Find("padding-left");
        Assert.NotNull(paddingLeft);
        Assert.Equal(2, paddingLeft.Declarations.Count);
        Assert.Equal("7", paddingLeft.Declarations[0].Value);

        // The shorthand, as this longhand.
        Assert.Equal("1", paddingLeft.Declarations[1].Value);
        Assert.Null(Find("padding"));
    }

    [Fact]
    public void CollectMatchesHonoursTheAncestorFilterAndThePartsStates()
    {
        UIWidget page = StyleFixtures.Widget("panel");
        page.AddClass("page");
        UIWidget w = StyleFixtures.Widget("slider");
        page.AddChild(w);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".page slider { opacity: 0.5; } slider::thumb { color: red; }"
            + " slider::thumb:hover { color: blue; }", sheet);

        List<StyleRuleMatch> matches = [];
        sheet.CollectMatches(w, new MediaContext(), true, default, 0, matches);
        Assert.Single(matches);
        matches.Clear();
        AncestorFilter filter = new AncestorFilter();

        // Told no ancestor has .page.
        sheet.CollectMatches(w, new MediaContext(), true, default, 0, matches, 0, filter);
        Assert.Empty(matches);
        filter.Push(page);
        sheet.CollectMatches(w, new MediaContext(), true, default, 0, matches, 0, filter);
        Assert.Single(matches);

        matches.Clear();
        sheet.CollectMatches(w, new MediaContext(), true, "thumb", 0, matches);

        // The part's :hover asks for a state it does not have.
        Assert.Single(matches);
        matches.Clear();
        sheet.CollectMatches(w, new MediaContext(), true, "thumb", 0, matches, Pseudo.Hover);
        Assert.Equal(2, matches.Count);
        ResolvedStyle rs = new ResolvedStyle();
        StyleSheet.Cascade(matches, null, default, rs);
        Assert.Equal("blue", rs.Get("color"));
        matches.Clear();
        sheet.CollectMatches(w, new MediaContext(), false, "thumb", 0, matches);

        // applyPseudo false: the part's states are not asked.
        Assert.Equal(2, matches.Count);
    }

    [Fact]
    public void AnInnerMediaBlockReplacesTheOuter()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@media (min-width: 600px) { a { color: red; }"
            + " @media (max-width: 100px) { b { color: blue; } } }", sheet);

        Assert.Equal(2, sheet.RuleCount);
        Assert.True(sheet.Rules[0].Media.Evaluate(new MediaContext(800.0f, 0.0f, 96.0f)));
        Assert.False(sheet.Rules[0].Media.Evaluate(new MediaContext(50.0f, 0.0f, 96.0f)));

        // The outer condition is not kept.
        Assert.True(sheet.Rules[1].Media.Evaluate(new MediaContext(50.0f, 0.0f, 96.0f)));
        Assert.False(sheet.Rules[1].Media.Evaluate(new MediaContext(800.0f, 0.0f, 96.0f)));
        StyleSheet plain = new StyleSheet();
        CSSParser.Parse("a { color: red; }", plain);
        Assert.True(plain.Rules[0].Media.IsEmpty);
    }

    [Fact]
    public void ImportsAreReadInTheirFormsAndAnImportedSheetGoesFirst()
    {
        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@import \"a.css\"; @import url(b.css); @import url( 'c.css' ) screen; @import;"
            + " @import \"\"; .b { opacity: 0.5; }",
            "main.css", said, sheet);

        Assert.Equal(3, sheet.Imports.Count);
        Assert.Equal("a.css", sheet.Imports[0]);
        Assert.Equal("b.css", sheet.Imports[1]);
        Assert.Equal("c.css", sheet.Imports[2]);

        // The two with no path.
        Assert.Equal(2, said.Count);
        Assert.True(StyleFixtures.Says(said, "an at-rule it does not read: @import"));

        StyleSheet imported = new StyleSheet();
        CSSParser.Parse(
            ".b { opacity: 0.25; } .a { opacity: 0.1; } @keyframes k { to { opacity: 0; } } "
            + "@font-face { font-family: F; src: url(f.ttf); }"
            + " @spritesheet s { src: url(s.png); }", imported);

        CSSParser.Parse("@keyframes own { to { opacity: 1; } }", sheet);
        sheet.PrependImported(imported);
        Assert.Equal(3, sheet.RuleCount);

        // The import's first, its own after.
        Assert.Equal(".b", sheet.Rules[0].SelectorText);
        Assert.Equal(".b", sheet.Rules[2].SelectorText);
        Assert.Equal(2, sheet.KeyframesCount);

        // Its own first, the import's after.
        Assert.Equal("own", sheet.AllKeyframes[0].Name);
        Assert.NotNull(sheet.FindKeyframes("k"));
        Assert.Single(sheet.FontFaces);
        Assert.Single(sheet.Spritesheets);

        // Taken, not copied.
        Assert.Equal(0, imported.RuleCount);
        Assert.Equal(0, imported.KeyframesCount);

        UIWidget b = StyleFixtures.Widget("x");
        b.AddClass("b");
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(b, rs);

        // The importing sheet wins the tie.
        Assert.Equal("0.5", rs.Get("opacity"));
    }

    [Fact]
    public void SpritesheetsNameRegionsAndASheetsUrlsResolveToThem()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@spritesheet ui { src: url(\"atlas.png\"); button-normal: 0px 0px 64px 32px;"
            + " button-hover: 64 0 64 32; short: 1 2 3; } "
            + "@spritesheet nothing { a: 0 0 1 1; } "
            + "button { background-image: url(button-normal); } "
            + "button:hover { background-image: url('button-hover'), url(other.png); } "
            + ".x { color: red; }", sheet);

        // One without a source is dropped.
        Assert.Single(sheet.Spritesheets);
        Spritesheet ui = sheet.Spritesheets[0];
        Assert.Equal("ui", ui.Name);
        Assert.Equal("atlas.png", ui.Source);

        // Three numbers are no region.
        Assert.Equal(2, ui.Sprites.Count);
        Assert.Equal("button-hover", ui.Sprites[1].Name);
        Assert.True(NodeFixtures.Near(ui.Sprites[1].X, 64.0f));
        Assert.True(NodeFixtures.Near(ui.Sprites[1].Height, 32.0f));

        Spritesheet[] sheets = [.. sheet.Spritesheets];
        sheet.ResolveSprites(sheets);
        Assert.Equal("url(atlas.png#xywh=0,0,64,32)", sheet.Rules[0].Properties[0].Value);
        Assert.Equal(
            "url(atlas.png#xywh=64,0,64,32), url(other.png)",
            sheet.Rules[1].Properties[0].Value);

        Assert.Equal("red", sheet.Rules[2].Properties[0].Value);
    }

    [Fact]
    public void TheParserSaysWhereItSkips()
    {
        List<GuiDiagnostic> said = [];
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "a { color: red; }\n"
            + "\n"

            // Line 3: the list's line.
            + "  .b:frob,\n"
            + "  .c { color: blue; }\n"
            + "@spritesheet s { src: url(x.png);\n"

            // Line 6.
            + "  oops; }\n"

            // Line 7.
            + "@namespace svg;\n"

            // Line 9.
            + "/* a\n comment */ stray",
            "lines.css", said, sheet);

        Assert.Equal(3, sheet.RuleCount);
        Assert.Equal(3u, sheet.Rules[1].Line);
        Assert.Equal(3u, sheet.Rules[2].Line);
        uint LineOf(string part)
        {
            foreach (GuiDiagnostic d in said)
            {
                if (d.Message.Contains(part, StringComparison.Ordinal))
                {
                    return d.Line;
                }
            }

            return uint.MaxValue;
        }

        Assert.Equal(4, said.Count);
        Assert.Equal(3u, LineOf("the selector .b:frob matches nothing"));
        Assert.Equal(6u, LineOf("a declaration with no colon: oops"));
        Assert.Equal(7u, LineOf("an at-rule it does not read: @namespace svg"));
        Assert.Equal(9u, LineOf("text with no rule block: stray"));

        List<GuiDiagnostic> open = [];
        StyleSheet unclosed = new StyleSheet();
        CSSParser.Parse("a { color: red; }\nd { color: red;", "", open, unclosed);
        Assert.Equal(2, unclosed.RuleCount);
        Assert.Single(open);
        Assert.Equal(2u, open[0].Line);
        Assert.Equal("the rule for d is not closed", open[0].Message);
        Assert.Equal("red", unclosed.Rules[1].Properties[0].Value);
    }

    [Fact]
    public void StyleCheckKnowsTheTableCustomPropertiesShorthandsAndRegisteredNames()
    {
        string[] none = [];
        Assert.True(StyleCheck.IsKnownStyleName("--accent", none));

        // No name after the dashes.
        Assert.False(StyleCheck.IsKnownStyleName("--", none));
        Assert.True(StyleCheck.IsKnownStyleName("color", none));
        Assert.True(StyleCheck.IsKnownStyleName("border", none));
        Assert.True(StyleCheck.IsKnownStyleName("margin", none));
        Assert.False(StyleCheck.IsKnownStyleName("colour", none));
        Assert.False(StyleCheck.IsKnownStyleName("needle-width", none));
        string[] names = ["needle-width"];
        Assert.True(StyleCheck.IsKnownStyleName("needle-width", names));

        Assert.True(ElementTypes.Register(SheetGauge.StaticGuiType));
        try
        {
            List<string> registered = [];
            StyleCheck.RegisteredCssNames(registered);

            // Its own, then a base's (Node's).
            Assert.Contains("needle-width", registered);
            Assert.Contains("nav-up", registered);
            int navUps = 0;
            foreach (string n in registered)
            {
                if (n == "nav-up")
                {
                    navUps++;
                }
            }

            // Each once.
            Assert.Equal(1, navUps);

            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(
                ".a { colour: red; color: red; --accent: #fff; margin: 4px; }\n"
                + "sheet-gauge { needle-width: 2; nav-up: #b; }\n"
                + "@keyframes k { from { opactiy: 0; animation-timing-function: ease; }"
                + " to { opacity: 1; } }", sheet);

            List<GuiDiagnostic> said = [];
            StyleCheck.CheckStyleSheetNames(sheet, said);
            Assert.Equal(2, said.Count);
            Assert.Equal(".a sets 'colour', which no style or element takes", said[0].Message);
            Assert.Equal(1u, said[0].Line);
            Assert.Equal("@keyframes k sets 'opactiy', which no style takes", said[1].Message);
            Assert.Equal(0u, said[1].Line);
            Assert.False(StyleFixtures.Says(said, "needle-width"));
            Assert.False(StyleFixtures.Says(said, "nav-up"));
        }
        finally
        {
            ElementTypes.Unregister(SheetGauge.StaticGuiType);
        }
    }

    [Fact]
    public void CopiesAreDeep()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@import url(x.css); a:not(.b) { color: red; } @keyframes k { to { opacity: 0; } }"
            + " @font-face { font-family: F; src: url(f.ttf); }",
            "one.css", sheet);

        StyleSheet copy = new StyleSheet();
        copy.Set(sheet);
        Assert.Equal("one.css", copy.Name);
        Assert.Equal(1, copy.RuleCount);
        Assert.Equal(1, copy.KeyframesCount);
        Assert.Single(copy.FontFaces);
        Assert.Single(copy.Imports);
        Assert.NotSame(sheet.Rules[0], copy.Rules[0]);
        Assert.Equal(sheet.Rules[0].Specificity, copy.Rules[0].Specificity);
        sheet.Rules[0].SetProperty("color", "blue");
        Assert.Equal("red", copy.Rules[0].Properties[0].Value);
        UIWidget a = StyleFixtures.Widget("a");
        Assert.True(copy.Rules[0].Selector.Select(a));
        a.AddClass("b");

        // Its nested selector came too.
        Assert.False(copy.Rules[0].Selector.Select(a));
        Assert.Same(copy.Rules[0], copy.MutableRule(copy.Rules[0]));
        Assert.Null(copy.MutableRule(sheet.Rules[0]));
    }
}
