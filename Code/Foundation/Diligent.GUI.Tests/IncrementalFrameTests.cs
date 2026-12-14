using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

// Incremental frames: a frame restyles only the widgets that changed and their subtrees, lays out
// only the containers that asked, once per frame, and an idle GUI needs no frame at all.

/// A node whose drawing marks another node (one drawn before it) dirty, once.
internal sealed class Toucher : Node
{
    public Node? Touches { get; set; }

    public bool Done { get; set; }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        if ((Touches != null) && !Done)
        {
            Done = true;
            Touches.Invalidate();
        }
    }
}

/// Incremental frames: what an unchanged, a hovered, a reclassed or an animating GUI redoes, and
/// what a deferred layout, a hidden subtree and an animation out of view ask for.
///
/// ALL SEVENTEEN CASES OF THE BEEF SUITE.
public class IncrementalFrameTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new widget tagged `tag`, 40 x 20.
    private static UIWidget Widget(string tag) => new UIWidget
    {
        Tag = tag,
        Size = new Float2(40.0f, 20.0f),
    };

    /// A new widget tagged `tag`, 40 x 20, the last child of `parent`.
    private static UIWidget AddWidget(Node parent, string tag)
    {
        UIWidget w = Widget(tag);
        parent.AddChild(w);
        return w;
    }

    /// `styles` styling by `css`.
    private static void UseSheet(StyleManager styles, string css)
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        styles.StyleSheet = sheet;
    }

    /// One host frame: styles, ticks, lays out and draws, as a sample does.
    private static void Frame(SceneRoot root, StyleManager styles)
    {
        styles.ApplyTree(root);
        root.Context.Update(SceneFixtures.Frame);
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        root.Draw(dc);
    }

    [Fact]
    public void AnUnchangedFrameRestylesNothingAndNeedsNoFrame()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget a = AddWidget(root, "panel");
        _ = AddWidget(a, "button");
        StyleManager styles = new StyleManager();
        UseSheet(styles, "panel { opacity: 0.8; } button { background-color: red; }");

        Frame(root, styles);
        Assert.True(styles.LastRestyleCount >= 2);
        Assert.False(root.NeedsFrame());

        Frame(root, styles);
        Assert.Equal(0u, styles.LastRestyleCount);
        Assert.Equal(0u, root.LastLayoutCount);
        Assert.False(root.NeedsFrame());
    }

    [Fact]
    public void AClassChangeRestylesOnlyThatWidgetsSubtree()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget left = AddWidget(root, "panel");
        UIWidget leftChild = AddWidget(left, "button");
        UIWidget right = AddWidget(root, "panel");
        UIWidget rightChild = AddWidget(right, "button");
        StyleManager styles = new StyleManager();
        UseSheet(styles, ".on button { opacity: 0.25; }");
        Frame(root, styles);

        left.AddClass("on");
        Frame(root, styles);

        // Left and its child; right's side untouched.
        Assert.Equal(2u, styles.LastRestyleCount);
        Assert.True(Near(leftChild.Alpha, 0.25f));
        Assert.True(Near(rightChild.Alpha, 1.0f));
    }

    [Fact]
    public void HoverRestylesTheHoveredWidgetAlone()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget a = AddWidget(root, "button");
        UIWidget b = AddWidget(root, "button");
        b.Position = new Float2(100.0f, 0.0f);
        StyleManager styles = new StyleManager();
        UseSheet(styles, "button:hover { opacity: 0.5; }");
        Frame(root, styles);

        EventDispatcher d = root.EventDispatcher;

        // Into the GUI, over nothing in it.
        _ = d.InjectMouseMove(new Float2(10.0f, 190.0f));
        Frame(root, styles);
        _ = d.InjectMouseMove(new Float2(10.0f, 10.0f));
        Assert.True(root.NeedsFrame());
        Frame(root, styles);
        Assert.Equal(1u, styles.LastRestyleCount);
        Assert.True(Near(a.Alpha, 0.5f));

        // Still over it: nothing to do.
        _ = d.InjectMouseMove(new Float2(12.0f, 12.0f));
        Assert.False(root.NeedsFrame());
    }

    [Fact]
    public void AChangedCustomPropertyRestylesTheChildrenThatReadIt()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget panel = AddWidget(root, "panel");
        panel.Size = new Float2(200.0f, 200.0f);
        UIWidget button = AddWidget(panel, "button");
        button.Position = new Float2(100.0f, 100.0f);
        StyleManager styles = new StyleManager();
        UseSheet(
            styles,
            "panel { --fade: 0.9; } panel.dim { --fade: 0.3; } button { opacity: var(--fade); }");

        Frame(root, styles);
        Assert.True(Near(button.Alpha, 0.9f));

        // Marks the panel's subtree.
        panel.AddClass("dim");
        Frame(root, styles);
        Assert.True(Near(button.Alpha, 0.3f));

        // A state change no rule reads through the panel restyles the panel alone.
        _ = root.EventDispatcher.InjectMouseMove(new Float2(10.0f, 10.0f));
        Frame(root, styles);
        Assert.Equal(1u, styles.LastRestyleCount);
        Assert.True(Near(button.Alpha, 0.3f));
    }

    /// The panel's hover alone changes under `css`: how many widgets the frame restyled.
    private static uint RestyledByPanelHover(string css)
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget panel = AddWidget(root, "panel");
        panel.Size = new Float2(100.0f, 100.0f);
        for (int i = 0; i < 4; i++)
        {
            UIWidget label = AddWidget(panel, "label");

            // Away from the pointer.
            label.Position = new Float2(0.0f, 200.0f + (i * 10.0f));
        }

        UIWidget after = AddWidget(root, "note");
        after.Position = new Float2(300.0f, 300.0f);
        StyleManager styles = new StyleManager();
        UseSheet(styles, css);

        // In the window, over nothing.
        _ = root.EventDispatcher.InjectMouseMove(new Float2(390.0f, 390.0f));
        Frame(root, styles);

        // The panel's hover alone changes.
        _ = root.EventDispatcher.InjectMouseMove(new Float2(10.0f, 10.0f));
        Frame(root, styles);
        return styles.LastRestyleCount;
    }

    [Fact]
    public void AStateRestylesTheSubtreeOrTheLaterSiblingsOnlyWhenARuleReadsItThereInACompoundTheWidgetCanMatch()
    {
        // The panel alone; and its four labels; and the note after it; read inside :is() too; a
        // subject's own state.
        Assert.Equal(1u, RestyledByPanelHover("panel:hover { opacity: 0.5; }"));
        Assert.Equal(5u, RestyledByPanelHover("panel:hover label { opacity: 0.5; }"));
        Assert.Equal(2u, RestyledByPanelHover("panel:hover + note { opacity: 0.5; }"));
        Assert.Equal(5u, RestyledByPanelHover(":is(panel:hover) > label { opacity: 0.5; }"));
        Assert.Equal(1u, RestyledByPanelHover("label:not(:hover) { opacity: 0.5; }"));

        // Read through an ancestor the panel cannot be: its subtree stays (a hover moves through
        // every ancestor of the pointer, so `button:hover > icon` once restyled whole pages at
        // every move): another tag, a class it lacks, an id it lacks, another state.
        Assert.Equal(1u, RestyledByPanelHover("button:hover > label { opacity: 0.5; }"));
        Assert.Equal(1u, RestyledByPanelHover("panel.open:hover label { opacity: 0.5; }"));
        Assert.Equal(1u, RestyledByPanelHover("#menu:hover label { opacity: 0.5; }"));
        Assert.Equal(1u, RestyledByPanelHover("panel:focus label { opacity: 0.5; }"));
    }

    /// The root is not a widget, so no selector matches it or walks through it. Its own hover or
    /// press (the pointer entering the window, any click, which is :active on every ancestor) must
    /// restyle nothing below it, even when a rule reads that state through an ancestor: it restyled
    /// every widget in the GUI, a tenth of a second in the editor at every click.
    [Fact]
    public void TheRootsOwnHoverAndPressRestyleNothingBelowItTheRootBeingNoWidgetARuleReads()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget panel = AddWidget(root, "panel");
        panel.Size = new Float2(100.0f, 100.0f);
        for (int i = 0; i < 4; i++)
        {
            UIWidget label = AddWidget(panel, "label");
            label.Position = new Float2(0.0f, 200.0f + (i * 10.0f));
        }

        StyleManager styles = new StyleManager();
        UseSheet(styles,
            "panel:hover label { opacity: 0.5; } panel:active label { opacity: 0.25; }");
        EventDispatcher events = root.EventDispatcher;

        // Outside the window.
        _ = events.InjectMouseMove(new Float2(500.0f, 500.0f));
        Frame(root, styles);

        // Into the window, over nothing: the root's hover.
        _ = events.InjectMouseMove(new Float2(390.0f, 390.0f));
        Frame(root, styles);
        Assert.True(styles.LastRestyleCount == 0,
            $"{styles.LastRestyleCount} restyled by the root's hover");

        // The root's :active.
        _ = events.InjectMouseDown(new Float2(390.0f, 390.0f), MouseButton.Left);
        Frame(root, styles);
        Assert.True(styles.LastRestyleCount == 0,
            $"{styles.LastRestyleCount} restyled by the root's press");
        _ = events.InjectMouseUp(new Float2(390.0f, 390.0f), MouseButton.Left);
        Frame(root, styles);
        Assert.Equal(0u, styles.LastRestyleCount);

        // The panel's own hover still reaches what reads it.
        _ = events.InjectMouseMove(new Float2(10.0f, 10.0f));
        Frame(root, styles);
        Assert.True(styles.LastRestyleCount == 5,
            $"{styles.LastRestyleCount} restyled by the panel's hover");
    }

    private struct JoinRun
    {
        public uint Restyled;
        public float OldLastLabel;
        public float NewLabel;
    }

    /// A list of an `other` row and three rows, then a fourth row joining, under `css`: how many
    /// widgets that frame restyled, and the old last label's and the new label's opacity.
    private static JoinRun RowJoins(string css)
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget list = AddWidget(root, "panel");
        List<UIWidget> labels = [];
        void AddRow(string tag)
        {
            UIWidget r = Widget(tag);
            for (int i = 0; i < ((tag == "row") ? 1 : 2); i++)
            {
                labels.Add(AddWidget(r, "label"));
            }

            list.AddChild(r);
        }

        AddRow("other");
        for (int i = 0; i < 3; i++)
        {
            AddRow("row");
        }

        StyleManager styles = new StyleManager();
        UseSheet(styles, css);
        Frame(root, styles);
        UIWidget oldLast = labels[labels.Count - 1];
        AddRow("row");
        Frame(root, styles);
        return new JoinRun
        {
            Restyled = styles.LastRestyleCount,
            OldLastLabel = oldLast.Alpha,
            NewLabel = labels[labels.Count - 1].Alpha,
        };
    }

    // A popup, tooltip or window joining the root rearranges its children. Restyling each child's
    // whole subtree for it restyled the whole page each time (a second in Debug); a child's subtree
    // restyles only when a rule reads siblings in a compound that child can match, with a step
    // below.
    [Fact]
    public void AChildJoiningRestylesItsSiblingsAndWhatTheyHoldOnlyWhenARuleReadsSiblingsThere()
    {
        // The list (its children changed), the new row, its label.
        Assert.Equal(3u, RowJoins("label { opacity: 0.9; }").Restyled);

        // And the four children before it themselves.
        Assert.Equal(7u, RowJoins("row:last-child { opacity: 0.5; }").Restyled);
        JoinRun through = RowJoins("row:last-child label { opacity: 0.5; }");

        // And the old rows' labels; not the other's two.
        Assert.Equal(10u, through.Restyled);
        Assert.True(Near(through.OldLastLabel, 1.0f));
        Assert.True(Near(through.NewLabel, 0.5f));
        Assert.Equal(10u, RowJoins("row + row label { opacity: 0.5; }").Restyled);

        // A compound any child matches.
        Assert.Equal(12u, RowJoins(":first-child label { opacity: 0.5; }").Restyled);
    }

    [Fact]
    public void ASheetChangeRestylesEverythingOnce()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget a = AddWidget(root, "button");
        StyleManager styles = new StyleManager();
        UseSheet(styles, "button { opacity: 1; }");
        Frame(root, styles);

        UseSheet(styles, "button { opacity: 0.6; }");
        Frame(root, styles);
        Assert.True(styles.LastRestyleCount >= 1);
        Assert.True(Near(a.Alpha, 0.6f));
        Frame(root, styles);
        Assert.Equal(0u, styles.LastRestyleCount);
    }

    [Fact]
    public void ARunningAnimationKeepsFramesComingUntilItEnds()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget a = AddWidget(root, "button");
        StyleManager styles = new StyleManager();
        UseSheet(
            styles,
            "button { opacity: 1; transition: opacity 0.1s linear; } button.off { opacity: 0; }");

        Frame(root, styles);
        Assert.False(root.NeedsFrame());

        a.AddClass("off");
        Frame(root, styles);

        // The transition runs.
        Assert.True(root.NeedsFrame());
        for (int i = 0; i < 20; i++)
        {
            Frame(root, styles);
        }

        Assert.True(Near(a.Alpha, 0.0f));
        Assert.False(root.NeedsFrame());
    }

    [Fact]
    public void SettingGeometryToWhatItIsChangesNothing()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget a = Widget("button");
        a.Position = new Float2(5.0f, 6.0f);
        root.AddChild(a);
        StyleManager styles = new StyleManager();
        UseSheet(styles, "button { opacity: 1; }");
        Frame(root, styles);
        Assert.False(root.NeedsFrame());

        a.Position = new Float2(5.0f, 6.0f);
        a.Size = new Float2(40.0f, 20.0f);
        a.Scale = new Float2(1.0f, 1.0f);
        a.Rotation = 0.0f;
        Assert.False(root.NeedsFrame());

        a.Position = new Float2(7.0f, 6.0f);
        Assert.True(root.NeedsFrame());
    }

    [Fact]
    public void ManyAddsToALayoutInASceneLayItOutOnceAtTheFrame()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Panel column = new Panel
        {
            Size = new Float2(100.0f, 400.0f),
        };

        root.AddChild(column);
        _ = root.UpdateLayout();

        List<UIWidget> rows = [];
        for (int i = 0; i < 10; ++i)
        {
            UIWidget row = Widget("row");
            column.AddChild(row);
            rows.Add(row);
        }

        // Deferred: not yet placed.
        Assert.True(Near(rows[9].Position.Y, 0.0f));
        Assert.True(root.NeedsFrame());

        _ = root.UpdateLayout();
        Assert.Equal(1u, root.LastLayoutCount);

        // Nine 20-high rows above.
        Assert.True(Near(rows[9].Position.Y, 180.0f));
        _ = root.UpdateLayout();
        Assert.Equal(0u, root.LastLayoutCount);
    }

    [Fact]
    public void ALayoutOutsideASceneLaysOutWhenAsked()
    {
        Panel column = new Panel
        {
            Size = new Float2(100.0f, 400.0f),
        };

        UIWidget a = Widget("row");
        UIWidget b = Widget("row");
        column.AddChild(a);
        column.AddChild(b);
        Assert.Equal(1u, column.UpdateLayout());
        Assert.True(Near(b.Position.Y, 20.0f));
    }

    [Fact]
    public void AChildResizedAfterALayoutLaysItsContainerOutAgainOnce()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Panel column = new Panel();
        column.EditLayoutStyle(s => s.AlignItems = Align.Start);
        column.Size = new Float2(200.0f, 400.0f);
        root.AddChild(column);

        // Unsized when the layout first meets them.
        UIWidget a = new UIWidget
        {
            Tag = "item",
        };

        UIWidget b = new UIWidget
        {
            Tag = "item",
        };

        column.AddChild(a);
        column.AddChild(b);
        _ = root.UpdateLayout();

        // Both empty, stacked at the top.
        Assert.True(Near(b.Position.Y, 0.0f));

        // The sheet sizes them afterwards (a frame's restyle): the flex takes the new basis.
        StyleManager styles = new StyleManager();
        UseSheet(styles, "item { width: 100px; height: 40px; }");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(Near(b.Position.Y, 40.0f));
        Assert.True(Near(b.Size.Y, 40.0f));

        // Its own writes asked for nothing more.
        _ = root.UpdateLayout();
        Assert.Equal(0u, root.LastLayoutCount);
    }

    [Fact]
    public void AChildDisplayedOrNotLaysItsContainerOutAgain()
    {
        // The showcase's panels: one shown in place of another after the first layout lands in the
        // slot the other had, not wherever it was left.
        SceneRoot root = SceneFixtures.NewScene();
        Panel column = new Panel
        {
            Size = new Float2(200.0f, 400.0f),
        };

        root.AddChild(column);
        _ = AddWidget(column, "title");
        UIWidget menu = AddWidget(column, "menu");
        UIWidget settings = AddWidget(column, "settings");
        settings.Displayed = false;
        _ = root.UpdateLayout();
        Assert.True(Near(menu.Position.Y, 20.0f));

        menu.Displayed = false;
        settings.Displayed = true;
        _ = root.UpdateLayout();
        Assert.True(root.LastLayoutCount >= 1);

        // Under the title, where the menu was.
        Assert.True(Near(settings.Position.Y, 20.0f));
        _ = root.UpdateLayout();
        Assert.Equal(0u, root.LastLayoutCount);
    }

    [Fact]
    public void AChangeUnderANodeThatWasHiddenThroughAFrameStillAsksForAFrame()
    {
        // A hidden node is not drawn, so it keeps its invalidation: a change under it later must
        // still reach the root (pooled item rows are hidden and shown again; their changes went
        // unseen).
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget row = AddWidget(root, "panel");
        Label label = new Label();
        row.AddChild(label);
        StyleManager styles = new StyleManager();
        UseSheet(styles, "panel { opacity: 1; }");
        row.Displayed = false;
        Frame(root, styles);
        Assert.False(root.NeedsFrame());
        row.Displayed = true;
        Frame(root, styles);
        Assert.False(root.NeedsFrame());
        row.Displayed = false;
        Frame(root, styles);
        label.Text = "changed while hidden";
        Frame(root, styles);
        row.Displayed = true;
        label.Text = "changed again, shown";
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(root.NeedsFrame());
    }

    [Fact]
    public void ANodeMarkedDuringTheFramesDrawingDoesNotStopLaterChangesUnderItAskingForAFrame()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UIWidget a = AddWidget(root, "panel");
        Label label = new Label();
        a.AddChild(label);
        Toucher toucher = new Toucher
        {
            Size = new Float2(10.0f, 10.0f),

            // Drawn after `a`, it marks `a` again.
            Touches = a,
        };

        root.AddChild(toucher);
        StyleManager styles = new StyleManager();
        UseSheet(styles, "panel { opacity: 1; }");

        // `a` is marked again after it was drawn.
        Frame(root, styles);

        // A host skips a frame the root does not need, so `a` stays marked; a change under it must
        // still reach the root.
        label.Text = "a change under it";
        styles.ApplyTree(root);

        // As a host does before it asks.
        _ = root.UpdateLayout();
        Assert.True(root.NeedsFrame());
    }

    [Fact]
    public void AnAnimationOnAPageOutOfViewAsksForNoFramesOneInViewDoesHidingAsksForOne()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        UIWidget page = AddWidget(root, "panel");
        ProgressBar bar = new ProgressBar
        {
            Size = new Float2(100.0f, 10.0f),

            // Sweeps on the GUI's clock.
            Indeterminate = true,
        };

        page.AddChild(bar);
        StyleManager styles = new StyleManager();
        UseSheet(styles, "panel { opacity: 1; }");
        Frame(root, styles);
        Frame(root, styles);
        _ = root.UpdateLayout();

        // Shown: its sweep moves.
        Assert.True(root.NeedsFrame());

        page.Displayed = false;
        _ = root.UpdateLayout();
        Frame(root, styles);
        Frame(root, styles);
        _ = root.UpdateLayout();

        // Out of view: nothing on screen moves.
        Assert.False(root.NeedsFrame());

        page.Displayed = true;
        _ = root.UpdateLayout();
        Frame(root, styles);
        _ = root.UpdateLayout();

        // Back in view, sweeping again.
        Assert.True(root.NeedsFrame());

        UIWidget still = AddWidget(root, "panel");
        bar.Indeterminate = false;
        Frame(root, styles);
        Frame(root, styles);
        _ = root.UpdateLayout();
        Assert.False(root.NeedsFrame());

        // What drew it must draw again.
        still.Visible = false;
        Assert.True(root.NeedsFrame());
    }

    [Fact]
    public void AListsInsertAboveAndAClicksSelectionEachAskForAFrame()
    {
        StringListModel model = new StringListModel();
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        for (int i = 0; i < 50; ++i)
        {
            model.AddItem($"row {i}");
        }

        ListView list = new ListView
        {
            Size = new Float2(200.0f, 100.0f),
            RowHeight = 20.0f,
        };

        root.AddChild(list);
        list.Model = model;
        StyleManager styles = new StyleManager();
        UseSheet(styles, "listview { opacity: 1; }");
        Frame(root, styles);
        list.ScrollTo(new Float2(0.0f, 400.0f), ScrollBehavior.Instant);
        Frame(root, styles);

        // Rows released and taken again.
        list.ScrollTo(new Float2(0.0f, 0.0f), ScrollBehavior.Instant);
        Frame(root, styles);
        Frame(root, styles);
        Assert.False(root.NeedsFrame());

        model.InsertItem(0, "inserted");
        root.Context.Update(SceneFixtures.Frame);
        _ = root.UpdateLayout();
        Assert.True(root.NeedsFrame());
        Frame(root, styles);
        Frame(root, styles);
        Assert.False(root.NeedsFrame());

        SceneFixtures.Click(root.EventDispatcher, new Float2(50.0f, 30.0f));
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(root.NeedsFrame());
    }
}
