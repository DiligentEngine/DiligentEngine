// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.DockingTests.DockingFixtures;

/// A DockSpace 800 by 600 in a root, showing its controller's main surface, five panels registered
/// (none docked), each made a Panel by its factory, counted.
public sealed class SpaceBed : IDisposable
{
    public SpaceBed()
    {
        Root = NewRoot(800.0f, 600.0f);
        Space.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(800.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        Root.AddChild(Space);
        string[] ids = ["scene", "hierarchy", "inspector", "console", "log"];
        string[] titles = ["Scene", "Hierarchy", "Inspector", "Console", "Log"];
        for (int i = 0; i < 5; i++)
        {
            Register(ids[i], titles[i], DockClosePolicy.Hide);
        }

        Space.Show(Controller, Controller.Layout.MainSurface);
    }

    public SceneRoot Root { get; }

    public DockController Controller { get; } = new DockController();

    public DockSpace Space { get; } = new DockSpace();

    /// Contents the factories made.
    public int Made { get; set; }

    public DockNodeId Central => Controller.Layout.CentralStack;

    public void Register(string id, string title, DockClosePolicy policy)
    {
        DockPanelDescription description = new DockPanelDescription
        {
            Id = id,
            Title = title,
            Close = policy,
        };

        description.Factory = () =>
        {
            Made++;
            return new Panel();
        };

        Assert.True(Controller.Register(description));
    }

    public DockNodeId StackOf(string panel) => Controller.Layout.StackOf(panel);

    public void Lay() => Root.UpdateLayout();

    /// The root (and the space with it, leaving the controller's views) before the controller.
    public void Dispose()
    {
        Space.StopShowing();
        Root.Dispose();
        Controller.Dispose();
    }
}

/// The DockSpace and its controller: splits as Splitters and stacks as TabViews, kept by node id
/// as the layout changes; a panel's content made when its tab is first shown and kept by the
/// controller; closing by the panel's policy; a placeholder for a panel not registered, filled
/// when it is; a maximized stack alone; and what the user does in the widgets (a separator
/// dragged, a tab chosen, dragged or closed, by its close part or a middle click) noted back; a
/// panel wider than its stack moves no separator, the stack clipping it; a panel that asks before
/// it closes, and one unregistered; a title and tab classes changed while docked; the active panel
/// following the focus; content taller than the space clipped, the split keeping the space's size
/// and every strip its height.
public class DockSpaceTests
{
    [Fact]
    public void SplitsAreSplittersAndStacksTabViewsKeptByNodeIdAsTheLayoutChanges()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Edit(l => l.InsertTab("scene", bed.Central)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("hierarchy", bed.Central, DockSide.Start, 0.25f)).Ok);
        bed.Lay();
        Assert.Equal(1, bed.Space.ChildCount);
        Splitter? splitter = bed.Space.GetChildAt(0) as Splitter;
        Assert.NotNull(splitter);
        Assert.Equal(2, splitter.PaneCount);
        TabView? central = bed.Space.WidgetOf(bed.Central) as TabView;
        Assert.NotNull(central);
        Assert.Equal(central, splitter.GetPane(1));
        Assert.True(central.HasClass("dock-central"));
        Assert.Equal("dock", central.Group);
        List<float> weights = [];
        splitter.GetWeights(weights);
        Assert.True(Near(weights[0], 0.25f));
        Assert.Equal("Hierarchy", bed.Space.PageOf("hierarchy")!.Title);

        // A tab more: the same widgets, a page more.
        Assert.True(bed.Controller.Edit(l => l.InsertTab("inspector", bed.Central)).Ok);
        Assert.Equal(splitter, bed.Space.GetChildAt(0));
        Assert.Equal(central, bed.Space.WidgetOf(bed.Central));
        Assert.Equal(2, central.PageCount);

        // The one tabbed in last.
        Assert.Equal(1, central.SelectedIndex);
    }

    [Fact]
    public void APanelsContentIsMadeWhenItsTabIsFirstShownAndKeptByTheController()
    {
        using SpaceBed bed = new SpaceBed();

        // Both tabbed in at once: the console, tabbed in last, is the one shown.
        Assert.True(bed.Controller.Edit(l =>
        {
            DockOutcome first = l.InsertTab("scene", bed.Central);
            return first.Ok ? l.InsertTab("console", bed.Central) : first;
        }).Ok);

        bed.Lay();

        // Selected: shown.
        Assert.True(bed.Controller.HasContent("console"));

        // Not shown yet.
        Assert.False(bed.Controller.HasContent("scene"));
        Assert.Equal(1, bed.Made);
        TabView central = (TabView)bed.Space.WidgetOf(bed.Central)!;

        // The user chose the scene's tab.
        central.Bar.SelectByUser(0);
        bed.Lay();
        Assert.True(bed.Controller.HasContent("scene"));

        // Noted.
        Assert.Equal(0u, bed.Controller.Layout.FindNode(bed.Central)!.Active);

        // Moved to a stack of its own: the same content.
        Node? scene = bed.Controller.Content("scene");
        Assert.True(bed.Controller.Edit(
            l => l.MoveBeside("scene", bed.Central, DockSide.End)).Ok);
        bed.Lay();
        Assert.Equal(scene, bed.Controller.Content("scene"));
        Assert.Equal(bed.Space.PageOf("scene"), scene!.Parent);
        Assert.Equal(2, bed.Made);
    }

    [Fact]
    public void ClosingByThePanelsPolicyHideKeepsItsContentRebuildMakesItAgainDestroyForgetsIt()
    {
        using SpaceBed bed = new SpaceBed();
        bed.Register("preview", "Preview", DockClosePolicy.Rebuild);
        bed.Register("search", "Search", DockClosePolicy.Destroy);
        string[] placed = ["scene", "preview", "search"];
        foreach (string panel in placed)
        {
            Assert.True(bed.Controller.Edit(
                l => l.InsertBeside(panel, bed.Central, DockSide.End)).Ok);
            bed.Lay();
        }

        Node? scene = bed.Controller.Content("scene");
        Node? preview = bed.Controller.Content("preview");

        // Through the tab's close, as the user would.
        TabView sceneStack = (TabView)bed.Space.WidgetOf(bed.StackOf("scene"))!;
        sceneStack.Bar.RequestClose(0);
        Assert.Equal(Docking.NoDock, bed.StackOf("scene"));

        // Hidden, kept.
        Assert.True(bed.Controller.HasContent("scene"));
        Assert.True(bed.Controller.Show("scene").Ok);
        bed.Lay();
        Assert.Equal(scene, bed.Controller.Content("scene"));

        Assert.True(bed.Controller.Close("preview").Ok);

        // Let go.
        Assert.False(bed.Controller.HasContent("preview"));

        // Its place kept.
        Assert.NotNull(bed.Controller.Layout.FindHidden("preview"));
        Assert.True(bed.Controller.Show("preview").Ok);
        bed.Lay();

        // Made again.
        Assert.NotEqual(preview, bed.Controller.Content("preview"));

        Assert.True(bed.Controller.Close("search").Ok);
        Assert.False(bed.Controller.HasContent("search"));

        // Forgotten.
        Assert.Null(bed.Controller.Layout.FindHidden("search"));

        // Shown again, it goes to its default place (the main surface's end).
        Assert.True(bed.Controller.Show("search").Ok);
        Assert.NotEqual(Docking.NoDock, bed.StackOf("search"));

        DockPanelDescription fixedPanel = new DockPanelDescription
        {
            Id = "toolbar",
            Closable = false,
        };

        Assert.True(bed.Controller.Register(fixedPanel));
        Assert.True(bed.Controller.Show("toolbar").Ok);
        Assert.False(bed.Controller.Close("toolbar").Ok);
    }

    [Fact]
    public void APanelNotRegisteredShowsAPlaceholderFilledWhenItRegisters()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Edit(l => l.InsertTab("profiler", bed.Central)).Ok);
        bed.Lay();
        TabPage? page = bed.Space.PageOf("profiler");
        Assert.NotNull(page);
        Assert.Equal(1, page.ChildCount);
        Label? label = page.GetChildAt(0) as Label;
        Assert.NotNull(label);
        Assert.True(label.HasClass("dock-placeholder"));
        bed.Register("profiler", "Profiler", DockClosePolicy.Hide);
        bed.Lay();
        page = bed.Space.PageOf("profiler");
        Assert.NotNull(page);
        Assert.Equal("Profiler", page.Title);
        Assert.Equal(1, page.ChildCount);
        Assert.Null(page.GetChildAt(0) as Label);
        Assert.True(bed.Controller.HasContent("profiler"));
    }

    [Fact]
    public void ASeparatorDraggedAndATabDraggedAreNotedAMaximizedStackIsShownAloneTheRestKept()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("hierarchy", bed.Central, DockSide.Start, 0.5f)).Ok);
        Assert.True(bed.Controller.Edit(l => l.InsertTab("log", bed.Central)).Ok);
        Assert.True(bed.Controller.Edit(l => l.InsertTab("console", bed.Central)).Ok);
        bed.Lay();
        Splitter? splitter = bed.Space.GetChildAt(0) as Splitter;
        Assert.NotNull(splitter);
        splitter.MoveHandleTo(0, 200.0f);
        bed.Lay();
        DockLayout layout = bed.Controller.Layout;
        DockNode root = layout.FindNode(layout.FindSurface(layout.MainSurface)!.Root)!;

        // 800 less the handle.
        Assert.True(Near(root.Weights[0], 200.0f / 794.0f, 0.01));

        // Kept, not made again.
        Assert.Equal(splitter, bed.Space.GetChildAt(0));

        TabView central = (TabView)bed.Space.WidgetOf(bed.Central)!;

        // Console before log.
        central.Bar.MoveTab(1, 0);
        Assert.Equal("console", bed.Controller.Layout.FindNode(bed.Central)!.Panels[0]);
        Assert.Equal(central, bed.Space.WidgetOf(bed.Central));

        Assert.True(bed.Controller.Edit(l => l.Maximize(bed.Central)).Ok);

        // Alone.
        Assert.Equal(central, bed.Space.GetChildAt(0));
        Assert.True(bed.Controller.Edit(l => l.Restore(l.MainSurface)).Ok);

        // Kept while out of sight.
        Assert.Equal(splitter, bed.Space.GetChildAt(0));
        Assert.Equal(central, splitter.GetPane(1));
        List<float> weights = [];
        splitter.GetWeights(weights);
        Assert.True(Near(weights[0], 200.0f / 794.0f, 0.01));
    }

    [Fact]
    public void ATabShownWithContentWiderThanItsStackMovesNoSeparatorTheStackClipsIt()
    {
        using SpaceBed bed = new SpaceBed();
        DockPanelDescription description = new DockPanelDescription
        {
            Id = "wide",
            Factory = () =>
            {
                Panel wide = new Panel();
                wide.EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(700.0f));
                return wide;
            },
        };

        Assert.True(bed.Controller.Register(description));
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("hierarchy", bed.Central, DockSide.Start, 0.25f)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("wide", l.StackOf("hierarchy"))).Ok);
        TabView? stack = bed.Space.WidgetOf(bed.StackOf("hierarchy")) as TabView;
        Assert.NotNull(stack);
        stack.SelectedIndex = 0;
        bed.Lay();
        Splitter? splitter = bed.Space.GetChildAt(0) as Splitter;
        Assert.NotNull(splitter);
        float before = splitter.PaneSizes[0];

        // The wide one.
        stack.SelectedIndex = 1;
        bed.Lay();
        Assert.True(Near(splitter.PaneSizes[0], before));

        // Snapped to the pixel.
        Assert.True(Near(stack.Size.X, before, 0.01));
        Assert.Equal(Overflow.Hidden, stack.LayoutStyle.OverflowX);
        Assert.Equal(Overflow.Hidden, stack.LayoutStyle.OverflowY);
    }

    [Fact]
    public void AClosablePanelsTabShowsItsClosePartChosenOrHoveredItOrAMiddleClickClosesThePanel()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Register(PanelNamed("fixed", string.Empty, false)));
        string[] tabbed = ["fixed", "hierarchy", "inspector"];
        foreach (string id in tabbed)
        {
            Assert.True(bed.Controller.Edit(l => l.InsertTab(id, bed.Central)).Ok);
        }

        bed.Lay();
        TabBar bar = ((TabView)bed.Space.WidgetOf(bed.Central)!).Bar;
        Assert.Equal(3, bar.TabCount);

        // The inspector.
        bar.SelectByUser(2);
        bed.Lay();
        Assert.Equal(TabCloseDisplay.Hover, bar.CloseDisplay);

        // It cannot be closed.
        Assert.False(bar.GetTab(0)!.ClosePart.Displayed);

        // Its room kept, shown when hovered.
        Assert.True(bar.GetTab(1)!.ClosePart.Displayed);
        Assert.False(bar.GetTab(1)!.ClosePart.Visible);

        // The chosen tab's.
        Assert.True(bar.GetTab(2)!.ClosePart.Visible);

        EventDispatcher d = bed.Root.EventDispatcher!;
        Rect close = bar.GetTab(2)!.ClosePart.ScreenBounds;
        Float2 at = Centre(close);
        _ = d.InjectMouseMove(at);
        _ = d.InjectMouseDown(at, MouseButton.Left);
        _ = d.InjectMouseUp(at, MouseButton.Left);
        Assert.Equal(Docking.NoDock, bed.StackOf("inspector"));
        bed.Lay();

        Assert.Equal(2, bar.TabCount);

        void MiddleClick(int index)
        {
            Float2 on = Centre(bar.GetTab(index)!.ScreenBounds);
            _ = d.InjectMouseMove(on);
            _ = d.InjectMouseDown(on, MouseButton.Middle);
            _ = d.InjectMouseUp(on, MouseButton.Middle);
            bed.Lay();
        }

        // The fixed panel: nothing.
        MiddleClick(0);
        Assert.NotEqual(Docking.NoDock, bed.StackOf("fixed"));
        MiddleClick(1);
        Assert.Equal(Docking.NoDock, bed.StackOf("hierarchy"));
        Assert.NotEqual(Docking.NoDock, bed.StackOf("fixed"));
    }

    /// A panel whose description gives no title is titled by its id, on its tab and in the stack's
    /// name (the Move to menu's).
    [Fact]
    public void APanelWithNoTitleIsTitledByItsId()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Register(PanelNamed("untitled")));
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("untitled", bed.Central, DockSide.End)).Ok);
        Assert.True(bed.Controller.Edit(l => l.InsertTab("scene", bed.Central)).Ok);
        bed.Lay();
        TabPage? page = bed.Space.PageOf("untitled");
        Assert.NotNull(page);
        Assert.Equal("untitled", page.Title);
        TabView view = (TabView)bed.Space.WidgetOf(bed.StackOf("untitled"))!;
        Assert.Equal("untitled", view.Bar.GetTab(0)!.Text);

        // The scene's tab names it in the menu of where the scene may go.
        Tab scene = ((TabView)bed.Space.WidgetOf(bed.Central)!).Bar.GetTab(0)!;
        Menu? menu = bed.Space.OpenMoveTo("scene", scene, default);
        Assert.NotNull(menu);
        Menu? into = null;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuSubItem sub)
                && string.Equals(sub.Text, "Into", StringComparison.Ordinal))
            {
                into = sub.SubMenu;
            }
        }

        Assert.NotNull(into);
        bool named = false;
        for (int i = 0; i < into.ChildCount; i++)
        {
            named = named
                || ((into.GetChildAt(i) is MenuItem item)
                    && string.Equals(item.Text, "untitled", StringComparison.Ordinal));
        }

        Assert.True(named);
        menu.Close();
    }

    [Fact]
    public void APanelAsksBeforeItClosesByItsTabOrTheControllerCloseNowClosesItWithoutAsking()
    {
        int asked = 0;
        bool agrees = false;
        using SpaceBed bed = new SpaceBed();
        DockPanelDescription document = PanelNamed("document");
        document.CanClose = () =>
        {
            asked++;
            return agrees;
        };

        Assert.True(bed.Controller.Register(document));
        Assert.True(bed.Controller.Edit(l => l.InsertTab("document", bed.Central)).Ok);
        bed.Lay();

        Assert.False(bed.Controller.Close("document").Ok);
        Assert.Equal(1, asked);
        Assert.NotEqual(Docking.NoDock, bed.StackOf("document"));

        // Its tab's close part asks the same.
        TabBar bar = ((TabView)bed.Space.WidgetOf(bed.Central)!).Bar;
        Assert.Equal(1, bar.TabCount);
        Float2 at = Centre(bar.GetTab(0)!.ClosePart.ScreenBounds);
        EventDispatcher d = bed.Root.EventDispatcher!;
        _ = d.InjectMouseMove(at);
        _ = d.InjectMouseDown(at, MouseButton.Left);
        _ = d.InjectMouseUp(at, MouseButton.Left);
        Assert.Equal(2, asked);
        Assert.NotEqual(Docking.NoDock, bed.StackOf("document"));

        // The user agreed elsewhere.
        Assert.True(bed.Controller.CloseNow("document").Ok);
        Assert.Equal(2, asked);
        Assert.Equal(Docking.NoDock, bed.StackOf("document"));

        Assert.True(bed.Controller.Show("document").Ok);
        agrees = true;
        Assert.True(bed.Controller.Close("document").Ok);
        Assert.Equal(3, asked);
        Assert.Equal(Docking.NoDock, bed.StackOf("document"));
    }

    [Fact]
    public void APanelUnregisteredLeavesTheLayoutWithoutAskingItsContentPlaceAndDescriptionGone()
    {
        int asked = 0;
        using SpaceBed bed = new SpaceBed();
        DockPanelDescription document = PanelNamed("document");
        document.CanClose = () =>
        {
            asked++;
            return false;
        };

        int before = bed.Controller.Panels.Count;
        Assert.True(bed.Controller.Register(document));
        Assert.Equal(before + 1, bed.Controller.Panels.Count);

        // In the order they came.
        Assert.Equal("document", bed.Controller.Panels[before].Id);
        Assert.True(bed.Controller.Edit(l => l.InsertTab("document", bed.Central)).Ok);
        bed.Lay();
        Node? content = bed.Controller.Content("document");
        Assert.NotNull(content);
        Assert.NotNull(content.Parent);

        Assert.True(bed.Controller.Unregister("document"));
        Assert.Equal(0, asked);
        Assert.Equal(Docking.NoDock, bed.StackOf("document"));

        // No place kept.
        Assert.Null(bed.Controller.Layout.FindHidden("document"));
        Assert.Null(bed.Controller.Describe("document"));
        Assert.Equal(before, bed.Controller.Panels.Count);
        Assert.False(bed.Controller.HasContent("document"));
        Assert.Null(content.Parent);
        Assert.False(bed.Controller.Show("document").Ok);
        Assert.False(bed.Controller.Unregister("document"));
        bed.Lay();
        Assert.Null(bed.Space.PageOf("document"));
    }

    [Fact]
    public void ADockedPanelsTitleAndTabClassesChangeWhereItShowsAPanelNotRegisteredHasNoneToChange()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Edit(l => l.InsertTab("scene", bed.Central)).Ok);
        bed.Lay();
        TabPage? page = bed.Space.PageOf("scene");
        Assert.NotNull(page);
        Assert.NotNull(page.Tab);
        Assert.Equal("Scene", page.Tab.Text);

        Assert.True(bed.Controller.SetTitle("scene", "Scene*"));
        Assert.True(bed.Controller.SetTabClasses("scene", "dirty active"));

        // The same page, told.
        Assert.Equal(page, bed.Space.PageOf("scene"));
        Assert.Equal("Scene*", page.Tab.Text);
        Assert.True(page.Tab.HasClass("dirty"));
        Assert.True(page.Tab.HasClass("active"));
        Assert.True(bed.Controller.SetTabClasses("scene", "active"));
        Assert.False(page.Tab.HasClass("dirty"));
        Assert.Equal("Scene*", bed.Controller.Describe("scene")!.Title);

        Assert.False(bed.Controller.SetTitle("nowhere", "Nowhere"));
        Assert.False(bed.Controller.SetTabClasses("nowhere", "dirty"));

        // Shown again elsewhere, it keeps them.
        Assert.True(bed.Controller.Close("scene").Ok);
        Assert.True(bed.Controller.Show("scene").Ok);
        bed.Lay();
        TabPage? again = bed.Space.PageOf("scene");
        Assert.NotNull(again);
        Assert.NotNull(again.Tab);
        Assert.Equal("Scene*", again.Tab.Text);
        Assert.True(again.Tab.HasClass("active"));
    }

    [Fact]
    public void TheActivePanelIsTheChosenOneOfTheStackTheFocusWentIntoItFollowsATabChosenThereAndAClose()
    {
        List<string> heard = [];
        using SpaceBed bed = new SpaceBed();

        // Contents that take the focus.
        string[] ids = ["first", "second", "side"];
        foreach (string id in ids)
        {
            Assert.True(bed.Controller.Register(new DockPanelDescription
            {
                Id = id,
                Factory = () => new Button(),
            }));
        }

        Assert.True(bed.Controller.Edit(l => l.InsertTab("first", bed.Central)).Ok);
        Assert.True(bed.Controller.Edit(l => l.InsertTab("second", bed.Central)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("side", bed.Central, DockSide.Start, 0.25f)).Ok);
        bed.Lay();
        bed.Controller.SetOnActiveChanged(heard.Add);

        // The focus was in no stack yet.
        Assert.Equal(string.Empty, bed.Controller.ActivePanel);

        TabView central = (TabView)bed.Space.WidgetOf(bed.Central)!;

        void FocusIn(string panel)
        {
            TabPage? page = bed.Space.PageOf(panel);
            Assert.NotNull(page);
            Assert.Equal(1, page.ChildCount);
            page.GetChildAt(0)!.RequestFocus();
        }

        Assert.Equal(
            bed.Space.PageOf("second"), central.GetPage(central.SelectedIndex) as TabPage);
        FocusIn("second");
        Assert.Equal("second", bed.Controller.ActivePanel);
        Assert.Single(heard);

        // A tab chosen in the active stack.
        central.Bar.SelectByUser(0);
        bed.Lay();
        Assert.Equal("first", bed.Controller.ActivePanel);

        // Into another stack.
        FocusIn("side");
        Assert.Equal("side", bed.Controller.ActivePanel);

        // A tab chosen in a stack the focus is not in: no change.
        central.Bar.SelectByUser(1);
        bed.Lay();
        Assert.Equal("side", bed.Controller.ActivePanel);
        Assert.Equal(3, heard.Count);

        // Its stack went with it: none is active.
        Assert.True(bed.Controller.Close("side").Ok);
        Assert.Equal(string.Empty, bed.Controller.ActivePanel);
        Assert.Equal(4, heard.Count);
        Assert.Equal(string.Empty, heard[3]);

        bed.Lay();
        FocusIn("second");
        Assert.Equal("second", bed.Controller.ActivePanel);

        // Its stack's next chosen panel.
        Assert.True(bed.Controller.Close("second").Ok);
        Assert.Equal("first", bed.Controller.ActivePanel);
        Assert.Equal("first", heard[^1]);
    }

    [Fact]
    public void ContentTallerThanTheSpaceIsClippedTheSplitKeepingTheSpacesSizeAndEveryStripItsHeight()
    {
        using SpaceBed bed = new SpaceBed();

        // A panel far taller than the space (a long tree, a page with a large picture).
        Assert.True(bed.Controller.Register(new DockPanelDescription
        {
            Id = "tall",
            Title = "Tall",
            Factory = () =>
            {
                Panel content = new Panel();
                content.EditLayoutStyle(s => s.Height = LayoutLength.Px(3000.0f));
                return content;
            },
        }));

        Assert.True(bed.Controller.Edit(l => l.InsertTab("tall", bed.Central)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("console", bed.Central, DockSide.Bottom, 0.3f)).Ok);
        bed.Lay();
        Assert.True(bed.Space.ChildCount >= 1);
        Splitter? splitter = bed.Space.GetChildAt(0) as Splitter;
        Assert.NotNull(splitter);

        // The space's, not 3000 and more.
        Assert.True(Near(splitter.Size.Y, 600.0f));
        TabView? central = bed.Space.WidgetOf(bed.Central) as TabView;
        TabView? bottom = bed.Space.WidgetOf(bed.StackOf("console")) as TabView;
        Assert.NotNull(central);
        Assert.NotNull(bottom);
        float bottomEnd = bottom.Position.Y + bottom.Size.Y;

        // In the space.
        Assert.True((bottomEnd <= 600.0f) || Near(bottomEnd, 600.0f));

        // The tall page's strip keeps the height of the short one's: the page shrinks, not the
        // strip.
        Assert.True(bottom.Bar.Size.Y > 0.0f);
        Assert.True(Near(central.Bar.Size.Y, bottom.Bar.Size.Y));
    }

    /// The kept entry's kind was never brought up to date when an id came back as another kind (a
    /// layout read from a file numbers its nodes afresh), so every ShowLayout rebuilt its widget.
    [Fact]
    public void ALayoutAdoptedWhereAnIdIsNowAnotherKindBuildsItOnceThenKeepsIt()
    {
        using SpaceBed bed = new SpaceBed();
        Assert.True(bed.Controller.Edit(l => l.InsertTab("scene", bed.Central)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("hierarchy", bed.Central, DockSide.Start, 0.25f)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertAtEdge("console", l.MainSurface, DockSide.Start, 0.2f)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertAtEdge("log", l.MainSurface, DockSide.Start, 0.2f)).Ok);
        bed.Lay();

        // Another layout, built otherwise, in which some id the shown one has is another kind.
        DockLayout other = new DockLayout();
        Assert.True(other.InsertAtEdge(
            "console", other.MainSurface, DockSide.End, 0.3f).Ok);

        // Across: a new split.
        Assert.True(other.InsertBeside(
            "log", other.StackOf("console"), DockSide.Bottom, 0.5f).Ok);
        Assert.True(other.InsertTab("scene", other.CentralStack).Ok);
        DockNodeId swapped = Docking.NoDock;
        foreach (DockNode node in other.Nodes)
        {
            DockNode? shown = bed.Controller.Layout.FindNode(node.Id);
            if ((shown != null) && (shown.Kind != node.Kind))
            {
                swapped = node.Id;
            }
        }

        Assert.NotEqual(Docking.NoDock, swapped);

        Assert.True(bed.Controller.Adopt(other).Ok);
        bed.Lay();
        UIWidget? built = bed.Space.WidgetOf(swapped);
        Assert.NotNull(built);

        // A widget built again would not have it.
        built.AddClass("test-mark");
        bed.Space.ShowLayout();
        bed.Lay();
        Assert.NotNull(bed.Space.WidgetOf(swapped));

        // Kept, not built again.
        Assert.True(bed.Space.WidgetOf(swapped)!.HasClass("test-mark"));
    }
}
