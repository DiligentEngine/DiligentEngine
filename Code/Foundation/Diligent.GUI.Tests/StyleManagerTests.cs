using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

// StyleManager tests: a StyleSheet applied live to a widget tree, including the end-to-end showcase
// where hovering re-resolves :hover rules and drives a CSS transition through the ActionManager.

/// The style manager: a sheet live on a tree, its origins, what a rule gives back, code over the
/// sheet, forced states, where a value came from, and what a change restyles.
///
/// ALL TWENTY FOUR CASES OF THE BEEF SUITE. The twenty fourth put a new widget at a freed one's
/// ADDRESS, which cannot happen here (the entries are keyed by the node itself), so it asks the
/// sentence that half was guarding: a widget styled after another has ended starts from its own
/// style.
public class StyleManagerTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new widget tagged `tag` at `pos`, `size`.
    private static UIWidget NewTagged(string tag, Float2 pos, Float2 size) => new UIWidget
    {
        Tag = tag,
        Position = pos,
        Size = size,
    };

    /// A new widget tagged `tag` (of the class `cls` when one is given), the last child of
    /// `parent`.
    private static UIWidget Tagged(Node parent, string tag, string cls = "")
    {
        UIWidget w = new UIWidget
        {
            Tag = tag,
        };

        if (cls.Length != 0)
        {
            w.AddClass(cls);
        }

        parent.AddChild(w);
        return w;
    }

    /// A sheet parsed from `css` (named `name` when given).
    private static StyleSheet Sheet(string css, string name = "")
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, name, sheet);
        return sheet;
    }

    [Fact]
    public void AppliesASheetAcrossTheTree()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget btn = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(btn);

        StyleManager mgr = new StyleManager(
            Sheet("button { opacity: 0.5; background-color: red; }"));

        mgr.ApplyTree(root);

        Assert.True(Near(btn.Alpha, 0.5f));
        Assert.True(Near(btn.Box.BackgroundColor.R, 1.0f));
    }

    [Fact]
    public void HoverReResolveDrivesALiveTransition()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget btn = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(btn);
        EventDispatcher d = root.EventDispatcher;

        // transition on the base rule (applies both directions); :hover changes opacity.
        StyleManager mgr = new StyleManager(Sheet(
            "button { opacity: 1; transition: opacity 0.5s linear; }"
            + " button:hover { opacity: 0.4; }"));

        // First apply (snap).
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 1.0f));

        // Hover the button.
        _ = d.InjectMouseMove(new Float2(50.0f, 50.0f));
        Assert.True(btn.Hovered);

        // Re-resolve: :hover now matches, so the transition animates.
        mgr.ApplyTree(root);
        Assert.Equal(1, root.ActionManager!.Count);

        // Starts where it was.
        Assert.True(Near(btn.Alpha, 1.0f));

        root.Context.Update(SceneFixtures.Seconds(0.25));

        // 1 + (0.4-1)*0.5.
        Assert.True(Near(btn.Alpha, 0.7f));
        root.Context.Update(SceneFixtures.Seconds(0.25));

        // Arrived at the :hover value.
        Assert.True(Near(btn.Alpha, 0.4f));
    }

    [Fact]
    public void MediaContextGatesWhatApplies()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget btn = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(btn);

        StyleManager mgr = new StyleManager(Sheet(
            "button { opacity: 1; } @media (min-width: 600px) { button { opacity: 0.2; } }"));

        // Narrow.
        mgr.MediaContext = new MediaContext(400.0f, 0.0f, 96.0f);
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 1.0f));

        // Forget cached styles so the re-apply is a fresh snap.
        mgr.Clear();

        // Wide.
        mgr.MediaContext = new MediaContext(800.0f, 0.0f, 96.0f);
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 0.2f));
    }

    [Fact]
    public void SettingTheStyleSheetSwapsStylesHotReload()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget btn = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(btn);

        StyleManager mgr = new StyleManager(Sheet("button { opacity: 1; }"));
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 1.0f));

        mgr.StyleSheet = Sheet("button { opacity: 0.3; }");
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 0.3f));
    }

    // ===================== Origins =====================

    [Fact]
    public void TheGuisSheetOutranksTheUserAgentsAtAnySpecificity()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget button = Tagged(root, "button");
        button.Id = "ok";
        StyleManager styles = new StyleManager
        {
            UserAgentSheet = Sheet("#ok { opacity: 0.2; } button { padding: 9px; }"),
            StyleSheet = Sheet("* { opacity: 0.7; }"),
        };

        styles.ApplyTree(root);

        // A universal rule over an id one, and what the GUI's sheet does not say.
        Assert.True(Near(button.Alpha, 0.7f));
        Assert.True(Near(button.Padding.Left, 9.0f));
    }

    [Fact]
    public void ASubtreesSheetAppliesInsideItAloneOverTheGuisAnInnerOneOverAnOuter()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget page = Tagged(root, "panel", "page");
        UIWidget inside = Tagged(page, "label", "note");
        UIWidget inner = Tagged(page, "panel", "card");
        UIWidget deep = Tagged(inner, "label", "note");
        UIWidget outside = Tagged(root, "label", "note");
        StyleManager styles = new StyleManager
        {
            StyleSheet = Sheet("label.note { opacity: 0.9; }"),
        };

        Assert.True(styles.SetSubtreeSheet(page, Sheet(
            ".note { opacity: 0.5; } @keyframes fade { from { opacity: 0; } to { opacity: 1; } }")));

        Assert.True(styles.SetSubtreeSheet(inner, Sheet("* { opacity: 0.3; }")));
        styles.ApplyTree(root);

        // The page's, though less specific; then the inner card's; outside the page, the GUI's
        // alone.
        Assert.True(Near(inside.Alpha, 0.5f));
        Assert.True(Near(deep.Alpha, 0.3f));
        Assert.True(Near(outside.Alpha, 0.9f));

        styles.RemoveSubtreeSheet(inner);
        styles.ApplyTree(root);
        Assert.True(Near(deep.Alpha, 0.5f));

        // A node in no GUI cannot hold a subtree sheet.
        UIWidget loose = new UIWidget();
        Assert.False(styles.SetSubtreeSheet(loose, new StyleSheet()));
    }

    // ===================== Computed style =====================

    [Fact]
    public void ARuleThatStopsMatchingGivesBackEverythingItSet()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget w = Tagged(root, "box");
        StyleManager styles = new StyleManager(Sheet(
            "box.on { opacity: 0.5; padding: 7px; width: 120px; margin-left: 4px; display: grid;"
            + " overflow: hidden; visibility: hidden; enabled: false; flex-grow: 2; }"));

        styles.ApplyTree(root);
        Thickness padding = w.Padding;
        LayoutStyle layout = new LayoutStyle();
        layout.Set(w.LayoutStyle);

        w.AddClass("on");
        styles.ApplyTree(root);
        Assert.True(Near(w.Alpha, 0.5f));
        Assert.True(Near(w.Padding.Top, 7.0f));
        Assert.Equal(LayoutLength.Px(120.0f), w.LayoutStyle.Width);
        Assert.Equal(Display.Grid, w.LayoutStyle.Kind);
        Assert.True(w.ClipsChildren);
        Assert.False(w.Visible);
        Assert.False(w.Enabled);

        w.RemoveClass("on");
        styles.ApplyTree(root);
        Assert.True(Near(w.Alpha, 1.0f));
        Assert.Equal(padding, w.Padding);
        Assert.False(LayoutStyle.ChangedSlots(w.LayoutStyle, layout).Any);
        Assert.False(w.ClipsChildren);
        Assert.True(w.Visible);
        Assert.True(w.Enabled);
    }

    [Fact]
    public void WhatCodeSetsIsCodesOverTheSheetBeforeOrAfterARestyle()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget early = Tagged(root, "box");
        UIWidget late = Tagged(root, "box");

        // Before any sheet.
        early.Alpha = 0.3f;
        StyleManager styles = new StyleManager(Sheet("box { opacity: 0.8; width: 50px; }"));
        styles.ApplyTree(root);
        Assert.True(Near(early.Alpha, 0.3f));
        Assert.True(Near(late.Alpha, 0.8f));

        // After the sheet styled it.
        late.Alpha = 0.6f;
        late.EditLayoutStyle(s => s.Width = LayoutLength.Px(70.0f));
        late.MarkStyleDirty(false);
        styles.ApplyTree(root);
        Assert.True(Near(late.Alpha, 0.6f));
        Assert.Equal(LayoutLength.Px(70.0f), late.LayoutStyle.Width);
        Assert.True(late.IsStylePinned(StyleSlot.SlotWidth));

        // Only what code changed.
        Assert.False(late.IsStylePinned(StyleSlot.SlotHeight));

        // Given back, the sheet's value returns.
        late.UnpinStyle(
            StyleSlots.SlotBit(StyleSlot.SlotOpacity) | StyleSlots.SlotBit(StyleSlot.SlotWidth));

        styles.ApplyTree(root);
        Assert.True(Near(late.Alpha, 0.8f));
        Assert.Equal(LayoutLength.Px(50.0f), late.LayoutStyle.Width);
    }

    [Fact]
    public void AHoverRuleEndsAndWhatItSetReturns()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget w = Tagged(root, "button");
        w.Size = new Float2(100.0f, 40.0f);
        StyleManager styles = new StyleManager(
            Sheet("button:hover { opacity: 0.7; padding-left: 12px; }"));

        styles.ApplyTree(root);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseMove(new Float2(50.0f, 20.0f));
        styles.ApplyTree(root);
        Assert.True(Near(w.Alpha, 0.7f));
        Assert.True(Near(w.Padding.Left, 12.0f));
        _ = d.InjectMouseMove(new Float2(150.0f, 150.0f));
        styles.ApplyTree(root);
        Assert.True(Near(w.Alpha, 1.0f));
        Assert.True(Near(w.Padding.Left, 0.0f));
    }

    [Fact]
    public void ARestyleThatStartsBelowTheTreesTopStillSeesTheAncestorsAboveIt()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget page = NewTagged("panel", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        page.AddClass("page");
        root.AddChild(page);
        UIWidget section = NewTagged("panel", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        page.AddChild(section);
        UIWidget cell = NewTagged("cell", new Float2(0.0f, 0.0f), new Float2(10.0f, 10.0f));
        section.AddChild(cell);

        StyleManager mgr = new StyleManager(
            Sheet(".page cell { opacity: 0.5; } .other cell { opacity: 0.25; }"));

        // .page is above where the walk starts.
        mgr.ApplyTree(section);
        Assert.True(Near(cell.Alpha, 0.5f));
    }

    [Fact]
    public void AForcedStateReadsAsSetRestylingTheNodeAndItsSubtreeWhenARuleReadsItThroughAnAncestor()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget btn = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        root.AddChild(btn);
        UIWidget label = NewTagged("label", new Float2(0.0f, 0.0f), new Float2(50.0f, 20.0f));
        btn.AddChild(label);
        StyleManager mgr = new StyleManager(Sheet(
            "button { opacity: 1; } button:hover { opacity: 0.5; }"
            + " button:disabled { opacity: 0.25; }"
            + "button:enabled label { opacity: 0.9; } button:hover label { opacity: 0.75; }"));

        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 1.0f));
        Assert.True(Near(label.Alpha, 0.9f));

        btn.ForcedStyleStates = Node.StateHover;
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 0.5f));

        // Read through its ancestor; only the style pass sees it.
        Assert.True(Near(label.Alpha, 0.75f));
        Assert.False(btn.Hovered);

        // Forced disabled is not enabled.
        btn.ForcedStyleStates = Node.StateDisabled;
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 0.25f));

        // Neither label rule matches now.
        Assert.True(Near(label.Alpha, 1.0f));
        Assert.True(btn.Enabled);

        btn.ForcedStyleStates = 0;
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 1.0f));
        Assert.True(Near(label.Alpha, 0.9f));
    }

    [Fact]
    public void ANodeSaysWhereEachPropertysValueCameFromARuleItsInlineStyleCodeAnAncestorOrItself()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget panel = NewTagged("panel", new Float2(0.0f, 0.0f), new Float2(200.0f, 200.0f));
        root.AddChild(panel);
        UIWidget btn = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(100.0f, 40.0f));
        btn.Id = "ok";
        btn.AddClass("primary");
        panel.AddChild(btn);
        StyleManager mgr = new StyleManager(Sheet(
            "panel { color: #ff0000; }\n"
            + "button { opacity: 0.8; padding: 4px; }\n"
            + ".primary { opacity: 0.6 !important; }\n"
            + "#ok { opacity: 0.3; margin: 2px; height: 30px; }\n",
            "app.css"));

        // Markup's attribute.
        btn.SetInlineStyle("margin-left", "9px");

        // Code: the padding is its own now.
        btn.Padding = new Thickness(1.0f);
        mgr.ApplyTree(root);

        StyleExplanation opacity = new StyleExplanation();
        mgr.ExplainProperty(btn, "opacity", opacity);
        Assert.Equal(StyleOrigin.Sheet, opacity.Origin);
        Assert.Equal("0.6", opacity.Value);

        // The winner first, then by precedence.
        Assert.Equal(3, opacity.Declarations.Count);
        Assert.Equal(".primary", opacity.Declarations[0].Selector);
        Assert.Equal(3u, opacity.Declarations[0].Line);
        Assert.True(opacity.Declarations[0].Important);
        Assert.Equal("app.css", opacity.Declarations[0].Sheet);
        Assert.Equal("#ok", opacity.Declarations[1].Selector);
        Assert.Equal("button", opacity.Declarations[2].Selector);
        Assert.Equal(2u, opacity.Declarations[2].Line);

        StyleExplanation marginLeft = new StyleExplanation();
        mgr.ExplainProperty(btn, "margin-left", marginLeft);

        // Over the sheet's shorthand.
        Assert.Equal(StyleOrigin.Inline, marginLeft.Origin);
        Assert.Equal(2, marginLeft.Declarations.Count);
        Assert.True(marginLeft.Declarations[0].Inline);

        // Its margin's longhand.
        Assert.Equal("#ok", marginLeft.Declarations[1].Selector);
        Assert.Equal("2px", marginLeft.Declarations[1].Value);

        StyleExplanation paddingTop = new StyleExplanation();
        mgr.ExplainProperty(btn, "padding-top", paddingTop);

        // The sheet's padding is overridden.
        Assert.Equal(StyleOrigin.Code, paddingTop.Origin);
        Assert.Single(paddingTop.Declarations);
        Assert.Equal("button", paddingTop.Declarations[0].Selector);

        StyleExplanation color = new StyleExplanation();
        mgr.ExplainProperty(btn, "color", color);
        Assert.Equal(StyleOrigin.Inherited, color.Origin);
        Assert.Same(panel, color.InheritedFrom);
        Assert.Empty(color.Declarations);

        StyleExplanation zIndex = new StyleExplanation();
        mgr.ExplainProperty(btn, "z-index", zIndex);
        Assert.Equal(StyleOrigin.Own, zIndex.Origin);

        // The whole list holds each of them once.
        List<StyleExplanation> all = [];
        mgr.ExplainStyle(btn, all);
        int found = 0;
        foreach (StyleExplanation e in all)
        {
            found += ((e.Property == "opacity") || (e.Property == "color")
                || (e.Property == "padding-top") || (e.Property == "height")) ? 1 : 0;
        }

        Assert.Equal(4, found);
    }

    /// A root 200 by 400 holding a column of twenty rows.
    private static (SceneRoot Root, UIWidget Column) BuildColumn()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 400.0f);
        UIWidget column = NewTagged("column", new Float2(0.0f, 0.0f), new Float2(200.0f, 400.0f));
        root.AddChild(column);
        for (int i = 0; i < 20; i++)
        {
            UIWidget row = NewTagged("row", new Float2(0.0f, 0.0f), new Float2(200.0f, 10.0f));
            column.AddChild(row);
        }

        return (root, column);
    }

    [Fact]
    public void AChildAddedRestylesItsSiblingsOnlyWhenARuleReadsSiblings()
    {
        {
            // No rule reads siblings: the new row and its column restyle, the other twenty do not.
            (SceneRoot root, UIWidget column) = BuildColumn();
            StyleManager mgr = new StyleManager(Sheet("row { opacity: 0.5; }"));
            mgr.ApplyTree(root);
            UIWidget row = NewTagged("row", new Float2(0.0f, 0.0f), new Float2(200.0f, 10.0f));
            column.AddChild(row);
            mgr.ApplyTree(root);
            Assert.Equal(2u, mgr.LastRestyleCount);
        }

        {
            // :nth-child reads them: taking the first row away flips every other row's match.
            (SceneRoot root, UIWidget column) = BuildColumn();
            StyleManager mgr = new StyleManager(
                Sheet("row { opacity: 1; } row:nth-child(odd) { opacity: 0.5; }"));

            mgr.ApplyTree(root);
            Node second = column.GetChildAt(1)!;
            Assert.True(Near(second.Alpha, 1.0f));
            column.RemoveChild(column.GetChildAt(0)!);
            mgr.ApplyTree(root);
            Assert.True(mgr.LastRestyleCount >= 19);

            // First now: odd.
            Assert.True(Near(second.Alpha, 0.5f));
        }
    }

    [Fact]
    public void ADeclarationEditedInItsRuleRestylesEveryNodeTheRuleMatches()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget a = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(50.0f, 20.0f));
        UIWidget b = NewTagged("button", new Float2(0.0f, 30.0f), new Float2(50.0f, 20.0f));
        root.AddChild(a);
        root.AddChild(b);
        StyleManager mgr = new StyleManager(
            Sheet("button { opacity: 0.8; padding: 4px; }", "app.css"));

        mgr.ApplyTree(root);
        StyleExplanation opacity = new StyleExplanation();
        mgr.ExplainProperty(a, "opacity", opacity);
        Assert.Single(opacity.Declarations);
        Assert.NotNull(opacity.Declarations[0].Rule);
        Assert.True(mgr.EditDeclaration(opacity.Declarations[0].Rule!, "opacity", "0.4"));

        // A longhand of the rule's shorthand: that side alone.
        Assert.True(mgr.EditDeclaration(opacity.Declarations[0].Rule!, "padding-left", "9px"));
        mgr.ApplyTree(root);
        Assert.True(Near(a.Alpha, 0.4f));

        // The rule's every node.
        Assert.True(Near(b.Alpha, 0.4f));
        Assert.True(Near(a.Padding.Left, 9.0f));
        Assert.True(Near(a.Padding.Top, 4.0f));
        StyleRule stranger = new StyleRule("button");
        Assert.False(mgr.EditDeclaration(stranger, "opacity", "1"));
    }

    [Fact]
    public void AWidgetsOwnDefaultsAreWhatARuleGivesBackTo()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);

        // 6 by 3 padding of its own.
        Tooltip tip = new Tooltip();
        root.AddChild(tip);
        Thickness own = tip.Padding;
        StyleManager styles = new StyleManager(Sheet("tooltip.big { padding: 20px; }"));
        styles.ApplyTree(root);

        // No rule: its own, not CSS's initial 0.
        Assert.Equal(own, tip.Padding);
        tip.AddClass("big");
        styles.ApplyTree(root);
        Assert.True(Near(tip.Padding.Left, 20.0f));
        tip.RemoveClass("big");
        styles.ApplyTree(root);
        Assert.Equal(own, tip.Padding);
    }

    [Fact]
    public void APartTakesABoxBackgroundBorderRadiiShadowAndOpacity()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Slider slider = new Slider
        {
            Size = new Float2(160.0f, 24.0f),
        };

        root.AddChild(slider);
        StyleManager styles = new StyleManager(Sheet(
            "slider::thumb { background-color: #ff0000; border: 2px solid #0000ff;"
            + " border-radius: 3px; box-shadow: 0 2px 4px #00ff00; opacity: 0.5; }"));

        styles.ApplyTree(root);
        PartStyle thumb = slider.GetPartStyle("thumb");
        Assert.True(thumb.HasBackground);
        Assert.True(thumb.HasBorderWidth);
        Assert.True(thumb.HasRadii);
        Assert.True(thumb.HasShadows);
        Assert.True(Near(thumb.Opacity, 0.5f));
        Assert.True(Near(thumb.Box.Radii.TopLeft, 3.0f));

        // The track keeps its own.
        Assert.False(slider.GetPartStyle("track").HasBackground);
    }

    /// A game's groove thicker than the 4 px line, its thumb smaller than the slider is tall.
    [Fact]
    public void ASlidersTrackTakesTheSheetsHeightAndItsThumbTheSheetsWidth()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Slider slider = new Slider
        {
            Size = new Float2(160.0f, 24.0f),
        };

        root.AddChild(slider);
        StyleManager styles = new StyleManager(Sheet(
            "slider::track { height: 10px; } slider::thumb { width: 16px; }"
            + " slider::fill { height: auto; }"));

        styles.ApplyTree(root);
        PartStyle track = slider.GetPartStyle("track");
        Assert.True(track.HasHeight);
        Assert.True(Near(track.Height, 10.0f));
        Assert.False(track.HasWidth);
        Assert.True(Near(slider.GetPartStyle("thumb").Width, 16.0f));

        // auto is no size.
        Assert.False(slider.GetPartStyle("fill").HasHeight);

        VGContext canvas = new VGContext();
        canvas.SetAnalyticBoxes(true);
        DrawContext dc = new DrawContext(canvas);
        slider.Draw(dc);
        List<VGBoxVertex> boxes = canvas.GetBatch().BoxVertices;
        Assert.True(boxes.Count >= 12);

        // The track, 10 px thick; the thumb, 16 px across.
        Assert.True(Near(boxes[0].HalfSize.Y, 5.0f));
        Assert.True(Near(boxes[boxes.Count - 1].HalfSize.X, 8.0f));
    }

    [Fact]
    public void EmMeasuresByTheElementsOwnFontSizeWhichTakesEmAndPercentagesOfItsParents()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Panel big = new Panel();
        big.AddClass("big");
        root.AddChild(big);
        Panel pct = new Panel();
        pct.AddClass("pct");
        root.AddChild(pct);
        StyleManager styles = new StyleManager(Sheet(
            ".big { font-size: 2em; padding-left: 1em; }"
            + " .pct { font-size: 150%; padding-left: 1em; }"));

        styles.ApplyTree(root);

        // 2em of the root's 16, then 1em of that.
        Assert.True(Near(big.Padding.Left, 32.0f));
        Assert.True(Near(pct.Padding.Left, 24.0f));
    }

    [Fact]
    public void ANumberPropertyTakesAPercentageAsAFractionAndRefusesAUnit()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Panel half = new Panel();
        half.AddClass("half");
        root.AddChild(half);
        Panel junk = new Panel();
        junk.AddClass("junk");
        root.AddChild(junk);
        StyleManager styles = new StyleManager(
            Sheet(".half { opacity: 50%; } .junk { opacity: 0.3px; }"));

        styles.ApplyTree(root);

        // Not 50; and not a number, so its own value.
        Assert.True(Near(half.Alpha, 0.5f));
        Assert.True(Near(junk.Alpha, 1.0f));
    }

    [Fact]
    public void APartsBorderColorAloneRecoloursItsOwnOutline()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        CheckBox area = new CheckBox
        {
            Size = new Float2(20.0f, 20.0f),
        };

        root.AddChild(area);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "checkbox::box { border-color: #ff00ff; }");
        styles.ApplyTree(root);
        PartStyle part = area.GetPartStyle("box");
        Assert.True(part.HasBorderColor);
        Assert.False(part.HasBorderWidth);
        Assert.False(part.HasBackground);
        NodeBox drawn = new NodeBox();
        _ = NodeBox.OutlinedBox(Color.White, 2.0f, drawn);
        part.Over(drawn);

        // Its own width, the sheet's colour, and no fill.
        Assert.True(Near(drawn.BorderWidths.Top, 2.0f));
        Assert.True(Near(drawn.BorderColors.Top.G, 0.0f));
        Assert.True(Near(drawn.BackgroundColor.A, 0.0f));
    }

    [Fact]
    public void AReflectedPropertyTheSheetSetReturnsToItsOwnValueUnlessCodeTookIt()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        TextField field = new TextField
        {
            Placeholder = "own",
        };

        root.AddChild(field);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "textfield.hint { placeholder: from the sheet; }");
        styles.ApplyTree(root);
        field.AddClass("hint");
        styles.ApplyTree(root);
        Assert.Equal("from the sheet", field.Placeholder);
        field.RemoveClass("hint");
        styles.ApplyTree(root);
        Assert.Equal("own", field.Placeholder);

        field.AddClass("hint");
        styles.ApplyTree(root);

        // Code takes it.
        field.Placeholder = "code's";
        field.RemoveClass("hint");
        styles.ApplyTree(root);
        Assert.Equal("code's", field.Placeholder);
        field.AddClass("hint");
        styles.ApplyTree(root);
        Assert.Equal("code's", field.Placeholder);
    }

    [Fact]
    public void MarkupsInlinePropertiesOutrankEverySheetsNormalOnesNotImportant()
    {
        Node? markup = MarkupFixtures.Load(
            "<Panel><Label class=\"chip\" opacity=\"0.4\"/>"
            + "<Label class=\"hard\" opacity=\"0.4\"/></Panel>");

        Assert.NotNull(markup);
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        root.AddChild(markup);
        UIWidget chip = (UIWidget)markup.GetChildAt(0)!;
        UIWidget hard = (UIWidget)markup.GetChildAt(1)!;
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, ".chip { opacity: 0.9; } .hard { opacity: 0.8 !important; }");

        styles.ApplyTree(root);
        Assert.True(Near(chip.Alpha, 0.4f));
        Assert.True(Near(hard.Alpha, 0.8f));

        // A script or code may set inline style too.
        chip.SetInlineStyle("opacity", "0.6");
        styles.ApplyTree(root);
        Assert.True(Near(chip.Alpha, 0.6f));
    }

    [Fact]
    public void AMarkupPropertyARestyleMeetsAgainIsNotWrittenAgainTheTreeSettles()
    {
        Node? markup = MarkupFixtures.Load("<Panel><ListBox items=\"One|Two|Three\"/></Panel>");
        Assert.NotNull(markup);
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        root.AddChild(markup);
        ListBox? list = markup.GetChildAt(0) as ListBox;
        Assert.NotNull(list);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "listbox { opacity: 1; }");
        styles.ApplyTree(root);
        Assert.Equal(3, list.ItemCount);
        Node? firstRow = list.GetChildAt(0);
        styles.ApplyTree(root);
        styles.ApplyTree(root);

        // A list rebuilding its rows restyled itself every frame.
        Assert.Equal(0u, styles.LastRestyleCount);

        // Its rows were not made again.
        Assert.Same(firstRow, list.GetChildAt(0));
    }
    [Fact]
    public void AWidgetStyledAfterADisposedOneTakesNoneOfItsEntries()
    {
        // WHAT THE BEEF CHECKED WAS AN ADDRESS REUSED: it styled a widget outside any GUI, freed
        // it, allocated until something landed at the same address, and required the new widget's
        // first style to be its own rather than a transition from the old one's. The port keys its
        // entries by the node itself, so a live node can never be the same key as one that has
        // gone and that premise cannot arise. What it can still check is the sentence the case was
        // about: a widget styled after another has ended starts from its own style, and the
        // manager is not holding the one that ended.
        StyleManager mgr = new StyleManager(Sheet(
            "button { transition: opacity 10s; } .a { opacity: 0.2; } .b { opacity: 0.9; }"));

        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget old = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(10.0f, 10.0f));
        old.AddClass("a");

        // In no GUI, as the Beef styled it.
        mgr.ApplyTree(old);
        Assert.Equal(1, mgr.CachedWidgetCount);
        old.Dispose();

        UIWidget fresh = NewTagged("button", new Float2(0.0f, 0.0f), new Float2(10.0f, 10.0f));
        fresh.AddClass("b");
        root.AddChild(fresh);
        mgr.ApplyTree(root);

        // Its first style, not a transition from the one that ended.
        Assert.True(Near(fresh.Alpha, 0.9f));
    }
}
