using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A menu bar (2 menus) under a scene root, ready to receive input. No font is set, so each button
/// is 2 times the padding (24px) wide and the bar is its bar height tall: a deterministic layout.
internal sealed class MenuBarBed
{
    public MenuBarBed()
    {
        Root = SceneFixtures.NewScene(600.0f, 400.0f);
        Bar = new MenuBar
        {
            BarHeight = 28.0f,

            // Each button is 24px wide with no font.
            ItemPadding = 12.0f,
        };

        Root.AddChild(Bar);
        FileMenu = Bar.AddMenu("File");
        _ = FileMenu.AddItem("Open", () => { });
        EditMenu = Bar.AddMenu("Edit");
        _ = EditMenu.AddItem("Copy", () => { });
    }

    public SceneRoot Root { get; }

    public MenuBar Bar { get; }

    public Menu FileMenu { get; }

    public Menu EditMenu { get; }

    public EventDispatcher D => Root.EventDispatcher;
}

/// The menu bar: a horizontal strip of buttons, each opening a Menu below it. Clicking a button
/// toggles its menu; while one is open, hovering another button switches to it; an outside click
/// dismisses and clears the bar's state; its menus cleared (an open one closed) and a menu told as
/// it opens, its submenus too.
///
/// ALL TEN CASES OF THE BEEF SUITE. The last one held a reference over the bar's clear so the test
/// could still read the menu; here the local holds it, and the comment says so.
public class MenuBarTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void BuildsAButtonPerMenuAndLaysThemOutHorizontally()
    {
        MenuBarBed bed = new MenuBarBed();
        Assert.Equal(2, bed.Bar.MenuCount);
        Assert.True(Near(bed.Bar.ButtonAt(0)!.Position.X, 0.0f));

        // Two times the padding.
        Assert.True(Near(bed.Bar.ButtonAt(0)!.Size.X, 24.0f));
        Assert.True(Near(bed.Bar.ButtonAt(1)!.Position.X, 24.0f));
        Assert.True(Near(bed.Bar.Size.Y, 28.0f));
    }

    [Fact]
    public void ClickingAButtonOpensItsMenuBelowTheButton()
    {
        MenuBarBed bed = new MenuBarBed();
        EventDispatcher d = bed.D;

        // Click "File" (button 0, centered at x 12, y 14).
        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);

        Assert.Same(bed.FileMenu, bed.Bar.CurrentMenu);
        Assert.True(bed.FileMenu.IsOpen);

        // A popup of its button.
        Assert.Same(bed.Bar.ButtonAt(0), bed.FileMenu.Parent);
        Assert.True(Near(bed.FileMenu.Position.X, 0.0f));

        // Below the bar.
        Assert.True(Near(bed.FileMenu.Position.Y, 28.0f));
    }

    [Fact]
    public void ClickingTheOpenButtonAgainTogglesTheMenuClosed()
    {
        MenuBarBed bed = new MenuBarBed();
        EventDispatcher d = bed.D;

        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.Same(bed.FileMenu, bed.Bar.CurrentMenu);

        // A second click on the same button closes it (the button is the popup owner, so the press
        // does not dismiss before the toggle runs).
        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.Null(bed.Bar.CurrentMenu);
        Assert.False(bed.FileMenu.IsOpen);
    }

    [Fact]
    public void WithAMenuOpenHoveringAnotherButtonSwitchesToIt()
    {
        MenuBarBed bed = new MenuBarBed();
        EventDispatcher d = bed.D;

        // Open File.
        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.Same(bed.FileMenu, bed.Bar.CurrentMenu);

        // Hover "Edit" (button 1, centered at x 36): it switches without a click.
        _ = d.InjectMouseMove(new Float2(36.0f, 14.0f));
        Assert.Same(bed.EditMenu, bed.Bar.CurrentMenu);
        Assert.True(bed.EditMenu.IsOpen);
        Assert.False(bed.FileMenu.IsOpen);
        Assert.Null(bed.FileMenu.Parent);
    }

    [Fact]
    public void HoveringAButtonWithNothingOpenDoesNotOpenAMenu()
    {
        MenuBarBed bed = new MenuBarBed();

        // Bare hover over "File".
        _ = bed.D.InjectMouseMove(new Float2(12.0f, 14.0f));
        Assert.Null(bed.Bar.CurrentMenu);
        Assert.False(bed.FileMenu.IsOpen);
    }

    [Fact]
    public void AnOutsideClickDismissesTheOpenMenuAndClearsTheBarState()
    {
        MenuBarBed bed = new MenuBarBed();
        EventDispatcher d = bed.D;

        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.True(bed.FileMenu.IsOpen);

        // Far outside.
        _ = d.InjectMouseDown(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.Null(bed.Bar.CurrentMenu);
        Assert.False(bed.FileMenu.IsOpen);
        Assert.Null(bed.FileMenu.Parent);
    }

    [Fact]
    public void ASheetSetsItsHeightAndItsButtonsPadding()
    {
        MenuBarBed bed = new MenuBarBed();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, "menubar { bar-height: calc(20px + 2px); item-padding: 8px; }");

        styles.ApplyTree(bed.Root);
        Assert.True(Near(bed.Bar.BarHeight, 22.0f));
        Assert.True(Near(bed.Bar.Size.Y, 22.0f));
        Assert.True(Near(bed.Bar.ButtonAt(0)!.Size.Y, 22.0f));

        // Two times the padding, no font.
        Assert.True(Near(bed.Bar.ButtonAt(0)!.Size.X, 16.0f));
    }

    [Fact]
    public void TheBuiltInThemeRingsNoMenuBarAClickOpeningAMenuShowsNoRing()
    {
        MenuBarBed bed = new MenuBarBed();
        StyleManager styles = new StyleManager();
        StyleSheet theme = new StyleSheet();
        CSSParser.Parse(Theme.DefaultThemeCSS, theme);
        styles.UserAgentSheet = theme;

        // A click on the first button: it takes the focus and opens its menu.
        _ = bed.D.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.True(bed.FileMenu.IsOpen);

        // What the old ring keyed on.
        Assert.True(bed.Bar.IsFocusWithin);
        styles.ApplyTree(bed.Root);
        Assert.Empty(bed.Bar.Box.Shadows);
    }

    [Fact]
    public void AMenuIsToldEachTimeJustBeforeItOpensItsItemsAsTheyAreThenASubmenuToo()
    {
        MenuBarBed bed = new MenuBarBed();
        EventDispatcher d = bed.D;
        int opening = 0;
        MenuItem? open = null;
        for (int i = 0; i < bed.FileMenu.ChildCount; i++)
        {
            if (bed.FileMenu.GetChildAt(i) is MenuItem item)
            {
                open = item;
            }
        }

        Assert.NotNull(open);
        bed.FileMenu.SetOnOpening(menu =>
        {
            Assert.Same(bed.FileMenu, menu);

            // Before, not after.
            Assert.False(menu.IsOpen);
            ++opening;

            // What the owner knows now.
            open.Enabled = (opening % 2) == 0;
        });

        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.Equal(1, opening);
        Assert.True(bed.FileMenu.IsOpen);
        Assert.False(open.Enabled);
        bed.FileMenu.Close();
        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.Equal(2, opening);
        Assert.True(open.Enabled);

        Menu recent = bed.FileMenu.AddSubMenu("Recent");
        int subOpening = 0;
        recent.SetOnOpening(menu => ++subOpening);
        _ = recent.AddItem("a.scene", () => { });
        bed.FileMenu.Close();
        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        MenuSubItem? recentItem = null;
        for (int i = 0; i < bed.FileMenu.ChildCount; i++)
        {
            if (bed.FileMenu.GetChildAt(i) is MenuSubItem item)
            {
                recentItem = item;
            }
        }

        Assert.NotNull(recentItem);

        // As Return or a click on it opens its submenu.
        Assert.True(recentItem.HandleActivate());
        Assert.True(recent.IsOpen);
        Assert.Equal(1, subOpening);
    }

    [Fact]
    public void ItsMenusClearedAnOpenOneClosedFirstMenusAddedAfterAreItsOnlyOnes()
    {
        MenuBarBed bed = new MenuBarBed();
        EventDispatcher d = bed.D;
        _ = d.InjectMouseDown(new Float2(12.0f, 14.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(12.0f, 14.0f), MouseButton.Left);
        Assert.True(bed.FileMenu.IsOpen);

        // The test looks at it after the bar lets it go; WHERE THE BEEF TOOK A REFERENCE HERE, this
        // local is the hold.
        Menu held = bed.FileMenu;
        bed.Bar.ClearMenus();
        Assert.False(held.IsOpen);
        Assert.Equal(0, bed.Bar.MenuCount);
        Assert.Null(bed.Bar.CurrentMenu);
        Assert.Equal(0, bed.Bar.ChildCount);

        Menu view = bed.Bar.AddMenu("View");
        Assert.Equal(1, bed.Bar.MenuCount);
        Assert.Same(view, bed.Bar.MenuAt(0));
    }

    /// Cleared, the bar ENDS what it made (its buttons, the menus AddMenu made), so nothing of them
    /// lives on in a cache: an editor rebuilding its menus as a plugin's code unloads needs the old
    /// items, and what they capture, gone. A menu made elsewhere and adopted is its maker's, and
    /// stays.
    [Fact]
    public void ClearingEndsWhatTheBarMadeAndLeavesAnAdoptedMenu()
    {
        MenuBarBed bed = new MenuBarBed();
        Menu made = bed.FileMenu;
        Menu adopted = new Menu();
        _ = bed.Bar.AdoptMenu(adopted, "Tools");
        Node madeButton = bed.Bar.GetChildAt(0)!;

        bed.Bar.ClearMenus();

        Assert.True(made.IsDisposed);
        Assert.True(madeButton.IsDisposed);
        Assert.False(adopted.IsDisposed);
    }
}
