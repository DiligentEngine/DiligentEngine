using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The popups, windows and tabs beyond the ported tests: each element type built by its tag through
/// its GUI table and its reflected properties set by a sheet's CSS names, and each widget's role; a
/// menu opened from a menu bar by the pointer (none of its items lit) and by the keys (its first
/// lit); a submenu holding through the safe area's grace and no longer; a checkable item following
/// its command; a combo box's choice by its keys and its dropdown, reporting only the user's; a
/// window dragged by its title and resized by its grip, its sheet's `resizable` taking the grip
/// away; a message box's buttons from its `buttons`, its result, and its way back to its page; tabs
/// inserted, removed, reordered by a drag and walked by their keys; a toast's queue, its timeout and
/// its action; a context menu named by a sheet opening on a widget at the pointer.
///
/// ALL TWELVE CASES OF THE BEEF SUITE.
public class PopupWidgetsTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new instance of `info`'s type made by its creator; null when it has none.
    private static Node? Make(GuiTypeInfo info) => info.Create() as Node;

    private static Float2 Centre(Node node)
    {
        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    [Fact]
    public void EachWidgetTypeIsMadeByItsCreatorUnderItsTypesNameItsPartsHaveNone()
    {
        GuiTypeInfo[] elements =
        [
            Menu.StaticGuiType, MenuItem.StaticGuiType, MenuSeparator.StaticGuiType,
            MenuBar.StaticGuiType, ComboBox.StaticGuiType, Window.StaticGuiType,
            MessageBox.StaticGuiType, Tab.StaticGuiType, TabBar.StaticGuiType,
            TabPage.StaticGuiType, TabView.StaticGuiType, ToastHost.StaticGuiType,
        ];

        string[] tags =
        [
            "Menu", "MenuItem", "MenuSeparator", "MenuBar", "ComboBox", "Window", "MessageBox",
            "Tab", "TabBar", "TabPage", "TabView", "ToastHost",
        ];

        string[] cssTags =
        [
            "menu", "menuitem", "menuseparator", "menubar", "combobox", "window", "messagebox",
            "tab", "tabbar", "tabpage", "tabview", "toasthost",
        ];

        string[] roles =
        [
            "menu", "menuitem", "separator", "menubar", "combobox", "window", "dialog", "tab", "",
            "tabpanel", "", "",
        ];

        for (int i = 0; i < elements.Length; i++)
        {
            GuiTypeInfo info = elements[i];
            Assert.True(info.Tag == tags[i], $"{tags[i]}: tagged {info.Tag}");
            Assert.True(info.CanCreate);
            Node? made = Make(info);
            Assert.NotNull(made);
            Assert.Equal(info.Type, made.GetType());

            // An instance answers for its own type.
            Assert.Same(info, made.GuiType);
            UIWidget widget = (UIWidget)made;

            // What a sheet selects it by.
            Assert.Equal(cssTags[i], widget.Tag);
            Assert.True(
                widget.AccessRoleName == roles[i],
                $"{tags[i]}: role {widget.AccessRoleName}");
        }

        // Reflected, but no element: markup builds none of them by a tag.
        Assert.False(TabCloseButton.StaticGuiType.CanCreate);
        Assert.False(TabListButton.StaticGuiType.CanCreate);
        Assert.False(TabCloseAllButton.StaticGuiType.CanCreate);
        Assert.False(TabStrip.StaticGuiType.CanCreate);
        Assert.False(TabPageHost.StaticGuiType.CanCreate);

        // Each answers for its own type, its base's table after it.
        Assert.True(MessageBox.StaticGuiType.Is(Window.StaticGuiType));
        Assert.True(Tab.StaticGuiType.Is(ButtonBase.StaticGuiType));
        Assert.True(TabPage.StaticGuiType.Is(Panel.StaticGuiType));
        Assert.True(MenuItem.StaticGuiType.Is(UIWidget.StaticGuiType));

        // The parts a strip is made of take the roles a screen reader reads.
        TabBar bar = new TabBar();
        Assert.Equal("tablist", ((UIWidget)bar.Strip).AccessRoleName);
    }

    [Fact]
    public void TheReflectedPropertiesCarryTheirFlagsAndAccessNames()
    {
        GuiPropertyInfo? text = MenuItem.StaticGuiType.Find("text");
        Assert.NotNull(text);
        Assert.True(text.IsTranslatable);
        Assert.Equal("name", text.Access);

        // Markup's, not a sheet's.
        Assert.Empty(text.Css);
        Assert.True(ComboBox.StaticGuiType.FindCss("selected")!.IsTwoWay);
        Assert.True(ComboBox.StaticGuiType.FindCss("placeholder")!.IsTranslatable);
        Assert.True(TabBar.StaticGuiType.FindCss("selected")!.IsTwoWay);
        Assert.True(TabView.StaticGuiType.FindCss("selected")!.IsTwoWay);
        Assert.Equal("ShowsCloseAll", TabBar.StaticGuiType.FindCss("close-all")!.Name);
        Assert.Equal("name", Window.StaticGuiType.FindCss("title")!.Access);
        Assert.Equal("name", TabPage.StaticGuiType.FindCss("title")!.Access);

        // Through its base's table.
        Assert.NotNull(MessageBox.StaticGuiType.FindCss("title"));
        GuiPropertyInfo? result = MessageBox.StaticGuiType.Find("ResultName");
        Assert.NotNull(result);
        Assert.False(result.CanWrite);
        GuiPropertyInfo? maxShown = ToastHost.StaticGuiType.Find("maxShown");
        Assert.NotNull(maxShown);
        Assert.True(maxShown.CanWrite);
        Assert.False(ToastHost.StaticGuiType.Find("shownCount")!.CanWrite);
    }

    [Fact]
    public void ASheetSetsEachWidgetsReflectedPropertiesByTheirCSSNames()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        MenuItem item = (MenuItem)Make(MenuItem.StaticGuiType)!;
        ComboBox combo = (ComboBox)Make(ComboBox.StaticGuiType)!;
        combo.ItemsText = "Red|Green|Blue";
        ComboBox list = (ComboBox)Make(ComboBox.StaticGuiType)!;
        list.Id = "list";
        Window window = (Window)Make(Window.StaticGuiType)!;

        // A view's own bar is a tabbar too.
        TabBar bar = (TabBar)Make(TabBar.StaticGuiType)!;
        bar.Id = "bar";
        _ = bar.AddTab("A");
        TabView view = (TabView)Make(TabView.StaticGuiType)!;
        _ = view.AddPage("One");
        _ = view.AddPage("Two");
        TabPage page = (TabPage)Make(TabPage.StaticGuiType)!;
        Node[] all = [item, combo, list, window, bar, view, page];
        foreach (Node node in all)
        {
            root.AddChild(node);
        }

        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            "menuitem { checkable: true; checked: true; } "
            + "combobox { selected: 2; placeholder: Pick; } "
            + "#list { items: Low|High; } "
            + "window { title: Tools; closable: false; resizable: false; } "
            + "#bar { close-display: hover; list-display: always; close-all: true;"
            + " reorderable: true; group: docs; } "
            + "tabview { close-display: always; reorderable: true; group: views; selected: 1; } "
            + "tabpage { title: General; icon: gear.png; closable: false; }");

        styles.ApplyTree(root);

        Assert.True(item.Checkable);
        Assert.True(item.Checked);
        Assert.Equal(2, combo.SelectedIndex);
        Assert.Equal("Blue", combo.SelectedText);
        Assert.Equal("Pick", combo.Placeholder);
        Assert.Equal(2, list.ItemCount);
        Assert.Equal("Low|High", list.ItemsText);
        Assert.Equal("Tools", window.Title);
        Assert.False(window.Closable);
        Assert.False(window.Resizable);
        Assert.Equal(TabCloseDisplay.Hover, bar.CloseDisplay);
        Assert.Equal(TabListDisplay.Always, bar.ListDisplay);
        Assert.True(bar.ShowsCloseAll);
        Assert.True(bar.Reorderable);
        Assert.Equal("docs", bar.Group);
        Assert.Equal(TabCloseDisplay.Always, view.Bar.CloseDisplay);
        Assert.True(view.Reorderable);
        Assert.Equal("views", view.Group);
        Assert.Equal(1, view.SelectedIndex);
        Assert.Equal("General", page.Title);
        Assert.Equal("gear.png", page.Icon);
        Assert.False(page.Closable);
    }

    [Fact]
    public void AMenuOpenedFromAMenuBarByThePointerLightsNoneOfItsItemsByTheKeysItsFirst()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        MenuBar bar = (MenuBar)Make(MenuBar.StaticGuiType)!;
        root.AddChild(bar);
        Menu file = bar.AddMenu("File");
        MenuItem open = file.AddItem("Open", () => { });
        _ = file.AddItem("Save", () => { });
        _ = bar.AddMenu("Edit").AddItem("Undo", () => { });
        _ = root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;

        SceneFixtures.Click(d, Centre(bar.ButtonAt(0)!));
        Assert.True(file.IsOpen);

        // The menu itself: no item lit until one is picked.
        Assert.Same(file, d.FocusNode);
        Assert.False(open.IsLit);
        Assert.True(bar.ButtonAt(0)!.HasClass("selected"));
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(file.IsOpen);
        Assert.False(bar.ButtonAt(0)!.HasClass("selected"));

        // Into the bar.
        _ = d.InjectKeyDown((uint)KeyCode.F10);
        Assert.Same(bar.ButtonAt(0), d.FocusNode);

        // The button opens it, from the keys.
        _ = d.InjectKeyDown((uint)KeyCode.Return);
        Assert.True(file.IsOpen);
        Assert.True(open.IsLit);
        Assert.Same(open, d.FocusNode);

        // A popup of its button, below the bar.
        Assert.Same(bar.ButtonAt(0), file.Parent);
        Assert.True(Near(file.Position.Y, bar.Size.Y));
    }

    [Fact]
    public void ASubmenuHoldsThroughTheSafeAreasGraceAndThenTheRowThePointerRestsOnTakesOver()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        UIWidget anchor = new UIWidget();
        root.AddChild(anchor);
        EventDispatcher d = root.EventDispatcher;
        Menu menu = (Menu)Make(Menu.StaticGuiType)!;

        // Widths of their own: with no font here they would measure narrow.
        menu.SetWidth(160.0f);
        menu.SetItemHeight(26.0f);
        Menu sub = menu.AddSubMenu("More");
        sub.SetWidth(160.0f);
        _ = sub.AddItem("A", () => { });
        _ = sub.AddItem("B", () => { });
        _ = sub.AddItem("C", () => { });
        MenuItem next = menu.AddItem("Next", () => { });

        // Rows at y 50, 76; 160 wide.
        menu.Open(anchor, new Float2(50.0f, 50.0f));

        // On "More": its submenu opens at x 210, y 50.
        _ = d.InjectMouseMove(new Float2(100.0f, 60.0f));
        Assert.True(sub.IsOpen);
        _ = d.InjectMouseMove(new Float2(150.0f, 70.0f));

        // Over "Next", heading for the submenu.
        _ = d.InjectMouseMove(new Float2(190.0f, 80.0f));
        Assert.True(sub.IsOpen);

        // Short of the grace (0.3 s).
        root.Context.Update(SceneFixtures.Seconds(0.2));
        Assert.True(sub.IsOpen);
        Assert.False(next.IsLit);

        // Past it, the pointer still on "Next".
        root.Context.Update(SceneFixtures.Seconds(0.15));
        Assert.False(sub.IsOpen);
        Assert.True(next.IsLit);
    }

    [Fact]
    public void ACheckableItemBoundToACommandFollowsItsCheckedStateAndRunsIt()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Command grid = root.Context.DefineCommand("grid");
        grid.Checked = true;
        _ = root.OnCommand("grid", (ref CommandEvent command) => grid.Checked = !grid.Checked);
        Menu menu = new Menu();
        int toggled = 0;
        MenuItem item = menu.AddCheckItem("Show grid", false, on => ++toggled);

        // In the tree, so its binding runs.
        root.AddChild(menu);
        item.Command = "grid";
        root.Context.Update(SceneFixtures.Frame);

        // The command's, not its own.
        Assert.True(item.Checked);
        Assert.True(item.Enabled);

        // A command's state is no toggle of the user's.
        Assert.Equal(0, toggled);

        // Runs the command, which decides.
        Assert.True(item.HandleActivate());
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(grid.Checked);
        Assert.False(item.Checked);
        Assert.Equal(0, toggled);
        grid.Enabled = false;
        root.Context.Update(SceneFixtures.Frame);

        // Greyed with its command.
        Assert.False(item.Enabled);

        // Bound to none, it toggles itself and says so.
        MenuItem own = menu.AddCheckItem("Snap", false, on => ++toggled);
        Assert.True(own.HandleActivate());
        Assert.True(own.Checked);
        Assert.Equal(1, toggled);
    }

    [Fact]
    public void AComboBoxsChoiceByItsKeysAndItsDropdownReportsOnlyTheUsers()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        ComboBox combo = (ComboBox)Make(ComboBox.StaticGuiType)!;
        combo.Size = new Float2(120.0f, 26.0f);
        combo.ItemsText = "Low|Medium|High";
        root.AddChild(combo);
        int changes = 0;
        _ = combo.AddEventListener(EventType.Changed, _ => ++changes);
        EventDispatcher d = root.EventDispatcher;
        combo.RequestFocus();

        // From none: the first.
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(0, combo.SelectedIndex);
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal("Medium", combo.SelectedText);
        Assert.Equal(2, changes);

        // Code's: no change event.
        combo.SelectedIndex = 2;
        Assert.Equal(2, changes);
        _ = d.InjectKeyDown((uint)KeyCode.Up);
        Assert.Equal(1, combo.SelectedIndex);
        Assert.Equal(3, changes);

        // The dropdown, below the box, its rows the items; a click on one picks it.
        SceneFixtures.Click(d, Centre(combo));
        Assert.True(combo.IsOpen);
        _ = root.UpdateLayout();
        ListBox? list = combo.Dropdown;
        Assert.NotNull(list);
        Assert.Equal(3, list.ItemCount);

        // The current item lit.
        Assert.Equal(1, list.SelectedIndex);
        Assert.True(Near(list.Position.Y, 26.0f));

        // Three rows of the item height.
        Assert.True(Near(list.Size.Y, 3.0f * 24.0f));

        // The third row.
        SceneFixtures.Click(d, new Float2(20.0f, 26.0f + (2.5f * 24.0f)));
        Assert.False(combo.IsOpen);
        Assert.Equal("High", combo.SelectedText);
        Assert.Equal(4, changes);

        // New items: the old choice goes with them.
        combo.ItemsText = "A|B";
        Assert.Equal(-1, combo.SelectedIndex);
        Assert.Equal(0, combo.SelectedText.Length);

        // The list follows.
        Assert.Equal(2, combo.Dropdown!.ItemCount);
        Assert.Equal(4, changes);
    }

    [Fact]
    public void AWindowIsDraggedByItsTitleAndResizedByItsGripItsSheetsResizableTakesTheGripAway()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window window = (Window)Make(Window.StaticGuiType)!;
        window.Size = new Float2(200.0f, 150.0f);
        window.Position = new Float2(100.0f, 50.0f);
        root.AddChild(window);
        _ = root.UpdateLayout();
        int arranged = 0;
        window.SetOnUserArranged(() => ++arranged);
        EventDispatcher d = root.EventDispatcher;

        // The title: +30, +20.
        _ = d.InjectMouseDown(new Float2(150.0f, 60.0f), MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(180.0f, 80.0f));
        _ = d.InjectMouseUp(new Float2(180.0f, 80.0f), MouseButton.Left);
        Assert.True(Near(window.Position.X, 130.0f));
        Assert.True(Near(window.Position.Y, 70.0f));
        Assert.Equal(1, arranged);

        // The grip, in its corner (14 square): +20, +10.
        Float2 grip = new Float2(130.0f + 200.0f - 7.0f, 70.0f + 150.0f - 7.0f);
        _ = d.InjectMouseDown(grip, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(grip.X + 20.0f, grip.Y + 10.0f));
        _ = d.InjectMouseUp(new Float2(grip.X + 20.0f, grip.Y + 10.0f), MouseButton.Left);
        Assert.True(Near(window.Size.X, 220.0f));
        Assert.True(Near(window.Size.Y, 160.0f));
        Assert.Equal(2, arranged);

        // A sheet that says it is not resizable takes the grip away: the corner moves it no more.
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "window { resizable: false; }");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.False(window.Resizable);
        Float2 corner = new Float2(130.0f + 220.0f - 4.0f, 70.0f + 160.0f - 4.0f);
        _ = d.InjectMouseDown(corner, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(corner.X + 30.0f, corner.Y + 30.0f));
        _ = d.InjectMouseUp(new Float2(corner.X + 30.0f, corner.Y + 30.0f), MouseButton.Left);
        Assert.True(Near(window.Size.X, 220.0f));
        Assert.True(Near(window.Size.Y, 160.0f));
    }

    [Fact]
    public void AMessageBoxsButtonsComeFromItsButtonsItAnswersAndGoesBackToItsPage()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Panel page = new Panel();
        root.AddChild(page);
        Label before = new Label();
        page.AddChild(before);
        MessageBox dialog = (MessageBox)Make(MessageBox.StaticGuiType)!;
        page.AddChild(dialog);
        Label after = new Label();
        page.AddChild(after);
        Assert.True(dialog.SetMarkupAttribute("text", "Delete it?"));
        Assert.True(dialog.SetMarkupAttribute("buttons", "yes-no"));

        // Written in a page: unseen until shown.
        Assert.False(dialog.Displayed);
        Assert.Equal(2, dialog.ButtonCount);
        Assert.Equal("No", dialog.ButtonAt(0)!.Text);

        // The default, rightmost.
        Assert.Equal("Yes", dialog.ButtonAt(1)!.Text);
        Assert.Equal("Delete it?", dialog.Message);
        MessageBox.Result got = MessageBox.Result.Cancel;
        dialog.SetOnResult(result => got = result);
        int changes = 0;
        _ = dialog.AddEventListener(EventType.Changed, _ => ++changes);

        Assert.True(dialog.Show());
        Assert.True(dialog.IsOpen);
        Assert.True(dialog.Displayed);

        // Over the GUI, out of its page.
        Assert.Same(root, dialog.Parent);
        Assert.Same(dialog.ButtonAt(1), root.EventDispatcher.FocusNode);
        Assert.True(dialog.ButtonAt(1)!.HandleActivate());
        Assert.Equal(MessageBox.Result.Yes, got);
        Assert.Equal("yes", dialog.ResultName);
        Assert.Equal(1, changes);
        Assert.False(dialog.IsOpen);

        // Back where it was written.
        Assert.Same(page, dialog.Parent);
        Assert.Equal(1, page.GetChildIndex(dialog));
        Assert.False(dialog.Displayed);
        _ = before;
        _ = after;
    }

    [Fact]
    public void TabsAreInsertedRemovedReorderedByADragAndWalkedByTheirKeys()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        TabBar bar = (TabBar)Make(TabBar.StaticGuiType)!;
        root.AddChild(bar);
        bar.Reorderable = true;
        string[] names = ["B", "C", "D"];
        foreach (string t in names)
        {
            bar.AddTab(t).EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(60.0f);
                s.Height = LayoutLength.Px(24.0f);
            });
        }

        // First, before the selected one.
        Tab a = bar.InsertTab(0, "A");
        a.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(60.0f);
            s.Height = LayoutLength.Px(24.0f);
        });

        _ = root.UpdateLayout();
        Assert.Equal(4, bar.TabCount);
        Assert.Equal(0, bar.IndexOf(a));

        // The selection stays on its tab.
        Assert.Equal("B", bar.SelectedTab!.Text);
        Assert.Equal(1, bar.SelectedIndex);

        // The selected tab removed: the one after it takes its place.
        bar.RemoveTab(1);
        Assert.Equal(3, bar.TabCount);
        Assert.Equal("C", bar.SelectedTab!.Text);
        _ = root.UpdateLayout();

        // A dragged past C's middle (A's left at 0, C's middle at 62 + 30).
        EventDispatcher d = root.EventDispatcher;
        Float2 start = Centre(a);
        _ = d.InjectMouseDown(start, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(start.X + 70.0f, start.Y));
        _ = d.InjectMouseUp(new Float2(start.X + 70.0f, start.Y), MouseButton.Left);
        Assert.Equal(1, bar.IndexOf(a));

        // The press selected it.
        Assert.Same(a, bar.SelectedTab);

        // The keys: End, Home, Ctrl+Page Up round to the last.
        a.RequestFocus();
        _ = d.InjectKeyDown((uint)KeyCode.End);
        Assert.Equal(2, bar.SelectedIndex);
        Assert.True(bar.GetTab(2)!.IsFocused);
        _ = d.InjectKeyDown((uint)KeyCode.Home);
        Assert.Equal(0, bar.SelectedIndex);
        _ = d.InjectKeyDown((uint)KeyCode.PageUp, Events.KeyModCtrl);
        Assert.Equal(2, bar.SelectedIndex);

        // The arrow stops at the end.
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(2, bar.SelectedIndex);
    }

    [Fact]
    public void AToastsQueueItsTimeoutAndItsAction()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        ToastHost host = (ToastHost)Make(ToastHost.StaticGuiType)!;
        root.AddChild(host);
        root.Context.Update(TimeSpan.Zero);
        _ = root.UpdateLayout();

        // One at a time, set as a script sets it.
        Assert.True(ToastHost.StaticGuiType.Find("maxShown")!.Set(host, 1));
        Assert.Equal(1, host.MaxShown);

        ulong first = host.Post(ToastBed.Text(new ToastRequest(), "First"));
        ulong second = host.Post(ToastBed.Text(new ToastRequest(), "Second"));
        Assert.True(host.IsShown(first));
        Assert.True(host.IsWaiting(second));

        // An info toast's 5 s.
        root.Context.Update(SceneFixtures.Seconds(4.9));
        Assert.True(host.IsShown(first));
        root.Context.Update(SceneFixtures.Seconds(0.2));
        Assert.False(host.IsShown(first));

        // Its turn, at once.
        Assert.True(host.IsShown(second));

        // An action: its command runs, the post's callback hears it, and the toast goes.
        int undone = 0;
        _ = root.Context.DefineCommand("undo");
        _ = root.OnCommand("undo", (ref CommandEvent command) => ++undone);
        string pressed = string.Empty;
        ToastRequest request = ToastBed.Text(
            new ToastRequest(), "Deleted", ToastSeverity.Warning);

        request.AddAction("undo", "Undo", "undo");
        host.MaxShown = 4;
        ulong acted = host.Post(request, action => pressed = action.Id);
        ToastCard? card = host.GetCard(acted);
        Assert.NotNull(card);
        Assert.True(card.HasClass("warning"));

        // A warning's 8 s.
        Assert.True(Near(card.Remaining, 8.0f));

        // The action's button binds to its command.
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(card.ActionAt(0).HandleActivate());
        Assert.Equal(1, undone);
        Assert.Equal("undo", pressed);
        Assert.False(host.IsShown(acted));
    }

    [Fact]
    public void AContextMenuNamedByASheetOpensOnAWidgetAtThePointerAndAgainOnceClosed()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Panel page = new Panel
        {
            Size = new Float2(600.0f, 400.0f),
        };

        root.AddChild(page);
        Panel target = new Panel
        {
            Id = "target",
            Position = new Float2(20.0f, 20.0f),
            Size = new Float2(200.0f, 60.0f),
        };

        page.AddChild(target);
        Panel plain = new Panel
        {
            Position = new Float2(20.0f, 200.0f),
            Size = new Float2(200.0f, 60.0f),
        };

        page.AddChild(plain);
        Menu menu = (Menu)Make(Menu.StaticGuiType)!;
        menu.Id = "ctx";
        int copies = 0;
        _ = menu.AddItem("Copy", () => ++copies);
        _ = menu.AddItem("Paste", () => { });

        // Waits in the page, unseen.
        page.AddChild(menu);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "#target { context-menu: ctx; }");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.Equal("ctx", target.ContextMenuId);
        Assert.False(menu.Displayed);
        EventDispatcher d = root.EventDispatcher;

        // A right click elsewhere asks for none.
        _ = d.InjectMouseDown(new Float2(60.0f, 220.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(60.0f, 220.0f), MouseButton.Right);
        Assert.False(menu.IsOpen);

        _ = d.InjectMouseDown(new Float2(60.0f, 40.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(60.0f, 40.0f), MouseButton.Right);
        Assert.True(menu.IsOpen);
        Assert.True(menu.Displayed);

        // A popup of the widget it was asked over, at the pointer.
        Assert.Same(target, menu.Parent);
        Assert.True(Near(menu.Position.X, 60.0f));
        Assert.True(Near(menu.Position.Y, 40.0f));
        _ = root.UpdateLayout();
        SceneFixtures.Click(d, Centre(menu.GetChildAt(0)!));
        Assert.Equal(1, copies);
        Assert.False(menu.IsOpen);

        // Closed, it left the page: the widget keeps it.
        Assert.Null(menu.Parent);

        // The style pass writes the same id again; the menu found is kept and opens again.
        styles.ApplyTree(root);
        _ = d.InjectMouseDown(new Float2(100.0f, 50.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(100.0f, 50.0f), MouseButton.Right);
        Assert.True(menu.IsOpen);
        Assert.True(Near(menu.Position.X, 100.0f));
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(menu.IsOpen);
    }
}
