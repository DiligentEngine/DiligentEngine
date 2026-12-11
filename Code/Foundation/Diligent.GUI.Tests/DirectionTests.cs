using Diligent.Core;
using Diligent.Fonts;
using Xunit;

namespace Diligent.GUI.Tests;

/// Direction: right to left mirrors flex rows, a column's cross start, grid columns and a stack's
/// start, margins staying on the sides their style names; dock stays physical, its start and end
/// sides following the direction; mirror-on-rtl flips a node's drawing; a right-to-left scroller
/// runs from its right; a node runs as the first ancestor that says, else as the GUI's language is
/// written; a tab strip, a menu bar and a submenu take Left and Right along the way they run.
///
/// ALL FIFTEEN CASES OF THE BEEF SUITE.
public class DirectionTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A panel styled by `style`, the last child of `parent`, which holds it.
    private static Panel PanelBox(Node parent, System.Action<LayoutStyle> style)
    {
        Panel panel = new Panel();
        panel.EditLayoutStyle(style);
        parent.AddChild(panel);
        return panel;
    }

    [Fact]
    public void ARightToLeftRowRunsFromTheRightItsMarginsOnTheSidesTheyName()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.ColumnGap = 5.0f;
        });

        Node a = NodeFixtures.Fixed(row, 20.0f, 10.0f);
        Node b = NodeFixtures.Fixed(row, 20.0f, 10.0f);

        // left, top, right, bottom.
        b.Margin = new Thickness(0.0f, 0.0f, 8.0f, 0.0f);
        _ = bed.Layout();
        Assert.True(Near(a.Position.X, 0.0f));
        Assert.True(Near(b.Position.X, 25.0f));
        row.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        _ = bed.Layout();
        Assert.True(Near(a.Position.X, 80.0f));

        // Its right margin between it and a.
        Assert.True(Near(b.Position.X, 80.0f - 5.0f - 8.0f - 20.0f));
        row.SetLayoutDirection(Node.LayoutDirection.Inherit);
        _ = bed.Layout();
        Assert.True(Near(a.Position.X, 0.0f));
    }

    [Fact]
    public void AColumnsCrossStartGridColumnsAndAStacksStartMirrorDockDoesNot()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        Node page = NodeFixtures.Box(bed.Root);
        page.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Node column = NodeFixtures.Box(page, s => s.AlignItems = Align.Start);
        Node inColumn = NodeFixtures.Fixed(column, 30.0f, 10.0f);
        Node grid = NodeFixtures.Box(page, s =>
        {
            s.Kind = Display.Grid;
            s.Columns.Add(GridTrack.Fixed(40.0f));
            s.Columns.Add(GridTrack.Fixed(40.0f));
        });

        Node first = NodeFixtures.Fixed(grid, 40.0f, 10.0f);
        Node second = NodeFixtures.Fixed(grid, 40.0f, 10.0f);
        Node stack = NodeFixtures.Box(page, s =>
        {
            s.Kind = Display.Stack;
            s.JustifyItems = Align.Start;
        });

        Node inStack = NodeFixtures.Fixed(stack, 10.0f, 10.0f);
        Node dock = NodeFixtures.Box(page, s =>
        {
            s.Kind = Display.Dock;
            s.Height = LayoutLength.Px(20.0f);
        });

        Node docked = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Left;
            s.Width = LayoutLength.Px(15.0f);
        });

        _ = bed.Layout();
        Assert.True(Near(inColumn.Position.X, 70.0f));
        Assert.True(Near(first.Position.X, 60.0f));
        Assert.True(Near(second.Position.X, 20.0f));
        Assert.True(Near(inStack.Position.X, 90.0f));

        // Left is left.
        Assert.True(Near(docked.Position.X, 0.0f));
    }

    [Fact]
    public void DocksStartAndEndAreLeftAndRightSwappedInRightToLeft()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        Node dock = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Dock;
            s.Height = LayoutLength.Px(20.0f);
        });

        Node start = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Start;
            s.Width = LayoutLength.Px(15.0f);
        });

        Node end = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.End;
            s.Width = LayoutLength.Px(10.0f);
        });

        _ = bed.Layout();
        Assert.True(Near(start.Position.X, 0.0f));
        Assert.True(Near(end.Position.X, 90.0f));
        dock.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        _ = bed.Layout();
        Assert.True(Near(start.Position.X, 85.0f));
        Assert.True(Near(end.Position.X, 0.0f));
    }

    [Fact]
    public void MirrorOnRtlFlipsANodesDrawingAboutItsCentreOnlyWhileItRunsRightToLeft()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        Node page = NodeFixtures.Box(bed.Root, s => s.Direction = FlexDirection.Row);
        Node icon = NodeFixtures.Fixed(page, 20.0f, 10.0f);
        icon.MirrorOnRtl = true;
        _ = bed.Layout();
        Assert.False(icon.IsMirrored);
        Assert.True(Near(icon.ConvertToWorldSpace(new Float2(0.0f, 0.0f)).X, 0.0f));
        page.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        _ = bed.Layout();
        Assert.True(icon.IsMirrored);

        // At x 80 to 100 now: its own left edge drawn at its right.
        Assert.True(Near(icon.ConvertToWorldSpace(new Float2(0.0f, 0.0f)).X, 100.0f));
        Assert.True(Near(icon.ConvertToWorldSpace(new Float2(20.0f, 0.0f)).X, 80.0f));
        page.SetLayoutDirection(Node.LayoutDirection.LeftToRight);
        _ = bed.Layout();
        Assert.False(icon.IsMirrored);
    }

    [Fact]
    public void TheArrowTowardTheInlineEndIsAStepOnTheOtherAStepBack()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        Node part = NodeFixtures.Box(bed.Root);
        Assert.Equal(1, part.InlineStep(KeyCode.Right));
        Assert.Equal(-1, part.InlineStep(KeyCode.Left));
        Assert.Equal(0, part.InlineStep(KeyCode.Up));
        part.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Assert.Equal(1, part.InlineStep(KeyCode.Left));
        Assert.Equal(-1, part.InlineStep(KeyCode.Right));
    }

    [Fact]
    public void ARightToLeftScrollerHeldAtItsEndFollowsItAsTheContentGrows()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        bed.Root.Size = new Float2(300.0f, 300.0f);
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Node strip = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.OverflowX = Overflow.Auto;
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(60.0f);
        });

        for (int i = 0; i < 3; i++)
        {
            _ = NodeFixtures.Box(strip, s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Shrink = 0.0f;
            });
        }

        _ = bed.Layout();
        strip.ScrollToEnd(ScrollBehavior.Instant);
        strip.StickToEnd = true;
        Assert.True(strip.IsLatchedToEnd);
        _ = NodeFixtures.Box(strip, s =>
        {
            s.Width = LayoutLength.Px(80.0f);
            s.Shrink = 0.0f;
        });

        _ = bed.Layout();
        Assert.True(Near(strip.ScrollOffset.X, -220.0f));
    }

    [Fact]
    public void ContentWiderThanARightToLeftRowOverflowsTowardItsInlineEndTheLeft()
    {
        Bed bed = new Bed(100.0f, 100.0f);
        bed.Root.Size = new Float2(300.0f, 300.0f);
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(20.0f);
        });

        Node wide = NodeFixtures.Box(row, s =>
        {
            s.Width = LayoutLength.Px(130.0f);
            s.Shrink = 0.0f;
        });

        _ = bed.Layout();

        // As CSS has it: its start against the row's right edge, the 30 past it on the left.
        Assert.True(Near(wide.Position.X, -30.0f));
    }

    [Fact]
    public void InlineStartAndEndMarginsPaddingsAndInsetsLandOnTheSidesTheDirectionPutsThemOn()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        Panel page = new Panel();
        page.AddClass("page");
        root.AddChild(page);
        Panel item = new Panel();
        item.AddClass("item");
        page.AddChild(item);
        Panel pinned = new Panel();
        pinned.AddClass("pinned");
        page.AddChild(pinned);
        string rules = ".item { margin-inline: 4 6; padding-inline-start: 3; margin-left: 50; } "
            + ".pinned { position: absolute; inset-inline-start: 7; }";

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(rules, sheet);
        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);

        // The logical side wins over margin-left.
        Assert.True(Near(item.Margin.Left, 4.0f));
        Assert.True(Near(item.Margin.Right, 6.0f));
        Assert.True(Near(item.Padding.Left, 3.0f));
        Assert.True(Near(
            pinned.LayoutStyle.Left.Resolve(0.0f).GetValueOrDefault(-1.0f), 7.0f));

        StyleSheet rtlSheet = new StyleSheet();
        CSSParser.Parse(".page { direction: rtl; } " + rules, rtlSheet);
        styles.StyleSheet = rtlSheet;
        styles.ApplyTree(root);
        Assert.True(Near(item.Margin.Right, 4.0f));
        Assert.True(Near(item.Margin.Left, 6.0f));
        Assert.True(Near(item.Padding.Right, 3.0f));
        Assert.True(Near(item.Padding.Left, 0.0f));
        Assert.True(Near(
            pinned.LayoutStyle.Right.Resolve(0.0f).GetValueOrDefault(-1.0f), 7.0f));
    }

    [Fact]
    public void ARightToLeftScrollerStartsAtItsInlineStartItsOffset0ThereAndNegativeTowardTheLeft()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        Panel strip = PanelBox(root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.OverflowX = Overflow.Auto;
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(60.0f);
        });

        Panel[] cells = new Panel[4];
        for (int i = 0; i < 4; i++)
        {
            cells[i] = PanelBox(strip, s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Shrink = 0.0f;
            });
        }

        _ = root.UpdateLayout();
        Rect area = strip.ContentBounds;

        // At the start: the first cell against the right edge, the rest past the left (CSS's
        // model).
        Assert.True(Near(strip.ScrollOffset.X, 0.0f));
        Assert.True(Near(strip.ScrollMin.X, -220.0f));
        Assert.True(Near(strip.ScrollMax.X, 0.0f));
        Assert.True(Near(cells[0].Position.X + 80.0f, area.X + area.Width));
        Assert.True(Near(cells[3].Position.X, area.X - 220.0f));

        // The thumb at the right, where the content starts.
        Rect track = strip.ScrollBarTrack(0);
        Rect thumb = strip.ScrollBarThumb(0);
        Assert.True(Near(thumb.X + thumb.Width, track.X + track.Width));

        // Clamped to [-range, 0]; the end is the left.
        strip.ScrollOffset = new Float2(50.0f, 0.0f);
        Assert.True(Near(strip.ScrollOffset.X, 0.0f));
        strip.ScrollOffset = new Float2(-1000.0f, 0.0f);
        Assert.True(Near(strip.ScrollOffset.X, -220.0f));
        Assert.True(strip.IsAtScrollEnd);
        Assert.True(Near(strip.ScrollBarThumb(0).X, track.X));
        strip.ScrollOffset = new Float2(0.0f, 0.0f);
        strip.ScrollToEnd(ScrollBehavior.Instant);
        Assert.True(Near(strip.ScrollOffset.X, -220.0f));

        // A vertical wheel notch down goes toward the inline end.
        strip.ScrollOffset = new Float2(0.0f, 0.0f);
        EventDispatcher d = root.EventDispatcher;
        Float2 over = strip.ConvertToRootSpace(new Float2(50.0f, 20.0f));
        _ = d.InjectMouseWheel(over, new Float2(0.0f, -1.0f));
        Assert.True(strip.ScrollOffset.X < 0.0f);

        // Content added at the end leaves the start where it was.
        strip.ScrollOffset = new Float2(0.0f, 0.0f);
        _ = PanelBox(strip, s =>
        {
            s.Width = LayoutLength.Px(80.0f);
            s.Shrink = 0.0f;
        });

        _ = root.UpdateLayout();
        Assert.True(Near(strip.ScrollOffset.X, 0.0f));
        Assert.True(Near(strip.ScrollMin.X, -300.0f));
        Assert.True(Near(cells[0].Position.X + 80.0f, area.X + area.Width));
    }

    [Fact]
    public void CSSsDirectionSetsItTextAlignStartAndEndFollowIt()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        Panel page = new Panel();
        page.AddClass("page");
        root.AddChild(page);
        Label label = new Label();
        label.AddClass("start");
        page.AddChild(label);
        Label other = new Label();
        other.AddClass("end");
        page.AddChild(other);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, ".start { text-align: start; } .end { text-align: end; }");

        styles.ApplyTree(root);

        // The paragraph's direction places them.
        Assert.Equal(TextHAlign.Start, label.TextAlignH);
        Assert.Equal(TextHAlign.End, other.TextAlignH);
        Assert.Equal(TextDirection.LeftToRight, label.GetTextLayout().Direction.Direction);
        WidgetFixtures.UseSheet(
            styles,
            ".page { direction: rtl; } .start { text-align: start; } .end { text-align: end; }");

        styles.ApplyTree(root);
        Assert.Equal(Node.LayoutDirection.RightToLeft, page.GetLayoutDirection());

        // Its text runs as it does.
        Assert.Equal(TextDirection.RightToLeft, label.GetTextLayout().Direction.Direction);
        WidgetFixtures.UseSheet(styles, ".start { text-align: start; }");
        styles.ApplyTree(root);

        // The sheet no longer says.
        Assert.Equal(Node.LayoutDirection.Inherit, page.GetLayoutDirection());
        Assert.Equal(TextDirection.LeftToRight, label.GetTextLayout().Direction.Direction);
    }

    [Fact]
    public void AScrollersVerticalBarGoesToTheInlineEndASliderRunsFromItByPointerAndKeys()
    {
        static bool Approx(double a, double b) =>
            System.Math.Abs(a - b)
                < 1.2e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        ScrollView view = new ScrollView
        {
            Size = new Float2(100.0f, 100.0f),
        };

        root.AddChild(view);
        for (int i = 0; i < 4; ++i)
        {
            _ = PanelBox(view, s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Height = LayoutLength.Px(50.0f);
            });
        }

        _ = root.UpdateLayout();
        Assert.True(Near(view.ScrollBarTrack(1).X, 92.0f));
        view.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        _ = root.UpdateLayout();
        Assert.True(Near(view.ScrollBarTrack(1).X, 0.0f));

        Slider slider = new Slider
        {
            // The thumb's centre within x 10 to 90.
            Size = new Float2(100.0f, 20.0f),
        };

        slider.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        root.AddChild(slider);
        _ = root.UpdateLayout();
        slider.Step = 0.05;
        EventDispatcher d = root.EventDispatcher;
        Float2 at = new Float2(
            slider.ScreenBounds.X + 30.0f, slider.ScreenBounds.Y + 10.0f);

        _ = d.InjectMouseDown(at, MouseButton.Left);
        _ = d.InjectMouseUp(at, MouseButton.Left);

        // A quarter in from the right end, its start.
        Assert.True(Approx(slider.Value, 0.75));
        slider.RequestFocus();
        _ = d.InjectKeyDown((uint)KeyCode.Left);

        // Left goes on, towards the end.
        Assert.True(Approx(slider.Value, 0.8));
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(Approx(slider.Value, 0.75));
    }

    [Fact]
    public void ANodeRunsAsTheFirstAncestorThatSaysElseAsTheGUIsLanguageIsWritten()
    {
        Diligent.I18N.StringTable table = new Diligent.I18N.StringTable();
        Assert.True(table.AddLocale("en"));
        Assert.True(table.AddLocale("ar"));
        table.SetDirection("ar", Diligent.I18N.TextDirection.RightToLeft);
        Diligent.I18N.Localization loc = new Diligent.I18N.Localization();
        loc.AddTable(table);
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        root.Context.Localization = loc;
        try
        {
            Panel page = PanelBox(root, s => { });
            Panel ltr = PanelBox(page, s => { });
            ltr.SetLayoutDirection(Node.LayoutDirection.LeftToRight);
            Panel inside = PanelBox(ltr, s => { });
            Assert.False(page.IsRightToLeft);
            loc.SetLanguage("ar-EG");
            Assert.True(page.IsRightToLeft);

            // Its ancestor says.
            Assert.False(inside.IsRightToLeft);
            ltr.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
            Assert.True(inside.IsRightToLeft);
            Assert.Equal("rtl", ltr.Direction);
        }
        finally
        {
            root.Context.Localization = null;
        }
    }

    [Fact]
    public void ARightToLeftTabStripRunsFromTheRightLeftGoesOnToTheNextTab()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        TabBar bar = new TabBar();
        bar.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        root.AddChild(bar);
        string[] names = ["A", "B", "C"];
        foreach (string t in names)
        {
            Tab tab = bar.AddTab(t);
            tab.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(60.0f);
                s.Height = LayoutLength.Px(24.0f);
            });
        }

        _ = root.UpdateLayout();
        Assert.True(bar.GetTab(0)!.ScreenBounds.X > bar.GetTab(1)!.ScreenBounds.X);
        bar.GetTab(0)!.RequestFocus();
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectKeyDown((uint)KeyCode.Left);
        Assert.Equal(1, bar.SelectedIndex);
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(0, bar.SelectedIndex);
    }

    [Fact]
    public void ARightToLeftMenuBarsLeftGoesOnToTheNextMenu()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        MenuBar bar = new MenuBar();
        bar.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        root.AddChild(bar);
        string[] names = ["File", "Edit", "View"];
        foreach (string name in names)
        {
            _ = bar.AddMenu(name).AddItem("Item", () => { });
        }

        _ = root.UpdateLayout();
        Assert.True(bar.ButtonAt(0)!.ScreenBounds.X > bar.ButtonAt(1)!.ScreenBounds.X);
        bar.ButtonAt(0)!.RequestFocus();
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectKeyDown((uint)KeyCode.Left);
        Assert.True(bar.ButtonAt(1)!.IsFocused);
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(bar.ButtonAt(0)!.IsFocused);
    }

    [Fact]
    public void ARightToLeftSubmenuOpensToTheLeftLeftGoesIntoItAndRightComesBack()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        Menu sub = menu.AddSubMenu("More");
        _ = sub.AddItem("Deep", () => { });
        menu.Open(anchor, new Float2(400.0f, 50.0f));
        _ = root.UpdateLayout();

        // A context menu at a point opens toward the left of it.
        Assert.True(Near(menu.ConvertToRootSpace(new Float2(0.0f, 0.0f)).X, 240.0f));
        EventDispatcher d = root.EventDispatcher;
        menu.FocusFirstItem();
        _ = d.InjectKeyDown((uint)KeyCode.Left);
        Assert.True(sub.IsOpen);
        _ = root.UpdateLayout();

        // At its item's inline end: the menu's left edge.
        Assert.True(Near(sub.ConvertToRootSpace(new Float2(sub.Size.X, 0.0f)).X, 240.0f));
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.False(sub.IsOpen);
    }
}
