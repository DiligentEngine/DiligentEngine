using System;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// StyleSelector: parsing, specificity, and matching against the UIWidget identity (tag, id and
/// class), the structural pseudo-classes, :not/:is/:where, the combinators, and the ancestor keys
/// and filter that keep a large sheet cheap; the control-state pseudo-classes, the attribute
/// selectors over reflected properties, and the widgets' own states.
///
/// ALL NINETEEN CASES OF THE BEEF SUITE. The last four waited on a SceneRoot, a StyleManager and
/// CheckBox, and land with them: the control-state pseudo-classes, what a structural or state
/// match restyles, the attribute selectors, and the widgets' own states with :focus-within.
public class StyleSelectorTests
{
    private static bool Sel(ReadOnlySpan<char> selector, UIWidget element) =>
        StyleFixtures.Selects(selector, element);

    private static long Spec(ReadOnlySpan<char> selector) =>
        StyleFixtures.SpecificityOf(selector);

    [Fact]
    public void SpecificityBuckets()
    {
        Assert.Equal(1, Spec("button"));
        Assert.Equal(1024, Spec(".primary"));
        Assert.Equal(1048576, Spec("#ok"));
        Assert.Equal(1048576 + 1024 + 1, Spec("button.primary#ok"));
        Assert.Equal(0, Spec("*"));

        // A tag and a class across two compounds.
        Assert.Equal(1 + 1024, Spec("div .item"));

        // A pseudo-class counts as a class.
        Assert.Equal(1 + 1024, Spec("button:hover"));
    }

    [Fact]
    public void TagIdClassMatching()
    {
        UIWidget w = StyleFixtures.Widget("button", "ok");
        w.AddClass("primary");

        Assert.True(Sel("button", w));
        Assert.False(Sel("span", w));
        Assert.True(Sel("#ok", w));
        Assert.False(Sel("#cancel", w));
        Assert.True(Sel(".primary", w));
        Assert.False(Sel(".large", w));
        Assert.True(Sel("button.primary#ok", w));
        Assert.False(Sel("button.large", w));
        Assert.True(Sel("*", w));
    }

    [Fact]
    public void DescendantVsChildCombinators()
    {
        UIWidget container = new UIWidget();
        container.AddClass("container");
        UIWidget mid = new UIWidget();
        UIWidget deep = StyleFixtures.Widget("button");
        container.AddChild(mid);
        mid.AddChild(deep);

        // The container is an ancestor of the button.
        Assert.True(Sel(".container button", deep));

        // The button's direct parent is `mid`, so the child combinator does not match.
        Assert.False(Sel(".container > button", deep));

        UIWidget direct = StyleFixtures.Widget("button");
        container.AddChild(direct);
        Assert.True(Sel(".container > button", direct));
        Assert.True(Sel(".container button", direct));
    }

    [Fact]
    public void SiblingCombinatorsPlusRightAfterAndTildeAnywhereAfter()
    {
        Row row = new Row("blbb");
        Assert.True(Sel("button + label", row[1]));
        Assert.True(Sel("label + button", row[2]));

        // Not right after the label.
        Assert.False(Sel("label + button", row[3]));

        Assert.True(Sel("label ~ button", row[3]));

        // Before it.
        Assert.False(Sel("label ~ button", row[0]));

        Assert.True(Sel("button+label", row[1]));
    }

    [Fact]
    public void StructuralPseudoClassesCountWidgetsAmongTheirSiblings()
    {
        Row row = new Row("blbbl");
        Assert.True(Sel(":first-child", row[0]));
        Assert.False(Sel(":first-child", row[1]));
        Assert.True(Sel(":last-child", row[4]));
        Assert.True(Sel("button:first-of-type", row[0]));
        Assert.True(Sel("label:first-of-type", row[1]));
        Assert.True(Sel("button:last-of-type", row[3]));

        // The third.
        Assert.True(Sel(":nth-child(2n+1)", row[2]));

        Assert.False(Sel(":nth-child(odd)", row[1]));
        Assert.True(Sel(":nth-child(even)", row[3]));
        Assert.True(Sel(":nth-child(3)", row[2]));
        Assert.True(Sel(":nth-child(-n+2)", row[1]));
        Assert.False(Sel(":nth-child(-n+2)", row[2]));
        Assert.True(Sel(":nth-last-child(1)", row[4]));
        Assert.True(Sel("button:nth-of-type(2)", row[2]));
        Assert.True(Sel("label:nth-last-of-type(1)", row[4]));

        Row only = new Row("b");
        Assert.True(Sel(":only-child", only[0]));
        Assert.False(Sel(":only-child", row[0]));
        Assert.True(Sel(":empty", row[0]));
        Assert.False(Sel(":empty", row.Parent));
    }

    [Fact]
    public void NotIsAndWhereWithTheirSpecificity()
    {
        UIWidget w = StyleFixtures.Widget("button", "ok");
        w.AddClass("primary");

        Assert.True(Sel("button:not(.large)", w));
        Assert.False(Sel("button:not(.primary)", w));
        Assert.False(Sel(":not(label, .primary)", w));
        Assert.True(Sel(":is(label, .primary)", w));
        Assert.False(Sel(":is(label, .large)", w));
        Assert.True(Sel(":where(#ok)", w));

        // :not and :is add their most specific argument; :where adds nothing.
        Assert.Equal(1048576, Spec(":is(.a, #b)"));
        Assert.Equal(1 + 1024, Spec("button:not(.a)"));
        Assert.Equal(1, Spec(":where(#b) button"));
    }

    [Fact]
    public void AnUnknownPseudoClassOrAStrayCharacterMakesTheRuleMatchNothing()
    {
        UIWidget w = StyleFixtures.Widget("button");
        Assert.False(Sel("button:hovr", w));
        Assert.False(Sel(":frobnicate(2)", w));
        Assert.False(Sel("button:nth-child(banana)", w));
        Assert.False(Sel("button$", w));
        Assert.True(Sel("button", w));
    }

    [Fact]
    public void CombinatorsTryEveryCandidateNotOnlyTheNearest()
    {
        // a.x > b > b > c, where c's NEAREST `b` ancestor is not a child of .x, so a greedy walk
        // fails and a backtracking one does not.
        UIWidget x = new UIWidget();
        x.AddClass("x");
        UIWidget b1 = StyleFixtures.Widget("b");
        UIWidget b2 = StyleFixtures.Widget("b");
        UIWidget c = StyleFixtures.Widget("c");
        x.AddChild(b1);
        b1.AddChild(b2);
        b2.AddChild(c);

        Assert.True(Sel(".x > b c", c));
        Assert.True(Sel(".x > b > b > c", c));
        Assert.False(Sel(".x > c", c));
    }

    [Fact]
    public void ASheetsSelectorListsSplitOnlyAtTheirTopLevel()
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ":is(.a, .b), label { opacity: 0.5; } [title=\"x, y\"] { opacity: 0.2; }", sheet);
        Assert.Equal(3, sheet.RuleCount);

        UIWidget w = new UIWidget();
        w.AddClass("b");
        Assert.True(sheet.Rules[0].Selector.Select(w));
    }

    [Fact]
    public void TheAncestorKeysComeFromCompoundsAChildOrDescendantCombinatorReaches()
    {
        StyleSelector parentOfSibling = new StyleSelector("panel > label + .note");

        // The label's parent is .note's parent too.
        Assert.True(Has(parentOfSibling, "panel"));
        Assert.False(Has(parentOfSibling, "label"));

        // The subject's own names are not an ancestor's.
        Assert.False(Has(parentOfSibling, "note"));

        StyleSelector siblingOfParent = new StyleSelector("panel + #box .cell");
        Assert.True(Has(siblingOfParent, "box"));

        // Only a sibling of an ancestor, which is not one itself.
        Assert.False(Has(siblingOfParent, "panel"));

        StyleSelector many = new StyleSelector(".a.b .c.d .e .f");
        Assert.Equal(StyleSelector.AncestorKeyCount, many.AncestorKeys.Length);

        StyleSelector none = new StyleSelector("button:hover");
        Assert.Equal(0, none.AncestorKeys.Length);

        static bool Has(StyleSelector s, ReadOnlySpan<char> name)
        {
            ulong wanted = Hashing.HashText(name);
            foreach (ulong key in s.AncestorKeys)
            {
                if (key == wanted)
                {
                    return true;
                }
            }

            return false;
        }
    }

    [Fact]
    public void TheAncestorFilterTurnsAwayARuleWhoseAncestorIsMissingAndNeverOneThatCouldMatch()
    {
        UIWidget top = StyleFixtures.Widget("panel", "top");
        top.AddClass("page");
        UIWidget deep = StyleFixtures.Widget("panel");
        deep.AddClass("deep");

        StyleSelector needsPage = new StyleSelector(".page .cell");
        StyleSelector needsTop = new StyleSelector("#top > .cell");
        StyleSelector needsDeep = new StyleSelector(".deep .cell");

        AncestorFilter filter = new AncestorFilter();
        Assert.False(filter.MayMatch(needsPage));
        filter.Push(top);
        Assert.True(filter.MayMatch(needsPage));
        Assert.True(filter.MayMatch(needsTop));
        Assert.False(filter.MayMatch(needsDeep));

        // More of one name than a counter holds: popping all but one still says maybe, because a
        // saturated counter cannot be decremented back to a reliable zero.
        for (int i = 0; i < 300; i++)
        {
            filter.Push(deep);
        }

        for (int i = 0; i < 299; i++)
        {
            filter.Pop();
        }

        Assert.True(filter.MayMatch(needsDeep));
        filter.Pop();
        filter.Pop();
        Assert.False(filter.MayMatch(needsPage));
    }

    [Fact]
    public void PositionsAndSiblingsFollowTheChildrenAsTheyAreAddedMovedAndRemoved()
    {
        Row row = new Row("bbbb");
        Assert.True(Sel(":nth-child(1)", row[0]));
        Assert.True(Sel(":nth-last-child(1)", row[3]));

        // The last goes first.
        row.Parent.SetChildIndex(row[3], 0);
        Assert.True(Sel(":nth-child(1)", row[3]));
        Assert.True(Sel(":nth-child(2)", row[0]));
        Assert.True(Sel(":nth-last-child(1)", row[2]));

        // A plain node among them is not counted, and a label added after changes the count.
        Node plain = new Node();
        row.Parent.AddChildAt(plain, 1);
        UIWidget label = StyleFixtures.Widget("label");
        row.Parent.AddChild(label);
        Assert.True(Sel(":nth-child(2)", row[0]));
        Assert.True(Sel(":nth-last-child(1)", label));
        Assert.True(Sel("button + label", label));

        // Moved to another parent: numbered there, and gone from here.
        Row other = new Row("ll");
        other.Parent.AddChild(row[3]);
        Assert.True(Sel(":nth-child(3)", row[3]));
        Assert.True(Sel(":nth-child(1)", row[0]));
        Assert.True(Sel("label + button", row[3]));

        row.Parent.RemoveChild(label);
        Assert.True(Sel(":nth-last-child(1)", row[2]));
    }

    [Fact]
    public void APartsStateCountsAsAPseudoClassOfItsOwnBesideTheCompounds()
    {
        // :first-of-type and the part's own :hover both count; they shared bits before.
        Assert.Equal((2 * 1024) + 1 + 1, Spec("slider:first-of-type::thumb:hover"));
        Assert.Equal(1024 + 1 + 1, Spec("slider::thumb:hover"));
        Assert.Equal((2 * 1024) + 1 + 1, Spec("slider:hover::thumb:hover"));
    }

    /// An nth index past int32 is invalid, not wrapped: 4294967297 wrapped to 1 and matched the
    /// first child.
    [Fact]
    public void AnNthIndexPastInt32IsInvalid()
    {
        Row row = new Row("bl");
        Assert.False(Sel(":nth-child(4294967297)", row[0]));
        Assert.False(Sel(":nth-child(4294967297n+1)", row[0]));
    }

    /// Selector functions nested past the limit match nothing: each nested :not() is a recursive
    /// parse and match, and deep nesting ran the stack out.
    [Fact]
    public void FunctionsNestedPastTheLimitMatchNothing()
    {
        StringBuilder deep = new StringBuilder();
        for (int i = 0; i < 100000; i++)
        {
            deep.Append(":not(");
        }

        deep.Append("label");
        for (int i = 0; i < 100000; i++)
        {
            deep.Append(')');
        }

        Row row = new Row("bl");
        string selector = deep.ToString();
        Assert.False(Sel(selector, row[0]));
        Assert.False(Sel(selector, row[1]));

        // Shallow nesting still works.
        Assert.True(Sel(":not(:not(:not(label)))", row[0]));
        Assert.False(Sel(":not(:not(:not(label)))", row[1]));
    }

    [Fact]
    public void PseudoClassesTrackControlState()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget w = StyleFixtures.Widget("button");
        w.Size = new Float2(100.0f, 100.0f);

        // A click focuses what takes focus.
        w.TabFocusable = true;
        root.AddChild(w);
        EventDispatcher d = root.EventDispatcher;

        // Not hovered yet.
        Assert.False(Sel("button:hover", w));

        // Pseudo ignored.
        Assert.True(StyleFixtures.Selects("button:hover", w, false));

        // Hover w.
        _ = d.InjectMouseMove(new Float2(50.0f, 50.0f));
        Assert.True(Sel("button:hover", w));

        // Press and focus.
        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        Assert.True(Sel("button:active", w));
        Assert.True(Sel("button:focus", w));

        w.Enabled = false;
        Assert.True(Sel(":disabled", w));
        Assert.True(Sel("button:disabled", w));
    }

    [Fact]
    public void WhatChangesAStructuralOrStateMatchRestylesTheWidgetsItTouches()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget list = StyleFixtures.Widget("list");
        root.AddChild(list);
        UIWidget first = StyleFixtures.Widget("item");
        list.AddChild(first);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, "item:last-child { opacity: 0.5; } checkbox:checked { opacity: 0.25; }");

        styles.ApplyTree(root);
        Assert.True(NodeFixtures.Near(first.Alpha, 0.5f));

        // A new last child: the old one is no longer last.
        UIWidget second = StyleFixtures.Widget("item");
        list.AddChild(second);
        styles.ApplyTree(root);
        Assert.True(NodeFixtures.Near(second.Alpha, 0.5f));

        CheckBox area = new CheckBox();
        root.AddChild(area);
        styles.ApplyTree(root);
        Assert.True(NodeFixtures.Near(area.Alpha, 1.0f));
        area.Checked = true;
        styles.ApplyTree(root);
        Assert.True(NodeFixtures.Near(area.Alpha, 0.25f));
    }

    [Fact]
    public void AttributesReadTheIdClassesAndReflectedPropertiesByTheirCssNames()
    {
        CheckBox box = new CheckBox();
        TextField field = new TextField
        {
            Placeholder = "search the list",
            Id = "q",
        };

        field.AddClass("wide");
        field.AddClass("dark-mode");
        Assert.True(Sel("[placeholder]", field));
        Assert.False(Sel("[placeholder]", box));
        Assert.True(Sel("[placeholder=\"search the list\"]", field));
        Assert.True(Sel("[placeholder^=search]", field));
        Assert.True(Sel("[placeholder$='list']", field));
        Assert.True(Sel("[placeholder*=the]", field));
        Assert.True(Sel("[placeholder~=the]", field));
        Assert.False(Sel("[placeholder~=th]", field));

        // "wide dark-mode" is not dark or dark-something.
        Assert.False(Sel("[class|=dark]", field));
        Assert.True(Sel("[class~=wide]", field));
        Assert.True(Sel("[id=q]", field));
        Assert.True(Sel("checkbox[checked=false]", box));
        box.Checked = true;
        Assert.True(Sel("checkbox[checked=true]", box));

        // An attribute counts as a class.
        Assert.Equal(1024, Spec("[placeholder=\"a, b\"]"));
    }

    [Fact]
    public void TheWidgetsOwnStatesAndFocusWithinAndEnabled()
    {
        CheckBox box = new CheckBox();
        Assert.False(Sel(":checked", box));
        box.Checked = true;
        Assert.True(Sel("checkbox:checked", box));
        box.Indeterminate = true;
        Assert.True(Sel(":indeterminate", box));

        // A choice settles it.
        box.Toggle();
        Assert.False(Sel(":indeterminate", box));

        TextField field = new TextField();
        Assert.True(Sel(":read-write", field));
        UIWidget label = StyleFixtures.Widget("label");

        // What the user cannot edit.
        Assert.True(Sel("label:read-only", label));
        field.IsReadOnly = true;
        Assert.True(Sel("textfield:read-only", field));
        Assert.False(Sel(":placeholder-shown", field));
        field.Placeholder = "name";
        Assert.True(Sel(":placeholder-shown", field));
        field.Text = "Ada";
        Assert.False(Sel(":placeholder-shown", field));

        SceneRoot root = SceneFixtures.NewScene();
        UIWidget panel = StyleFixtures.Widget("panel");
        TextField input = new TextField();
        panel.AddChild(input);
        root.AddChild(panel);
        Assert.True(Sel(":enabled", panel));
        Assert.False(Sel("panel:focus-within", panel));
        input.RequestFocus();
        Assert.True(Sel("panel:focus-within", panel));
        Assert.True(Sel("textfield:focus-within", input));
        input.ReleaseFocus();
        Assert.False(Sel("panel:focus-within", panel));
    }
}
