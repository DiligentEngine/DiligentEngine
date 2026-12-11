using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Tabs: a TabBar of real tab elements and a TabView pairing it with pages. Selection by the press,
/// the keys and Ctrl+Tab; closing as a request with a display policy; reordering by a drag across a
/// neighbour's midpoint; an overflowing strip that scrolls and lists every tab (or always lists
/// them), and a part that closes them all; pages kept alive, or built on first show; tabs torn out
/// of a strip of a group and dropped on another, a view's page with them.
///
/// ALL TWENTY THREE CASES OF THE BEEF SUITE, the tab-class one in two halves: the code half is
/// where the Beef had it and the markup half is a case of its own, because a C# test method cannot
/// hold both without the markup loader's elements leaking into the first half's assertions.
public class TabTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A line break inside a markup string, which the Beef wrote inline in its literal.
    private const string NewLine = "\n";

    /// A root `width` by 300.
    private static SceneRoot MakeRoot(float width = 400.0f) =>
        SceneFixtures.NewScene(width, 300.0f);

    /// A tab of a known width (the tests have no font to size their text).
    private static Tab AddSizedTab(TabBar bar, string text, float width = 80.0f)
    {
        Tab tab = bar.AddTab(text);
        tab.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Height = LayoutLength.Px(24.0f);
        });

        return tab;
    }

    private static Float2 CentreOf(Node node)
    {
        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    private static void Press(EventDispatcher d, Float2 at, MouseButton button = MouseButton.Left)
    {
        d.InjectMouseDown(at, button);
        d.InjectMouseUp(at, button);
    }

    /// A reorderable bar of `group`, 380 wide, placed at (10, `y`) in `root`.
    private static TabBar BarAt(SceneRoot root, float y, string group)
    {
        TabBar bar = new TabBar();
        bar.EditLayoutStyle(s =>
        {
            s.Placement = Position.Absolute;
            s.Left = LayoutLength.Px(10.0f);
            s.Top = LayoutLength.Px(y);
            s.Width = LayoutLength.Px(380.0f);
        });

        bar.Reorderable = true;
        bar.Group = group;
        root.AddChild(bar);
        return bar;
    }

    /// `view` placed at (10, `y`), 380 by `height`.
    private static void PlaceView(TabView view, float y, float height) =>
        view.EditLayoutStyle(s =>
        {
            s.Placement = Position.Absolute;
            s.Left = LayoutLength.Px(10.0f);
            s.Top = LayoutLength.Px(y);
            s.Width = LayoutLength.Px(380.0f);
            s.Height = LayoutLength.Px(height);
        });

    /// Each of `view`'s tabs 80 by 24.
    private static void SizeTabs(TabView view)
    {
        for (int i = 0; i < view.PageCount; i++)
        {
            view.Bar.GetTab(i)!.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Height = LayoutLength.Px(24.0f);
            });
        }
    }

    [Fact]
    public void MarkupsPagesAreItsChildrenWithTitleIconAndClosableItsBarsSettingsAreAttributes()
    {
        ElementTypes.RegisterGuiElements();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        Node? tree = loader.LoadFromString(
            "<TabView close-display=\"hover\" reorderable=\"true\" selected=\"1\" list-display=\"always\""
            + " close-all=\"true\">" + NewLine
            + "    <TabPage title=\"General\"><Label text=\"one\"/></TabPage>" + NewLine
            + "    <TabPage title=\"Advanced\" closable=\"false\" icon=\"ui/icons/gear.png\"/>" + NewLine
            + "</TabView>");

        Assert.NotNull(tree);
        TabView? view = tree as TabView;
        Assert.NotNull(view);
        Assert.Equal(2, view.PageCount);
        Assert.Equal("General", view.Bar.GetTab(0)!.Text);
        Assert.False(view.Bar.GetTab(1)!.Closable);
        Assert.Equal("ui/icons/gear.png", view.Bar.GetTab(1)!.Icon);
        Assert.Equal(TabCloseDisplay.Hover, view.Bar.CloseDisplay);
        Assert.True(view.Reorderable);
        Assert.Equal(1, view.SelectedIndex);
        Assert.Equal(TabListDisplay.Always, view.Bar.ListDisplay);
        Assert.True(view.ShowsCloseAll);

        // A bar alone: markup's children are its tabs.
        Node? barTree = loader.LoadFromString(
            "<TabBar><Tab text=\"One\"/><Tab text=\"Two\" icon=\"a.png\"/></TabBar>");

        Assert.NotNull(barTree);
        TabBar? bar = barTree as TabBar;
        Assert.NotNull(bar);
        Assert.Equal(2, bar.TabCount);
        Assert.Equal(0, bar.SelectedIndex);
        Assert.Equal("a.png", bar.GetTab(1)!.Icon);
    }

    /// The rest of this case is above; its tail reads the same classes out of markup.
    [Fact]
    public void APagesClassesForItsTabComeFromMarkupsTabClass()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        ElementTypes.RegisterGuiElements();
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? tree = loader.LoadFromString(
            "<TabView><TabPage title=\"Scene\" tab-class=\"dirty\"/></TabView>");

        Assert.NotNull(tree);
        TabView? marked = tree as TabView;
        Assert.NotNull(marked);
        Assert.True(marked.Bar.GetTab(0)!.HasClass("dirty"));
    }

    [Fact]
    public void TheFirstTabIsSelectedAPressSelectsReportingChangeWhileCodesSelectionReportsNothing()
    {
        SceneRoot root = MakeRoot();
        TabBar bar = new TabBar();
        root.AddChild(bar);
        Tab a = AddSizedTab(bar, "One");
        Tab b = AddSizedTab(bar, "Two");
        _ = AddSizedTab(bar, "Three");
        root.UpdateLayout();
        Assert.Equal(3, bar.TabCount);
        Assert.Equal(0, bar.SelectedIndex);
        Assert.True(a.IsSelected);

        // `tab:checked`.
        Assert.NotEqual(0u, a.WidgetStateFlags & WidgetStates.Checked);

        int changes = 0;
        int selectedByUser = -1;
        int anyChange = 0;
        _ = bar.AddEventListener(EventType.Changed, e => changes++);
        bar.SetOnSelected(index => selectedByUser = index);
        bar.SetOnSelectionChanged(index => anyChange++);

        EventDispatcher d = root.EventDispatcher;

        // A tab selects on the press.
        d.InjectMouseDown(CentreOf(b), MouseButton.Left);
        Assert.Equal(1, bar.SelectedIndex);
        d.InjectMouseUp(CentreOf(b), MouseButton.Left);
        Assert.Equal(1, changes);
        Assert.Equal(1, selectedByUser);
        Assert.True(b.IsFocused);
        Assert.False(a.IsSelected);

        bar.SelectedIndex = 2;
        Assert.Equal(2, bar.SelectedIndex);

        // Code's selection: no change event.
        Assert.Equal(1, changes);

        // But what shows a page follows both.
        Assert.Equal(2, anyChange);
    }

    [Fact]
    public void TheArrowsHomeAndEndMoveAlongTheStripCtrlTabAndCtrlShiftTabCycleRoundIt()
    {
        SceneRoot root = MakeRoot();
        TabBar bar = new TabBar();
        root.AddChild(bar);
        foreach (string t in new[] { "A", "B", "C", "D" })
        {
            _ = AddSizedTab(bar, t, 60.0f);
        }

        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        bar.GetTab(0)!.RequestFocus();

        d.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(1, bar.SelectedIndex);
        Assert.True(bar.GetTab(1)!.IsFocused);
        d.InjectKeyDown((uint)KeyCode.End);
        Assert.Equal(3, bar.SelectedIndex);
        d.InjectKeyDown((uint)KeyCode.Home);
        Assert.Equal(0, bar.SelectedIndex);

        // At the start the arrow is navigation's.
        d.InjectKeyDown((uint)KeyCode.Left);
        Assert.Equal(0, bar.SelectedIndex);

        // Back, round to the last.
        d.InjectKeyDown((uint)KeyCode.Tab, Events.KeyModCtrl | Events.KeyModShift);
        Assert.Equal(3, bar.SelectedIndex);
        Assert.True(bar.GetTab(3)!.IsFocused);

        // On, round to the first.
        d.InjectKeyDown((uint)KeyCode.Tab, Events.KeyModCtrl);
        Assert.Equal(0, bar.SelectedIndex);
        d.InjectKeyDown((uint)KeyCode.PageDown, Events.KeyModCtrl);
        Assert.Equal(1, bar.SelectedIndex);
    }

    [Fact]
    public void TheCloseDisplayPolicyShowsTheClosePartOnNeverTheSelectedTheHoveredAndEveryTab()
    {
        SceneRoot root = MakeRoot();
        TabBar bar = new TabBar();
        root.AddChild(bar);
        Tab a = AddSizedTab(bar, "A");
        Tab b = AddSizedTab(bar, "B");
        root.UpdateLayout();

        // Never, by default: no room for it either.
        Assert.False(a.ClosePart.Displayed);

        bar.CloseDisplay = TabCloseDisplay.Selected;
        Assert.True(a.ClosePart.Displayed);
        Assert.True(a.ClosePart.Visible);

        // Its room is kept, so showing it grows nothing.
        Assert.True(b.ClosePart.Displayed);
        Assert.False(b.ClosePart.Visible);

        bar.CloseDisplay = TabCloseDisplay.Hover;
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        Assert.False(b.ClosePart.Visible);
        d.InjectMouseMove(CentreOf(b));
        Assert.True(b.ClosePart.Visible);
        d.InjectMouseMove(new Float2(390.0f, 290.0f));
        Assert.False(b.ClosePart.Visible);

        bar.CloseDisplay = TabCloseDisplay.Always;
        Assert.True(b.ClosePart.Visible);
        b.Closable = false;
        Assert.False(b.ClosePart.Displayed);

        bar.CloseDisplayName = "hover";
        Assert.Equal(TabCloseDisplay.Hover, bar.CloseDisplay);
        Assert.Equal("hover", bar.CloseDisplayName);
    }

    [Fact]
    public void ClosingIsARequestTabcloseIsReportedAndTheTabGoesUnlessAListenerTakesIt()
    {
        SceneRoot root = MakeRoot();
        TabBar bar = new TabBar
        {
            CloseDisplay = TabCloseDisplay.Always,
        };

        root.AddChild(bar);
        _ = AddSizedTab(bar, "A");
        Tab b = AddSizedTab(bar, "B");
        _ = AddSizedTab(bar, "C");
        bar.SelectedIndex = 1;
        root.UpdateLayout();

        bool keep = true;
        int requests = 0;
        int asked = -1;
        _ = bar.AddEventListener(EventType.TabClose, e =>
        {
            requests++;
            asked = ((TabEvent)e).Index;
            if (keep)
            {
                // Taken: the tab stays (an unsaved document asks first).
                e.Handled = true;
            }
        });

        int removed = 0;
        bar.SetOnTabRemoved(tab => removed++);

        EventDispatcher d = root.EventDispatcher;
        Press(d, CentreOf(b.ClosePart));
        Assert.Equal(1, requests);
        Assert.Equal(1, asked);
        Assert.Equal(3, bar.TabCount);

        // The close part's press does not select either.
        Assert.Equal(1, bar.SelectedIndex);

        keep = false;
        Press(d, CentreOf(b.ClosePart));
        Assert.Equal(2, requests);
        Assert.Equal(2, bar.TabCount);
        Assert.Equal(1, removed);

        // The selected tab went: the one after it takes its place.
        Assert.Equal(1, bar.SelectedIndex);
        Assert.Equal("C", bar.SelectedTab!.Text);

        // A middle click closes too; a tab not closable ignores both.
        Tab a = bar.GetTab(0)!;
        a.Closable = false;
        root.UpdateLayout();
        Press(d, CentreOf(a), MouseButton.Middle);
        Assert.Equal(2, bar.TabCount);
        root.UpdateLayout();
        Press(d, CentreOf(bar.GetTab(1)!), MouseButton.Middle);
        Assert.Equal(1, bar.TabCount);
        Assert.Equal(0, bar.SelectedIndex);
    }

    [Fact]
    public void ReorderableATabDraggedAcrossANeighboursMidpointChangesPlacesWithIt()
    {
        SceneRoot root = MakeRoot();
        TabBar bar = new TabBar();
        root.AddChild(bar);
        Tab a = AddSizedTab(bar, "A");
        _ = AddSizedTab(bar, "B");
        _ = AddSizedTab(bar, "C");
        int movedFrom = -1;
        int movedTo = -1;
        bar.SetOnTabMoved((from, to) =>
        {
            movedFrom = from;
            movedTo = to;
        });

        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        Float2 start = CentreOf(a);

        // Not reorderable: a drag moves nothing.
        d.InjectMouseDown(start, MouseButton.Left);
        d.InjectMouseMove(new Float2(start.X + 100.0f, start.Y));
        d.InjectMouseUp(new Float2(start.X + 100.0f, start.Y), MouseButton.Left);
        Assert.Equal(0, bar.IndexOf(a));

        bar.Reorderable = true;
        d.InjectMouseDown(start, MouseButton.Left);

        // Short of B's midpoint (82 plus 40 from A's left).
        d.InjectMouseMove(new Float2(start.X + 30.0f, start.Y));
        Assert.Equal(0, bar.IndexOf(a));

        // Past it.
        d.InjectMouseMove(new Float2(start.X + 90.0f, start.Y));
        Assert.Equal(1, bar.IndexOf(a));
        Assert.Equal(0, movedFrom);
        Assert.Equal(1, movedTo);
        Assert.True(a.HasClass("dragging"));
        root.UpdateLayout();

        // Past C's.
        d.InjectMouseMove(new Float2(start.X + 180.0f, start.Y));
        Assert.Equal(2, bar.IndexOf(a));
        root.UpdateLayout();

        // Back past C's again (now before it).
        d.InjectMouseMove(new Float2(start.X + 60.0f, start.Y));
        Assert.Equal(1, bar.IndexOf(a));
        d.InjectMouseUp(new Float2(start.X + 60.0f, start.Y), MouseButton.Left);
        Assert.False(a.HasClass("dragging"));

        // It stays the selected tab wherever it goes.
        Assert.True(a.IsSelected);
    }

    [Fact]
    public void TabsPastTheStripsEndScrollItASelectedOneIsScrolledToAndAButtonListsThemAll()
    {
        SceneRoot root = MakeRoot(300.0f);
        TabBar bar = new TabBar();
        root.AddChild(bar);
        _ = AddSizedTab(bar, "A");
        _ = AddSizedTab(bar, "B");
        root.UpdateLayout();

        // They fit.
        Assert.False(bar.ListButton.Displayed);

        foreach (string t in new[] { "C", "D", "E", "F" })
        {
            _ = AddSizedTab(bar, t);
        }

        root.UpdateLayout();
        Assert.True(bar.ListButton.Displayed);
        Assert.True(bar.Strip.ScrollRange.X > 0.0f);

        bar.SelectedIndex = 5;
        root.UpdateLayout();
        Rect strip = bar.Strip.ScreenBounds;
        Rect last = bar.GetTab(5)!.ScreenBounds;
        Assert.True((last.X + last.Width) <= (strip.X + strip.Width + 0.5f));

        // The wheel turns the strip across (it scrolls on one axis only).
        bar.SelectedIndex = 0;
        bar.Strip.ScrollOffset = new Float2(0.0f, 0.0f);
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        d.InjectMouseWheel(CentreOf(bar.GetTab(0)!), new Float2(0.0f, -1.0f));
        Assert.True(bar.Strip.ScrollOffset.X > 0.0f);

        // The list: every tab, the selected one checked; picking one selects it.
        Press(d, CentreOf(bar.ListButton));
        Menu? menu = bar.TabListMenu;
        Assert.NotNull(menu);
        Assert.Equal(6, menu.ItemCount);
        d.InjectKeyDown((uint)KeyCode.Down);
        d.InjectKeyDown((uint)KeyCode.Down);
        d.InjectKeyDown((uint)KeyCode.Down);
        d.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(2, bar.SelectedIndex);
        Assert.Null(bar.TabListMenu);
    }

    [Fact]
    public void TheListButtonShowsAlwaysWhenAskedCloseAllAsksToCloseEveryClosableTabLastFirst()
    {
        SceneRoot root = MakeRoot();
        TabBar bar = new TabBar();
        root.AddChild(bar);
        _ = AddSizedTab(bar, "A");
        _ = AddSizedTab(bar, "B");
        Tab pinned = AddSizedTab(bar, "C");
        pinned.Closable = false;
        root.UpdateLayout();

        // They fit, and the close-all part is not asked for.
        Assert.False(bar.ListButton.Displayed);
        Assert.False(bar.CloseAllPart.Displayed);

        bar.ListDisplay = TabListDisplay.Always;
        bar.ShowsCloseAll = true;
        root.UpdateLayout();
        Assert.True(bar.ListButton.Displayed);
        Assert.True(bar.CloseAllPart.Displayed);

        // Past the list button, both past the strip.
        Rect list = bar.ListButton.ScreenBounds;
        Rect all = bar.CloseAllPart.ScreenBounds;
        Assert.True(all.X >= (list.X + list.Width - 0.5f));
        Assert.True(list.X >= (bar.Strip.ScreenBounds.X + bar.Strip.ScreenBounds.Width - 0.5f));

        List<string> asked = [];
        _ = bar.AddEventListener(EventType.TabClose,
            e => asked.Add(bar.GetTab(((TabEvent)e).Index)!.Text));

        EventDispatcher d = root.EventDispatcher;
        Press(d, CentreOf(bar.CloseAllPart));
        Assert.Equal(2, asked.Count);
        Assert.Equal("B", asked[0]);
        Assert.Equal("A", asked[1]);
        Assert.Equal(1, bar.TabCount);
        Assert.Same(pinned, bar.GetTab(0));

        // None closable is left.
        Assert.False(bar.CloseAllPart.Displayed);
        pinned.Closable = true;
        Assert.True(bar.CloseAllPart.Displayed);

        // An owner that makes its tabs again after each close (docking does): every one still
        // closes.
        TabBar owned = new TabBar();
        root.AddChild(owned);
        foreach (string t in new[] { "P", "Q", "R" })
        {
            _ = AddSizedTab(owned, t);
        }

        owned.SetCloseHandler(index =>
        {
            List<string> rest = [];
            for (int i = 0; i < owned.TabCount; i++)
            {
                if (i != index)
                {
                    rest.Add(owned.GetTab(i)!.Text);
                }
            }

            while (owned.TabCount > 0)
            {
                owned.RemoveTab(0);
            }

            foreach (string t in rest)
            {
                _ = owned.AddTab(t);
            }
        });

        owned.CloseAll();
        Assert.Equal(0, owned.TabCount);
    }

    [Fact]
    public void CloseAllClosesEveryClosablePageThroughTheViewsOwnRequest()
    {
        SceneRoot root = MakeRoot();
        TabView view = new TabView();
        root.AddChild(view);
        view.ShowsCloseAll = true;
        foreach (string t in new[] { "A", "B", "C" })
        {
            _ = view.AddPage(t);
        }

        int requests = 0;
        _ = view.AddEventListener(EventType.TabClose, e =>
        {
            requests++;
            if (((TabEvent)e).Index == 0)
            {
                // The first is kept (an unsaved document asks first).
                e.Handled = true;
            }
        });

        view.Bar.CloseAll();
        Assert.Equal(3, requests);
        Assert.Equal(1, view.PageCount);
        Assert.Equal("A", view.Bar.GetTab(0)!.Text);
    }

    [Fact]
    public void APagesClassesForItsTabReachTheTabSetBeforeItHasOneOrAfterEachSetReplacingTheLast()
    {
        SceneRoot root = MakeRoot();
        TabView view = new TabView();
        root.AddChild(view);
        TabPage early = new TabPage
        {
            Title = "Early",
            TabClasses = "dirty  pinned",
        };

        view.AddPage(early);
        Tab? tab = early.Tab;
        Assert.NotNull(tab);
        Assert.True(tab.HasClass("dirty"));
        Assert.True(tab.HasClass("pinned"));

        // The tab's, not the page's.
        Assert.False(early.HasClass("dirty"));

        early.TabClasses = "pinned";
        Assert.False(tab.HasClass("dirty"));
        Assert.True(tab.HasClass("pinned"));
        early.TabClasses = string.Empty;
        Assert.False(tab.HasClass("pinned"));
    }

    [Fact]
    public void InRightToLeftATabDraggedTowardTheLeftPassesTheNextOne()
    {
        SceneRoot root = MakeRoot();
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        TabBar bar = new TabBar
        {
            Reorderable = true,
        };

        root.AddChild(bar);
        Tab a = AddSizedTab(bar, "A");
        Tab b = AddSizedTab(bar, "B");
        _ = AddSizedTab(bar, "C");
        root.UpdateLayout();

        // The first tab at the right.
        Assert.True(CentreOf(a).X > CentreOf(b).X);

        EventDispatcher d = root.EventDispatcher;
        Float2 start = CentreOf(a);
        d.InjectMouseDown(start, MouseButton.Left);

        // Short of B's midpoint.
        d.InjectMouseMove(new Float2(start.X - 30.0f, start.Y));
        Assert.Equal(0, bar.IndexOf(a));

        // Past it, toward the inline end.
        d.InjectMouseMove(new Float2(start.X - 90.0f, start.Y));
        Assert.Equal(1, bar.IndexOf(a));
        d.InjectMouseUp(new Float2(start.X - 90.0f, start.Y), MouseButton.Left);
        root.UpdateLayout();
        d.InjectMouseDown(CentreOf(a), MouseButton.Left);

        // Back toward the inline start.
        d.InjectMouseMove(new Float2(CentreOf(a).X + 90.0f, start.Y));
        Assert.Equal(0, bar.IndexOf(a));
        d.InjectMouseUp(new Float2(CentreOf(a).X, start.Y), MouseButton.Left);
    }

    [Fact]
    public void ACloseRequestReachesTheViewAndUnlessTakenThePageAndItsTabGoADragMovesThePageToo()
    {
        SceneRoot root = MakeRoot();
        TabView view = new TabView();
        root.AddChild(view);
        view.Bar.CloseDisplay = TabCloseDisplay.Always;
        view.Reorderable = true;
        foreach (string t in new[] { "A", "B", "C" })
        {
            view.AddPage(t).Tab!.EditLayoutStyle(s => s.Width = LayoutLength.Px(80.0f));
        }

        Node? pageA = view.GetPage(0);
        root.UpdateLayout();

        bool keep = false;
        int asked = -1;
        _ = view.AddEventListener(EventType.TabClose, e =>
        {
            asked = ((TabEvent)e).Index;
            e.Handled = keep;
        });

        EventDispatcher d = root.EventDispatcher;
        Press(d, CentreOf(view.Bar.GetTab(1)!.ClosePart));
        Assert.Equal(1, asked);
        Assert.Equal(2, view.PageCount);
        Assert.Equal(2, view.ChildHost.ChildCount);
        Assert.Equal("C", ((TabPage)view.GetPage(1)!).Title);

        keep = true;
        root.UpdateLayout();
        Press(d, CentreOf(view.Bar.GetTab(1)!.ClosePart));
        Assert.Equal(2, view.PageCount);

        // A drag of A past C: the pages keep the tabs' order.
        root.UpdateLayout();
        Float2 start = CentreOf(view.Bar.GetTab(0)!);
        d.InjectMouseDown(start, MouseButton.Left);
        d.InjectMouseMove(new Float2(start.X + 90.0f, start.Y));
        d.InjectMouseUp(new Float2(start.X + 90.0f, start.Y), MouseButton.Left);
        Assert.Same(pageA, view.GetPage(1));
        Assert.Same(pageA, view.ChildHost.GetChildAt(1));
        Assert.Same(pageA, view.SelectedPage);

        // Code removing a page takes its tab.
        view.RemovePage(0);
        Assert.Equal(1, view.PageCount);
        Assert.Equal(1, view.Bar.TabCount);
        Assert.Same(pageA, view.SelectedPage);
    }

    [Fact]
    public void APageWithAContentFactoryIsBuiltTheFirstTimeItIsShown()
    {
        SceneRoot root = MakeRoot();
        TabView view = new TabView();
        root.AddChild(view);
        _ = view.AddPage("Light");
        TabPage heavy = view.AddPage("Heavy");
        int built = 0;
        heavy.SetContentFactory(page =>
        {
            built++;
            page.AddChild(new Label());
        });

        Assert.Equal(0, built);
        view.SelectedIndex = 1;
        Assert.Equal(1, built);
        Assert.Equal(1, heavy.ChildCount);
        view.SelectedIndex = 0;
        view.SelectedIndex = 1;
        Assert.Equal(1, built);
    }

    [Fact]
    public void InAGroupsStripATabMovedPastTheThresholdAnyWayIsADragThatAStripOfItsGroupTakesWhereTheMarkIs()
    {
        SceneRoot root = MakeRoot();
        TabBar top = BarAt(root, 10.0f, "docs");
        TabBar bottom = BarAt(root, 150.0f, "docs");
        TabBar other = BarAt(root, 250.0f, "tools");
        _ = AddSizedTab(top, "A");
        Tab b = AddSizedTab(top, "B");
        _ = AddSizedTab(bottom, "X");
        _ = AddSizedTab(bottom, "Y");
        _ = AddSizedTab(other, "T");
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;

        Float2 start = CentreOf(b);
        d.InjectMouseDown(start, MouseButton.Left);

        // Within the threshold (6).
        d.InjectMouseMove(new Float2(start.X + 3.0f, start.Y));
        Assert.False(d.IsDragging);

        // Along the strip: a drag at once.
        d.InjectMouseMove(new Float2(start.X + 8.0f, start.Y));
        Assert.True(d.IsDragging);
        Assert.Equal("gui/tab", d.DragPayload.Type);
        Assert.Equal("B", d.DragPayload.Label);

        // Over the other group's strip: nothing takes it.
        d.InjectMouseMove(CentreOf(other.GetTab(0)!));
        Assert.Null(d.DropTarget);

        // Over the bottom strip, left of Y's middle: between X and Y.
        Rect y = bottom.GetTab(1)!.ScreenBounds;
        d.InjectMouseMove(new Float2(y.X + 10.0f, y.Y + 10.0f));
        Assert.Same(bottom, d.DropTarget);
        Assert.Equal(1, bottom.DropIndex);
        d.InjectMouseUp(new Float2(y.X + 10.0f, y.Y + 10.0f), MouseButton.Left);
        Assert.Equal(1, top.TabCount);
        Assert.Equal(3, bottom.TabCount);

        // The tab itself moved.
        Assert.Same(b, bottom.GetTab(1));
        Assert.Same(b, bottom.SelectedTab);
        Assert.Equal(-1, bottom.DropIndex);
    }

    [Fact]
    public void InAGroupsStripATabDroppedBackIntoItReordersItNotReorderableItsStripDoesNotTakeIt()
    {
        SceneRoot root = MakeRoot();
        TabBar top = BarAt(root, 10.0f, "docs");
        Tab a = AddSizedTab(top, "A");
        _ = AddSizedTab(top, "B");
        Tab c = AddSizedTab(top, "C");
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;

        // A along the strip past C's middle: no slide on the way, then last at the drop.
        Float2 start = CentreOf(a);
        d.InjectMouseDown(start, MouseButton.Left);
        Rect cr = c.ScreenBounds;
        Float2 end = new Float2((cr.X + cr.Width) - 4.0f, start.Y);
        d.InjectMouseMove(new Float2(start.X + 10.0f, start.Y));
        Assert.True(d.IsDragging);
        d.InjectMouseMove(end);

        // Nothing slid.
        Assert.Same(a, top.GetTab(0));
        Assert.Same(top, d.DropTarget);
        Assert.Equal(3, top.DropIndex);
        d.InjectMouseUp(end, MouseButton.Left);
        Assert.Same(a, top.GetTab(2));
        Assert.Same(a, top.SelectedTab);

        top.Reorderable = false;
        Float2 again = CentreOf(a);
        d.InjectMouseDown(again, MouseButton.Left);
        d.InjectMouseMove(new Float2(again.X - 10.0f, again.Y));

        // Its group still takes it elsewhere.
        Assert.True(d.IsDragging);
        d.InjectMouseMove(CentreOf(top.GetTab(0)!));
        Assert.NotSame(top, d.DropTarget);
        d.InjectMouseUp(CentreOf(top.GetTab(0)!), MouseButton.Left);
        Assert.Same(a, top.GetTab(2));
    }

    [Fact]
    public void AnOwnerAnswersATabOfferedToAStripARefusalWithItsReasonOrPassedOnAndTakesADroppedOneOver()
    {
        SceneRoot root = MakeRoot();
        TabBar top = BarAt(root, 10.0f, "docs");
        TabBar bottom = BarAt(root, 150.0f, "docs");
        Tab a = AddSizedTab(top, "A");
        _ = AddSizedTab(top, "B");
        _ = AddSizedTab(bottom, "X");
        _ = AddSizedTab(bottom, "Y");
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        bool refuse = true;
        Tab? offered = null;
        bottom.SetOnTabOffered((query, tab, index) =>
        {
            offered = tab;
            if (refuse)
            {
                query.Refuse("no room");
            }
            else
            {
                query.Reason = $"to {index}";
            }
        });

        Tab? taken = null;
        int takenAt = -1;
        bottom.SetTabTaker((tab, index) =>
        {
            taken = tab;
            takenAt = index;
        });

        Float2 start = CentreOf(a);
        d.InjectMouseDown(start, MouseButton.Left);
        d.InjectMouseMove(new Float2(start.X, start.Y + 60.0f));
        Assert.True(d.IsDragging);
        Rect y = bottom.GetTab(1)!.ScreenBounds;
        Float2 at = new Float2(y.X + 10.0f, y.Y + 10.0f);
        d.InjectMouseMove(at);
        Assert.Same(a, offered);
        Assert.Null(d.DropTarget);
        Assert.Equal("no room", d.DropReason);

        // No mark where it may not go.
        Assert.Equal(-1, bottom.DropIndex);

        refuse = false;
        d.InjectMouseMove(new Float2(at.X + 1.0f, at.Y));
        Assert.Same(bottom, d.DropTarget);
        Assert.Equal("to 1", d.DropReason);
        Assert.Equal(1, bottom.DropIndex);
        d.InjectMouseUp(new Float2(at.X + 1.0f, at.Y), MouseButton.Left);
        Assert.Same(a, taken);
        Assert.Equal(1, takenAt);

        // The bar moved nothing.
        Assert.Equal(2, top.TabCount);
        Assert.Equal(2, bottom.TabCount);
        Assert.Equal(-1, bottom.DropIndex);

        // Passed on (its effect set back to none): no mark, and what holds the strip is asked.
        bool askedAbove = false;
        bottom.SetOnTabOffered((query, tab, index) => query.Effect = DropEffect.None);
        root.SetOnDragQuery(query =>
        {
            askedAbove = true;
            query.Accept(DropEffect.Move);
        });

        Float2 b = CentreOf(top.GetTab(1)!);
        d.InjectMouseDown(b, MouseButton.Left);
        d.InjectMouseMove(new Float2(b.X, b.Y + 60.0f));
        Assert.True(d.IsDragging);
        d.InjectMouseMove(at);
        Assert.True(askedAbove);
        Assert.Same(root, d.DropTarget);
        Assert.Equal(-1, bottom.DropIndex);
        d.InjectKeyDown((uint)KeyCode.Escape);
    }

    [Fact]
    public void ATornTabsGhostIsTheTabHeldWhereItWasGrabbedItsBarHearsItTornAndTheDragOverAHiddenTabIsNoPlace()
    {
        SceneRoot root = MakeRoot();
        TabBar top = BarAt(root, 10.0f, "docs");
        _ = AddSizedTab(top, "A");
        Tab b = AddSizedTab(top, "B");
        Tab c = AddSizedTab(top, "C");
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        List<string> heard = [];
        top.SetOnTabTorn((tab, torn) => heard.Add($"{tab.Text} {(torn ? "torn" : "back")}"));

        Rect from = b.ScreenBounds;
        Float2 press = new Float2(from.X + 7.0f, from.Y + 5.0f);
        d.InjectMouseDown(press, MouseButton.Left);
        Float2 outside = new Float2(press.X + 3.0f, press.Y + 60.0f);
        d.InjectMouseMove(outside);
        Assert.True(d.IsDragging);
        Assert.Single(heard);
        Assert.Equal("B torn", heard[0]);

        DragPreview? ghost = d.DragPreview as DragPreview;
        Assert.NotNull(ghost);
        Assert.True(ghost.HasClass("tab"));
        Assert.Equal("B", ghost.Text);
        root.UpdateLayout();
        Assert.True(Near(ghost.Size.X, from.Width));
        Assert.True(Near(ghost.Size.Y, from.Height));
        Rect held = ghost.ScreenBounds;

        // The press's place on it, under the pointer.
        Assert.True(Near(held.X, outside.X - 7.0f));
        Assert.True(Near(held.Y, outside.Y - 5.0f));

        // Hidden (as an owner may while it is torn): counted, but no place of its own. Left of C's
        // middle is before C (2), past the hidden B.
        b.Displayed = false;
        root.UpdateLayout();
        Rect cr = c.ScreenBounds;
        d.InjectMouseMove(new Float2(cr.X + 3.0f, cr.Y + 5.0f));
        Assert.Equal(2, top.DropIndex);
        d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(d.IsDragging);
        Assert.Equal(2, heard.Count);
        Assert.Equal("B back", heard[1]);
    }

    [Fact]
    public void TheBarATabWasTornFromHearsHowItsDragEndedCancelledOrLetGoOutsideTheWindow()
    {
        SceneRoot root = MakeRoot();
        TabBar top = BarAt(root, 10.0f, "docs");
        _ = AddSizedTab(top, "A");
        Tab b = AddSizedTab(top, "B");
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        int ends = 0;
        DragResult last = default;
        Tab? whose = null;
        top.SetOnTabDragEnded((tab, result) =>
        {
            ends++;
            last = result;
            whose = tab;
        });

        Rect from = b.ScreenBounds;
        Float2 press = new Float2(from.X + 7.0f, from.Y + 5.0f);
        d.InjectMouseDown(press, MouseButton.Left);
        d.InjectMouseMove(new Float2(press.X, press.Y + 60.0f));
        Assert.True(d.IsDragging);
        d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Equal(1, ends);
        Assert.Same(b, whose);
        Assert.True(last.Cancelled);
        Assert.False(last.Outside);

        d.InjectMouseDown(press, MouseButton.Left);
        d.InjectMouseMove(new Float2(press.X, press.Y + 60.0f));

        // Past the root's edge.
        d.InjectMouseMove(new Float2(-40.0f, press.Y));
        d.InjectMouseUp(new Float2(-40.0f, press.Y), MouseButton.Left);
        Assert.Equal(2, ends);
        Assert.True(last.Outside);
        Assert.Null(last.Target);
    }

    [Fact]
    public void ATabOfAGroupIsPickedUpFromTheKeyboardAndDroppedOnAStripsTabItIsMovedTo()
    {
        SceneRoot root = MakeRoot();
        TabBar top = BarAt(root, 10.0f, "docs");
        TabBar bottom = BarAt(root, 150.0f, "docs");
        TabBar alone = BarAt(root, 250.0f, string.Empty);
        Tab a = AddSizedTab(top, "A");
        _ = AddSizedTab(top, "B");
        _ = AddSizedTab(bottom, "X");
        Tab y = AddSizedTab(bottom, "Y");
        Tab t = AddSizedTab(alone, "T");
        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        t.RequestFocus();

        // A strip of no group: nowhere for it to go.
        Assert.False(d.PickDrag());

        a.RequestFocus();
        Assert.True(d.PickDrag());
        Assert.True(d.IsKeyboardDrag);
        Assert.Equal("gui/tab", d.DragPayload.Type);

        // The focus moves as ever; the strip asked is the focused tab's.
        y.RequestFocus();
        Assert.Same(bottom, d.DropTarget);
        d.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(d.IsDragging);
        Assert.Equal(1, top.TabCount);
        Assert.Equal(3, bottom.TabCount);
        Assert.True(bottom.IndexOf(a) >= 1);
    }

    [Fact]
    public void ATabTornOutOfOneTabViewAndDroppedOnAnotherOfItsGroupBringsItsPage()
    {
        SceneRoot root = MakeRoot();
        TabView left = new TabView();
        TabView right = new TabView();
        PlaceView(left, 10.0f, 100.0f);
        PlaceView(right, 160.0f, 100.0f);
        root.AddChild(left);
        root.AddChild(right);
        TabView[] views = [left, right];
        foreach (TabView v in views)
        {
            v.Reorderable = true;
            v.Group = "docs";
        }

        _ = left.AddPage("One");
        TabPage two = left.AddPage("Two");
        two.AddChild(new Label());
        _ = right.AddPage("Three");
        foreach (TabView v in views)
        {
            SizeTabs(v);
        }

        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;

        Float2 start = CentreOf(left.Bar.GetTab(1)!);
        d.InjectMouseDown(start, MouseButton.Left);
        d.InjectMouseMove(new Float2(start.X, start.Y + 80.0f));
        Assert.True(d.IsDragging);
        Rect three = right.Bar.GetTab(0)!.ScreenBounds;

        // After Three.
        d.InjectMouseMove(new Float2((three.X + three.Width) - 5.0f, three.Y + 10.0f));
        Assert.Equal(1, right.Bar.DropIndex);
        d.InjectMouseUp(new Float2((three.X + three.Width) - 5.0f, three.Y + 10.0f),
            MouseButton.Left);

        Assert.Equal(1, left.PageCount);
        Assert.Equal(2, right.PageCount);

        // The page itself, what it holds with it.
        Assert.Same(two, right.GetPage(1));
        Assert.Equal(1, two.ChildCount);
        Assert.Same(two, right.SelectedPage);
        Assert.Equal("Two", right.Bar.GetTab(1)!.Text);
    }

    [Fact]
    public void ATornOutTabDroppedOnAnotherViewsPageAreaNotItsStripGoesLastThere()
    {
        SceneRoot root = MakeRoot();
        TabView left = new TabView();
        TabView right = new TabView();
        PlaceView(left, 10.0f, 120.0f);
        PlaceView(right, 160.0f, 120.0f);
        root.AddChild(left);
        root.AddChild(right);
        TabView[] views = [left, right];
        foreach (TabView v in views)
        {
            v.Reorderable = true;
            v.Group = "docs";
        }

        _ = left.AddPage("One");
        TabPage two = left.AddPage("Two");
        _ = right.AddPage("Three");
        foreach (TabView v in views)
        {
            SizeTabs(v);
        }

        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        Float2 start = CentreOf(left.Bar.GetTab(1)!);
        d.InjectMouseDown(start, MouseButton.Left);
        d.InjectMouseMove(new Float2(start.X, start.Y + 80.0f));
        Assert.True(d.IsDragging);

        // The middle of the right view's page.
        d.InjectMouseMove(new Float2(200.0f, 240.0f));
        Assert.Same(right, d.DropTarget);
        Assert.Equal(1, right.Bar.DropIndex);
        d.InjectMouseUp(new Float2(200.0f, 240.0f), MouseButton.Left);
        Assert.Equal(2, right.PageCount);
        Assert.Same(two, right.GetPage(1));
    }

    [Fact]
    public void APageAskedForBeforeItIsThereWaitsTheFirstIsNotShownNorBuiltOnTheWayAPageMovedIsReported()
    {
        SceneRoot root = MakeRoot();
        TabView view = new TabView();
        root.AddChild(view);
        int built = 0;

        // The second, which is not there yet.
        view.SelectedIndex = 1;
        TabPage first = new TabPage();
        first.SetContentFactory(page => built++);
        view.AddPage(first);

        // Waiting, the first not selected meanwhile.
        Assert.Equal(-1, view.SelectedIndex);
        Assert.Equal(0, built);

        TabPage second = new TabPage();
        second.SetContentFactory(page => built += 10);
        view.AddPage(second);
        Assert.Equal(1, view.SelectedIndex);

        // The second alone shown, and built.
        Assert.Equal(10, built);

        int movedTo = -1;
        view.SetOnPageMoved(to => movedTo = to);
        view.Bar.MoveTab(1, 0);
        Assert.Equal(0, movedTo);
        Assert.Same(second, view.GetPage(0));
    }

    [Fact]
    public void PagesPairWithTabsOnlyTheSelectedOneShowsHiddenOnesStayAliveCtrlTabFromInsideAPage()
    {
        SceneRoot root = MakeRoot();
        TabView view = new TabView();
        view.EditLayoutStyle(s => s.Height = LayoutLength.Px(200.0f));
        root.AddChild(view);
        TabPage first = view.AddPage("First");
        TabPage second = view.AddPage("Second");
        TextField field = new TextField();
        second.AddChild(field);
        SizeTabs(view);
        root.UpdateLayout();

        Assert.Equal(2, view.PageCount);
        Assert.Equal("Second", view.Bar.GetTab(1)!.Text);
        Assert.Same(view.Bar.GetTab(0), first.Tab);
        Assert.True(first.Displayed);
        Assert.False(second.Displayed);

        // A page fills what the bar leaves.
        Assert.True(first.Size.Y > 100.0f);

        // Its tab follows it.
        second.Title = "Renamed";
        Assert.Equal("Renamed", view.Bar.GetTab(1)!.Text);

        int changes = 0;
        _ = view.AddEventListener(EventType.Changed, e => changes++);
        EventDispatcher d = root.EventDispatcher;
        Press(d, CentreOf(view.Bar.GetTab(1)!));
        Assert.Equal(1, view.SelectedIndex);
        Assert.Equal(1, changes);
        Assert.False(first.Displayed);
        Assert.True(second.Displayed);

        // Kept alive.
        Assert.NotNull(first.Parent);

        // Ctrl+Tab with the focus in a page.
        field.RequestFocus();
        d.InjectKeyDown((uint)KeyCode.Tab, Events.KeyModCtrl);
        Assert.Equal(0, view.SelectedIndex);
        Assert.Equal(2, changes);
    }
}
