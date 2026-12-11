using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.GUI.Tests;

/// Menus: opening at a position as a popup, activating an item (runs the action and closes), and
/// dismissal (outside click / Escape) through the dispatcher's popups; separators, checkable items
/// and submenus, the safe area toward an open submenu, one row lit at a time, scrolling when taller
/// than the window.
///
/// ALL THIRTY CASES OF THE BEEF SUITE.
public class MenuTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// The centre of `node` on the screen.
    private static Float2 Centre(Node node)
    {
        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    /// Whether `node` or one inside it is a menu item reading `text`.
    private static bool HasItemNamed(Node node, string text)
    {
        if ((node is MenuItem item) && (item.Text == text))
        {
            return true;
        }

        for (int i = 0; i < node.ChildCount; ++i)
        {
            Node? child = node.GetChildAt(i);
            if ((child != null) && HasItemNamed(child, text))
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void SizesToItsItems()
    {
        Menu menu = new Menu();
        menu.SetWidth(140.0f);
        menu.SetItemHeight(25.0f);
        _ = menu.AddItem("Cut", () => { });
        _ = menu.AddItem("Copy", () => { });
        _ = menu.AddItem("Paste", () => { });

        Assert.Equal(3, menu.ItemCount);
        Assert.True(Near(menu.Size.X, 140.0f));

        // 3 * 25.
        Assert.True(Near(menu.Size.Y, 75.0f));
    }

    [Fact]
    public void OpenShowsItAsTheDispatcherPopupAtTheGivenPosition()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget anchor = new UIWidget
        {
            Size = new Float2(10.0f, 10.0f),
        };

        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("One", () => { });
        _ = menu.AddItem("Two", () => { });

        menu.Open(anchor, new Float2(100.0f, 80.0f));
        Assert.True(menu.IsOpen);
        Assert.Same(menu, d.TopPopup);
        Assert.True(Near(menu.Position.X, 100.0f));
        Assert.True(Near(menu.Position.Y, 80.0f));

        // A popup of what opened it.
        Assert.Same(anchor, menu.Parent);
    }

    [Fact]
    public void ActivatingAnItemRunsItsActionAndCloses()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        int cut = 0;
        int paste = 0;
        Menu menu = new Menu();
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("Cut", () => ++cut);
        _ = menu.AddItem("Paste", () => ++paste);
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // Item 1 (Paste) spans y in [50 + 26, 50 + 52) = [76, 102); click it.
        _ = d.InjectMouseDown(new Float2(60.0f, 88.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(60.0f, 88.0f), MouseButton.Left);
        Assert.Equal(1, paste);
        Assert.Equal(0, cut);
        Assert.False(menu.IsOpen);
        Assert.Equal(0, d.PopupCount);

        // Removed from the tree.
        Assert.Null(menu.Parent);
    }

    [Fact]
    public void AnItemWhoseActionLetsGoOfItsMenuAndWhatHeldItOutlivesTheAction()
    {
        // The menu's only owner is let go by its item's own action, as a dock float's Move to menu
        // is when the move ends the float. THE BEEF RELEASED THE LAST REFERENCE HERE and the menu
        // was freed inside the action; this port lets the local go instead, so what the case still
        // checks is that the activate path touches nothing of the menu's after the action ran.
        Menu? menu = new Menu();
        int ran = 0;
        MenuItem item = menu.AddItem("End", () =>
        {
            ++ran;
            menu = null;
        });

        Assert.True(item.HandleActivate());
        Assert.Equal(1, ran);
        Assert.Null(menu);
    }

    [Fact]
    public void OutsideClickAndEscapeDismissIt()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        _ = menu.AddItem("One", () => { });
        menu.Open(anchor, new Float2(50.0f, 50.0f));
        Assert.True(menu.IsOpen);

        // Outside.
        _ = d.InjectMouseDown(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.False(menu.IsOpen);

        // Reopen and dismiss with Escape.
        menu.Open(anchor, new Float2(50.0f, 50.0f));
        Assert.True(menu.IsOpen);
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(menu.IsOpen);
    }

    [Fact]
    public void AnOutsideClickDismissesEvenWhenTheOpenerCoversTheClickPoint()
    {
        // Regression: the context menu was opened with the full-window panel as its popup owner, so
        // clicks anywhere on the panel counted as "on the owner" and never dismissed. A menu has no
        // persistent owner: any press outside the menu itself must close it.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget panel = new UIWidget
        {
            // Covers the whole area (like the sandbox panel).
            Size = new Float2(400.0f, 400.0f),
        };

        root.AddChild(panel);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("One", () => { });
        menu.Open(panel, new Float2(50.0f, 50.0f));
        Assert.True(menu.IsOpen);

        // Left-click on the panel, well away from the menu: dismissed.
        _ = d.InjectMouseDown(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.False(menu.IsOpen);
        Assert.Equal(0, d.PopupCount);
    }

    [Fact]
    public void CanBeReopenedAfterBeingDismissed()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget panel = new UIWidget
        {
            Size = new Float2(400.0f, 400.0f),
        };

        root.AddChild(panel);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        _ = menu.AddItem("One", () => { });

        menu.Open(panel, new Float2(40.0f, 40.0f));
        Assert.True(menu.IsOpen);

        // Dismiss.
        _ = d.InjectMouseDown(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.False(menu.IsOpen);

        // Reopen at a new position: must work and re-register as the popup.
        menu.Open(panel, new Float2(120.0f, 90.0f));
        Assert.True(menu.IsOpen);
        Assert.Same(menu, d.TopPopup);

        // A popup of what opened it.
        Assert.Same(panel, menu.Parent);
        Assert.True(Near(menu.Position.X, 120.0f));
    }

    // ===================== Depth: separators / checkable / submenus =====================

    [Fact]
    public void SeparatorsAreNonSelectableRowsThatAddHeight()
    {
        Menu menu = new Menu();
        menu.SetWidth(140.0f);
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("Open", () => { });
        menu.AddSeparator();
        _ = menu.AddItem("Quit", () => { });

        Assert.Equal(3, menu.RowCount);

        // The separator is not counted as an item.
        Assert.Equal(2, menu.ItemCount);

        // item + separator + item.
        Assert.True(Near(menu.Size.Y, 26.0f + 9.0f + 26.0f));
    }

    [Fact]
    public void ACheckableItemTogglesCallsItsCallbackAndClosesTheMenu()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        bool state = false;
        int toggles = 0;
        Menu menu = new Menu();
        menu.SetItemHeight(26.0f);
        MenuItem check = menu.AddCheckItem("Bold", false, on =>
        {
            state = on;
            ++toggles;
        });

        menu.Open(anchor, new Float2(50.0f, 50.0f));

        Assert.False(check.Checked);

        // Row 0 spans y in [50, 76); click it.
        _ = d.InjectMouseDown(new Float2(60.0f, 60.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(60.0f, 60.0f), MouseButton.Left);
        Assert.True(check.Checked);
        Assert.True(state);
        Assert.Equal(1, toggles);

        // Menus close on activation.
        Assert.False(menu.IsOpen);
    }

    [Fact]
    public void ASubmenuOpensToTheRightOfItsItemOnHover()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("Top", () => { });
        Menu sub = menu.AddSubMenu("More");
        _ = sub.AddItem("Deep", () => { });
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        Assert.Null(menu.CurrentSubMenu);

        // Hover the "More" row (row 1: y in [76, 102)).
        _ = d.InjectMouseMove(new Float2(60.0f, 88.0f));
        Assert.Same(sub, menu.CurrentSubMenu);
        Assert.True(sub.IsOpen);

        // A popup of its item, in the menu.
        Assert.Same(menu, sub.Parent!.Parent);

        // menu.x(50) + menu.width(160), and menu.y(50) + item.y(26).
        Assert.True(Near(sub.Position.X, 210.0f));
        Assert.True(Near(sub.Position.Y, 76.0f));
    }

    /// A submenu whose owner lists its rows as it opens (the files or levels it offers) drops the
    /// rows it showed last time and shows the ones it adds then.
    [Fact]
    public void ASubmenuThatEmptiesItselfAsItOpensShowsTheRowsItAddsThen()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("Top", () => { });
        Menu sub = menu.AddSubMenu("Levels");
        _ = sub.AddItem("Stale", () => { });
        Menu nested = sub.AddSubMenu("Nested");
        _ = nested.AddItem("Gone", () => { });
        int listed = 2;

        // The row picked, held where an item's action (made in the opening callback) reaches it.
        List<int> picked = [];
        sub.SetOnOpening(opening =>
        {
            opening.ClearItems();
            for (int i = 0; i < listed; i++)
            {
                int index = i;
                _ = opening.AddItem((i == 0) ? "Low" : "High", () => picked.Add(index));
            }
        });

        // Before it opens: what it was built with.
        Assert.Equal(2, sub.RowCount);

        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // The "Levels" row opens the submenu.
        _ = d.InjectMouseMove(new Float2(60.0f, 88.0f));
        Assert.True(sub.IsOpen);
        Assert.Equal(2, sub.RowCount);
        Assert.Equal(2, sub.ItemCount);
        Assert.False(HasItemNamed(sub, "Stale"));
        Assert.True(HasItemNamed(sub, "High"));

        // Two rows, sized to them.
        Assert.True(Near(sub.Size.Y, 52.0f));

        // The submenu's second row (High) is at its y + 26.
        Float2 high = new Float2(sub.Position.X + 10.0f, sub.Position.Y + 39.0f);
        _ = d.InjectMouseMove(high);
        _ = d.InjectMouseDown(high, MouseButton.Left);
        _ = d.InjectMouseUp(high, MouseButton.Left);
        Assert.Single(picked);
        Assert.Equal(1, picked[0]);
        Assert.False(menu.IsOpen);

        // The list shrank while the menu was closed.
        listed = 1;
        menu.Open(anchor, new Float2(50.0f, 50.0f));
        _ = d.InjectMouseMove(new Float2(60.0f, 88.0f));
        Assert.True(sub.IsOpen);
        Assert.Equal(1, sub.RowCount);
        Assert.True(Near(sub.Size.Y, 26.0f));
    }

    [Fact]
    public void HoveringADifferentRowClosesTheOpenSubmenu()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);

        // Row 0.
        _ = menu.AddItem("Top", () => { });

        // Row 1.
        Menu sub = menu.AddSubMenu("More");
        _ = sub.AddItem("Deep", () => { });
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // Open submenu (hover "More").
        _ = d.InjectMouseMove(new Float2(60.0f, 88.0f));
        Assert.Same(sub, menu.CurrentSubMenu);

        // Hover "Top" (row 0).
        _ = d.InjectMouseMove(new Float2(60.0f, 60.0f));
        Assert.Null(menu.CurrentSubMenu);

        // Submenu removed from the tree.
        Assert.Null(sub.Parent);
    }

    [Fact]
    public void ClickingInsideAnOpenSubmenuDoesNotDismissActivatingClosesTheWholeChain()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        int deep = 0;
        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("Top", () => { });
        Menu sub = menu.AddSubMenu("More");

        // A width of its own: with no font here it would measure narrow.
        sub.SetWidth(160.0f);
        _ = sub.AddItem("Deep", () => ++deep);
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // Open submenu.
        _ = d.InjectMouseMove(new Float2(60.0f, 88.0f));
        Assert.True(sub.IsOpen);

        // The submenu sits at x in [210, 370], its "Deep" row at y in [76, 102). A press there is
        // inside the chain, so the root menu must stay open (the popup 'contains' predicate).
        _ = d.InjectMouseDown(new Float2(260.0f, 88.0f), MouseButton.Left);
        Assert.True(menu.IsOpen);
        _ = d.InjectMouseUp(new Float2(260.0f, 88.0f), MouseButton.Left);
        Assert.Equal(1, deep);

        // The whole chain closed.
        Assert.False(menu.IsOpen);
        Assert.Null(menu.Parent);
        Assert.Null(sub.Parent);
        Assert.Equal(0, d.PopupCount);
    }

    [Fact]
    public void AnOutsideClickDismissesTheWholeOpenSubmenuChain()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        Menu sub = menu.AddSubMenu("More");
        _ = sub.AddItem("Deep", () => { });
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // "More" is row 0 (y in [50,76)): open sub.
        _ = d.InjectMouseMove(new Float2(60.0f, 60.0f));
        Assert.True(sub.IsOpen);

        // Outside everything.
        _ = d.InjectMouseDown(new Float2(500.0f, 500.0f), MouseButton.Left);
        Assert.False(menu.IsOpen);
        Assert.Null(menu.Parent);
        Assert.Null(sub.Parent);
        Assert.Equal(0, d.PopupCount);
    }

    [Fact]
    public void ASubmenuStaysOpenWhileThePointerHeadsForItAcrossAnotherRowThenGivesWay()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;
        Menu menu = new Menu();

        // Widths of their own: with no font here they would measure narrow.
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        Menu sub = menu.AddSubMenu("More");
        sub.SetWidth(160.0f);
        _ = sub.AddItem("A", () => { });
        _ = sub.AddItem("B", () => { });
        _ = sub.AddItem("C", () => { });
        MenuItem next = menu.AddItem("Next", () => { });
        _ = menu.AddItem("Last", () => { });

        // Rows at y 50, 76, 102; 160 wide.
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // On "More": its submenu opens at x 210, y 50.
        _ = d.InjectMouseMove(new Float2(100.0f, 60.0f));
        Assert.True(sub.IsOpen);
        MenuItem? more = sub.Parent as MenuItem;
        Assert.NotNull(more);
        _ = d.InjectMouseMove(new Float2(150.0f, 70.0f));

        // Down and right toward the submenu, over "Next": the submenu stays, and only "More" is
        // lit.
        _ = d.InjectMouseMove(new Float2(190.0f, 80.0f));
        Assert.True(sub.IsOpen);
        Assert.True(more.IsLit);
        Assert.False(next.IsLit);

        // Resting on "Next" a moment: it takes over.
        for (int i = 0; i < 5; ++i)
        {
            root.Context.Update(SceneFixtures.Seconds(0.1));
        }

        Assert.False(sub.IsOpen);
        Assert.True(next.IsLit);
        Assert.False(more.IsLit);

        // Straight down, away from it: the submenu closes at once.
        _ = d.InjectMouseMove(new Float2(100.0f, 60.0f));
        Assert.True(sub.IsOpen);

        // Onto "Last", heading away.
        _ = d.InjectMouseMove(new Float2(100.0f, 110.0f));
        Assert.False(sub.IsOpen);
    }

    [Fact]
    public void OneRowIsLitAtATimeThePointerAndTheKeysMoveTheSameHighlight()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;
        Menu menu = new Menu();
        menu.SetItemHeight(26.0f);
        MenuItem a = menu.AddItem("A", () => { });
        MenuItem b = menu.AddItem("B", () => { });
        MenuItem c = menu.AddItem("C", () => { });
        menu.AddSeparator();
        MenuItem off = menu.AddItem("Off", () => { });
        off.Enabled = false;
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // A frame: the popup placed.
        root.Context.Update(TimeSpan.Zero);
        MenuItem[] items = [a, b, c, off];
        int Lit()
        {
            int n = 0;
            foreach (MenuItem item in items)
            {
                n += item.IsLit ? 1 : 0;
            }

            return n;
        }

        _ = d.InjectMouseMove(Centre(b));
        Assert.True(b.IsLit);
        Assert.Equal(1, Lit());

        // A key moves on from the pointer's row, the pointer resting where it was: one lit, the
        // keys'.
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(c.IsLit);
        Assert.True(b.Hovered);
        Assert.Equal(1, Lit());

        // Onto the separator, then the disabled item: neither can be lit, and nothing else stays
        // lit.
        Rect cb = c.ScreenBounds;
        Rect ob = off.ScreenBounds;
        Assert.True(ob.Y > cb.Y + cb.Height + 1.0f);
        _ = d.InjectMouseMove(new Float2(
            cb.X + (cb.Width * 0.5f), (cb.Y + cb.Height + ob.Y) * 0.5f));

        Assert.Equal(0, Lit());

        // From none, round to the first.
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(a.IsLit);
        _ = d.InjectMouseMove(Centre(off));
        Assert.Equal(0, Lit());
        _ = d.InjectMouseMove(Centre(a));
        Assert.True(a.IsLit);
        Assert.Equal(1, Lit());
    }

    [Fact]
    public void ASubmenuAddedBeforeItsTitleIsSetAScriptsAddThenTitleNamesItsRow()
    {
        Menu menu = new Menu();
        Menu sub = new Menu();

        // Taken in at once, with no title yet.
        menu.ChildHost.AddChild(sub);
        sub.Title = "Recent";
        Assert.Equal(1, menu.RowCount);
        Assert.True(HasItemNamed(menu, "Recent"));
    }

    [Fact]
    public void TallerThanTheWindowItKeepsToItAndScrollsByWheelArrowAndKey()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget anchor = new UIWidget
        {
            Size = new Float2(10.0f, 10.0f),
        };

        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;
        Menu menu = new Menu();

        // A width of its own: the test points 50 in, and with no font here it measures narrow.
        menu.SetWidth(160.0f);
        menu.SetItemHeight(25.0f);
        for (int i = 0; i < 40; ++i)
        {
            _ = menu.AddItem("Item", () => { });
        }

        menu.Open(anchor, new Float2(20.0f, 20.0f));

        // A frame: the popup placed.
        root.Context.Update(TimeSpan.Zero);
        Assert.True(d.IsPopupOpen(menu));
        Assert.True(menu.Scrolls);
        Assert.True(menu.Size.Y <= 300.0f);
        Float2 at = menu.ConvertToWorldSpace(new Float2(0.0f, 0.0f));
        Assert.True(at.Y >= 0.0f);

        // Kept to the window.
        Assert.True(at.Y + menu.Size.Y <= 300.0f + 0.5f);
        Assert.True(Near(menu.ItemScroll, 0.0f));

        // The wheel, over its items.
        Float2 middle = menu.ConvertToWorldSpace(new Float2(50.0f, menu.Size.Y * 0.5f));
        _ = d.InjectMouseWheel(middle, new Float2(0.0f, -2.0f));
        Assert.True(menu.ItemScroll > 0.0f);
        float wheeled = menu.ItemScroll;

        // The pointer resting on the down arrow, half a second.
        Float2 bottom = menu.ConvertToWorldSpace(new Float2(50.0f, menu.Size.Y - 4.0f));
        _ = d.InjectMouseMove(bottom);
        root.Context.Update(SceneFixtures.Seconds(0.25));
        root.Context.Update(SceneFixtures.Seconds(0.25));
        Assert.True(menu.ItemScroll > wheeled + 100.0f);

        // Off it: it stops.
        _ = d.InjectMouseMove(new Float2(390.0f, 290.0f));
        float rested = menu.ItemScroll;
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(menu.ItemScroll, rested));

        // The keys: up from no item goes round to the last, which scrolls into view at the end.
        menu.RequestFocus();
        _ = d.InjectKeyDown((uint)KeyCode.Up);
        float end = (40.0f * 25.0f) - (menu.Size.Y - 32.0f);
        Assert.True(Near(menu.ItemScroll, end));

        // Round to the first.
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(Near(menu.ItemScroll, 0.0f));
    }

    [Fact]
    public void OpeningOneInAScrolledPageLeavesThePageWhereItWas()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;

        // A page that scrolls, a button half way down it, the button's menu inside it (a script's).
        UIWidget page = new UIWidget
        {
            // Shorter than the window, as a page under a header is.
            Size = new Float2(400.0f, 200.0f),
        };

        page.EditLayoutStyle(s =>
        {
            s.OverflowY = Overflow.Auto;
            s.Direction = FlexDirection.Column;
        });

        root.AddChild(page);
        UIWidget spacer = new UIWidget();
        spacer.EditLayoutStyle(s =>
        {
            s.Height = LayoutLength.Px(1000.0f);
            s.Shrink = 0.0f;
        });

        page.AddChild(spacer);
        UIWidget button = new UIWidget();
        button.EditLayoutStyle(s =>
        {
            s.Height = LayoutLength.Px(30.0f);
            s.Shrink = 0.0f;
        });

        page.AddChild(button);
        UIWidget tail = new UIWidget();
        tail.EditLayoutStyle(s =>
        {
            s.Height = LayoutLength.Px(1000.0f);
            s.Shrink = 0.0f;
        });

        page.AddChild(tail);
        Menu menu = new Menu();
        button.AddChild(menu);
        for (int i = 0; i < 60; ++i)
        {
            _ = menu.AddItem("Item", () => { });
        }

        _ = root.UpdateLayout();

        // The button in view.
        page.ScrollOffset = new Float2(0.0f, 900.0f);
        _ = root.UpdateLayout();
        float scrolled = page.ScrollOffset.Y;
        for (int round = 0; round < 3; ++round)
        {
            Assert.True(menu.OpenAtPoint(10.0f, 140.0f), $"round {round}");

            // Focus goes into it, as from the keys.
            menu.FocusFirstItem();
            root.Context.Update(TimeSpan.Zero);

            // A popup is not the page's to scroll to.
            Assert.True(Near(page.ScrollOffset.Y, scrolled), $"round {round}");
            _ = d.InjectKeyDown((uint)KeyCode.Escape);
            root.Context.Update(TimeSpan.Zero);
        }
    }

    [Fact]
    public void AMenuBarWhoseWidthAtAScaleDoesNotLandOnTheDeviceGridSettlesNoLayoutEveryFrame()
    {
        SceneRoot root = SceneFixtures.NewScene();

        // Its buttons' widths snap to the grid at a fraction of a unit.
        root.DisplayScale = 1.3f;
        root.ViewportSize = new Float2(520.0f, 390.0f);
        UIWidget host = new UIWidget();
        host.EditLayoutStyle(s => s.Kind = Display.Stack);
        host.Size = new Float2(300.0f, 40.0f);
        root.AddChild(host);
        MenuBar bar = new MenuBar
        {
            Size = new Float2(290.0f, 28.0f),
        };

        _ = bar.AddMenu("File");
        _ = bar.AddMenu("Edit");
        host.AddChild(bar);
        for (int i = 0; i < 4; ++i)
        {
            _ = root.UpdateLayout();
        }

        // Laid out again on its own (its text changed, a font came): it settles, rather than sizing
        // itself back to the fraction and asking for another pass, each pass.
        bar.RequestLayout();
        for (int i = 0; i < 4; ++i)
        {
            _ = root.UpdateLayout();
        }

        Assert.False(root.IsLayoutDirty);
        Assert.False(root.HasLayoutDirtyDescendant);
        Assert.False(bar.IsLayoutDirty);
    }

    [Fact]
    public void InMarkupItemsSeparatorsAndNestedMenusAnItemReportsActivate()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? page = loader.LoadFromString(
            "<Panel width=\"600\" height=\"400\">\n"
            + "    <Label id=\"target\" text=\"Right-click me\" width=\"200\" height=\"40\""
            + " context-menu=\"ctx\"/>\n"
            + "    <Menu id=\"ctx\">\n"
            + "        <MenuItem id=\"cut\" text=\"Cut\" shortcut=\"Ctrl+X\"/>\n"
            + "        <MenuItem id=\"grid\" text=\"Show grid\" checkable=\"true\""
            + " checked=\"true\"/>\n"
            + "        <MenuSeparator/>\n"
            + "        <Menu text=\"More\">\n"
            + "            <MenuItem id=\"rename\" text=\"Rename\"/>\n"
            + "        </Menu>\n"
            + "    </Menu>\n"
            + "</Panel>");

        Assert.NotNull(page);
        root.AddChild(page);
        _ = root.UpdateLayout();

        Menu? menu = page.GetChildAt(1) as Menu;
        Assert.NotNull(menu);

        // Waits in the page, unseen.
        Assert.False(menu.Displayed);

        // cut, grid, the separator, More.
        Assert.Equal(4, menu.RowCount);
        Assert.Equal(3, menu.ItemCount);
        MenuItem? cut = menu.GetChildAt(0) as MenuItem;
        Assert.NotNull(cut);
        Assert.Equal("Cut", cut.Text);
        Assert.Equal("Ctrl+X", cut.Shortcut);
        MenuItem? grid = menu.GetChildAt(1) as MenuItem;
        Assert.NotNull(grid);
        Assert.True(grid.Checkable);
        Assert.True(grid.Checked);

        // A context menu asked for over the label opens it at the pointer.
        int activations = 0;
        _ = cut.AddEventListener(EventType.ItemActivate, _ => ++activations);

        // It bubbles through the menu to what opened it, and on up: one listener hears every item.
        Node? heardFrom = null;
        _ = page.AddEventListener(EventType.ItemActivate, e => heardFrom = e.Target);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(new Float2(50.0f, 20.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(50.0f, 20.0f), MouseButton.Right);
        Assert.True(menu.IsOpen);
        Assert.True(menu.Displayed);
        _ = root.UpdateLayout();
        Rect at = cut.ScreenBounds;
        _ = d.InjectMouseMove(new Float2(at.X + 10.0f, at.Y + (at.Height * 0.5f)));
        _ = d.InjectMouseDown(
            new Float2(at.X + 10.0f, at.Y + (at.Height * 0.5f)), MouseButton.Left);

        _ = d.InjectMouseUp(new Float2(at.X + 10.0f, at.Y + (at.Height * 0.5f)), MouseButton.Left);
        Assert.Equal(1, activations);
        Assert.Same(cut, heardFrom);
        Assert.False(menu.IsOpen);

        // Closed, it left the page; the label keeps it, and it opens again.
        _ = d.InjectMouseDown(new Float2(50.0f, 20.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(50.0f, 20.0f), MouseButton.Right);
        Assert.True(menu.IsOpen);
    }

    [Fact]
    public void AMenuBarInMarkupHasItsMenusForChildrenEachAButton()
    {
        Node? tree = MarkupFixtures.Load(
            "<MenuBar>\n"
            + "    <Menu text=\"File\"><MenuItem text=\"Open\"/><MenuItem text=\"Save\"/></Menu>\n"
            + "    <Menu text=\"Edit\"><MenuItem text=\"Undo\"/></Menu>\n"
            + "</MenuBar>");

        Assert.NotNull(tree);
        MenuBar? bar = tree as MenuBar;
        Assert.NotNull(bar);
        Assert.Equal(2, bar.MenuCount);
        Assert.Equal("File", bar.ButtonAt(0)!.Text);
        Assert.Equal("Edit", bar.ButtonAt(1)!.Text);
        Assert.Equal(2, bar.MenuAt(0)!.ItemCount);
    }

    [Fact]
    public void AMarkupContextMenuOpensAgainAfterAnItemIsPickedAndAfterAPressOutside()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? page = loader.LoadFromString(
            "<Panel width=\"600\" height=\"400\">\n"
            + "    <Panel width=\"400\" height=\"90\" context-menu=\"ctx\" display=\"stack\">"
            + "<Label text=\"Right-click\" width=\"400\" height=\"90\"/></Panel>\n"
            + "    <Menu id=\"ctx\"><MenuItem text=\"Copy\"/><MenuItem text=\"Paste\"/></Menu>\n"
            + "</Panel>");

        Assert.NotNull(page);
        root.AddChild(page);
        _ = root.UpdateLayout();
        Menu? menu = page.GetChildAt(1) as Menu;
        Assert.NotNull(menu);

        // As the sandbox's script does: a listener up the page takes the bubbling activate.
        _ = page.AddEventListener(EventType.ItemActivate, e => e.Handled = true);
        EventDispatcher d = root.EventDispatcher;
        void RightClick(Float2 at)
        {
            _ = d.InjectMouseMove(at);
            _ = d.InjectMouseDown(at, MouseButton.Right);
            _ = d.InjectMouseUp(at, MouseButton.Right);
            root.Context.Update(SceneFixtures.Frame);
        }

        void Click(Float2 at)
        {
            _ = d.InjectMouseMove(at);
            _ = d.InjectMouseDown(at, MouseButton.Left);
            _ = d.InjectMouseUp(at, MouseButton.Left);
            root.Context.Update(SceneFixtures.Frame);
        }

        RightClick(new Float2(100.0f, 40.0f));
        Assert.True(menu.IsOpen);
        Rect copy = menu.GetChildAt(0)!.ScreenBounds;
        Click(new Float2(copy.X + 10.0f, copy.Y + (copy.Height * 0.5f)));
        Assert.False(menu.IsOpen);

        // The style pass writes the attribute again at every restyle (as the sandbox's does).
        ((UIWidget)page.GetChildAt(0)!).ContextMenuId = "ctx";
        RightClick(new Float2(200.0f, 40.0f));
        Assert.True(menu.IsOpen);
        _ = root.UpdateLayout();
        Assert.True(menu.Displayed);
        Assert.True(menu.Visible);
        Assert.True(menu.Size.X > 20.0f);
        Assert.True(menu.Size.Y > 20.0f);
        Assert.True(menu.ScreenBounds.Contains(new Float2(210.0f, 50.0f)));

        // A press outside closes it.
        Click(new Float2(500.0f, 300.0f));
        Assert.False(menu.IsOpen);
        RightClick(new Float2(150.0f, 50.0f));
        Assert.True(menu.IsOpen);
    }

    [Fact]
    public void ItsPaddingInsetsItsRowsAndItsSizeTakesThePaddingIn()
    {
        Menu menu = new Menu();
        menu.SetWidth(140.0f);
        menu.SetItemHeight(25.0f);
        menu.Padding = new Thickness(4.0f, 6.0f, 4.0f, 6.0f);
        MenuItem cut = menu.AddItem("Cut", () => { });
        MenuItem copy = menu.AddItem("Copy", () => { });
        Assert.True(Near(menu.Size.X, 148.0f));

        // 2 * 25 + 12.
        Assert.True(Near(menu.Size.Y, 62.0f));
        Assert.True(Near(cut.Position.X, 4.0f));
        Assert.True(Near(cut.Position.Y, 6.0f));

        // A lit row inset from the edge.
        Assert.True(Near(cut.Size.X, 140.0f));
        Assert.True(Near(copy.Position.Y, 31.0f));
    }

    [Fact]
    public void TheBuiltInThemeDimsAnItemThatCannotRun()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Menu menu = new Menu();
        MenuItem undo = menu.AddItem("Undo", () => { });
        MenuItem redo = menu.AddItem("Redo", () => { });
        root.AddChild(menu);
        redo.Enabled = false;
        StyleManager styles = new StyleManager();
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        styles.UserAgentSheet = theme;
        styles.ApplyTree(root);
        Assert.True(Near(undo.Alpha, 1.0f));
        Assert.True(Near(redo.Alpha, 0.45f));
    }

    [Fact]
    public void APaddedMenusSubmenuOpensJustOutsideItItsFirstRowLevelWithItsItem()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;

        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        menu.Padding = new Thickness(5.0f);
        _ = menu.AddItem("Top", () => { });
        Menu sub = menu.AddSubMenu("More");
        sub.Padding = new Thickness(5.0f);
        _ = sub.AddItem("Deep", () => { });
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // The "More" row: inside the padding, at y 50 + 5 + 26.
        _ = d.InjectMouseMove(new Float2(60.0f, 50.0f + 5.0f + 26.0f + 13.0f));
        Assert.True(sub.IsOpen);
        Float2 at = sub.ConvertToRootSpace(new Float2(0.0f, 0.0f));

        // The menu's outer edge (160 + 5 + 5), not inside it; up by its own padding.
        Assert.True(Near(at.X, 50.0f + 170.0f));
        Assert.True(Near(at.Y, 50.0f + 5.0f + 26.0f - 5.0f));

        // So its first row is level with the row that opened it.
        Assert.True(sub.ChildCount > 0);
        Assert.True(Near(at.Y + 5.0f, 50.0f + 5.0f + 26.0f));

        // Its padding styled only after it opened (a sheet's first pass): placed by it then.
        sub.Padding = new Thickness(8.0f);
        _ = root.UpdateLayout();
        Assert.True(Near(
            sub.ConvertToRootSpace(new Float2(0.0f, 0.0f)).Y, 50.0f + 5.0f + 26.0f - 8.0f));

        // Its rows all show: placed at its whole height.
        Assert.False(sub.Scrolls);
        Assert.True(Near(sub.Size.Y, 26.0f + 16.0f));
    }

    [Fact]
    public void ASubmenuStyledByASheetAfterItOpensShowsAllItsRows()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "menu { padding: 4px; border: 1px solid #808080; }");

        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        _ = menu.AddItem("Top", () => { });
        Menu sub = menu.AddSubMenu("More");
        _ = sub.AddItem("One", () => { });
        _ = sub.AddItem("Two", () => { });
        _ = sub.AddItem("Three", () => { });
        menu.Open(anchor, new Float2(50.0f, 50.0f));
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        _ = d.InjectMouseMove(new Float2(60.0f, 50.0f + 5.0f + 26.0f + 13.0f));
        Assert.True(sub.IsOpen);
        for (int pass = 0; pass < 3; ++pass)
        {
            styles.ApplyTree(root);
            _ = root.UpdateLayout();
        }

        Assert.True(Near(sub.Padding.Top, 4.0f));
        Assert.False(sub.Scrolls);
        Assert.True(Near(sub.Size.Y, (3.0f * 26.0f) + 10.0f));
    }

    [Fact]
    public void ASubmenuWithAFractionalPaddingLinedUpByItsContentStillShowsAllItsRows()
    {
        // A compact density's padding (3.4 + a 1 px border) moves it a fraction up; the device grid
        // must not take that fraction off its height.
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;
        Menu menu = new Menu();
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        menu.Padding = new Thickness(4.4f);
        _ = menu.AddItem("Top", () => { });
        Menu sub = menu.AddSubMenu("More");
        sub.Padding = new Thickness(4.4f);
        string[] names = ["One", "Two", "Three", "Four"];
        foreach (string name in names)
        {
            _ = sub.AddItem(name, () => { });
        }

        menu.Open(anchor, new Float2(50.0f, 50.0f));
        _ = root.UpdateLayout();
        _ = d.InjectMouseMove(new Float2(60.0f, 50.0f + 4.4f + 26.0f + 13.0f));
        Assert.True(sub.IsOpen);
        for (int pass = 0; pass < 3; ++pass)
        {
            _ = root.UpdateLayout();
        }

        Assert.False(sub.Scrolls);
        Assert.True(sub.Size.Y >= (4.0f * 26.0f) + 8.8f - 0.001f);
    }

    [Fact]
    public void AShortcutOrTextAnItemTakesAfterTheMenuMeasuredWidensItToFitBoth()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "DejaVu", TextFixtures.DejaVuMono);
        Menu menu = new Menu();
        MenuItem item = menu.AddItem("Command Palette", () => { });
        item.Font = service.GetFont("DejaVu", 13.0f);
        float narrow = menu.Size.X;
        Assert.True(narrow >= item.PreferredWidth - 0.5f);

        // An action menu fills in the keys as it opens: the menu takes the room for them.
        item.Shortcut = "Ctrl+Shift+Alt+P";
        Assert.True(menu.Size.X >= item.PreferredWidth - 0.5f);
        Assert.True(menu.Size.X > narrow);
        item.Text = "Command Palette and a great deal more";
        Assert.True(menu.Size.X >= item.PreferredWidth - 0.5f);
    }

    /// A row taken out by a script leaves the menu, which sizes to the rest. It stayed listed after
    /// it was freed, and the next hover, key or layout reached it.
    [Fact]
    public void ARowTakenOutLeavesTheMenuWhichSizesToTheRest()
    {
        Menu menu = new Menu();
        menu.SetWidth(140.0f);
        menu.SetItemHeight(25.0f);
        _ = menu.AddItem("Cut", () => { });
        MenuItem copy = menu.AddItem("Copy", () => { });
        _ = menu.AddItem("Paste", () => { });
        float before = menu.Size.Y;

        // As a script's destroy takes it out.
        copy.RemoveFromParent();
        Assert.Equal(2, menu.RowCount);
        Assert.Equal(2, menu.ItemCount);
        Assert.True(Near(menu.Size.Y, before - 25.0f));

        // Walks the rows again.
        menu.SetItemHeight(30.0f);
        menu.ClearItems();
        Assert.Equal(0, menu.RowCount);
    }
}
