using Diligent.Core;
using Diligent.GUI;
using Xunit;
using Panel = Diligent.GUI.Panel;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// EditorDock: the shared panels by the ids saved layouts and the MCP tools name, their titles
/// and which may close; the default layout (Project central, Assets and Console under it side by
/// side, at their shares, the MCP panel a tab behind the Console); a layout that places none puts
/// each at its default place; the Project panel's content the open project's page or the welcome
/// wherever the panel shows; Assets' and Console's what their contents make, else an empty panel;
/// Reset Layout; a project's layout taken from its store, else the default, and captured into it;
/// closed, the area gone and the panels kept for an Open after; and with a host that opens
/// windows, the floats in windows of their own, closed with the dock.
public class EditorDockTests
{
    [Fact]
    public void TheSharedPanelsByTheirIdsTheProjectPanelCentralAndFixedAssetsAndConsoleUnderItSideBySide()
    {
        using DockBed bed = new DockBed();
        EditorDock dock = bed.Dock;
        Assert.NotNull(dock.Area);
        Assert.Same(bed.Into, dock.Area.Parent);
        Assert.Same(dock.Controller, dock.Area.Controller);

        // No host to open windows.
        Assert.False(dock.FloatsInWindows);
        Assert.Null(dock.Area.Windows);

        DockLayout layout = bed.Layout;
        DockNodeId central = layout.CentralStack;
        Assert.Equal(central, layout.StackOf(EditorDock.PanelProject));

        DockNodeId assets = layout.StackOf(EditorDock.PanelAssets);
        DockNodeId console = layout.StackOf(EditorDock.PanelConsole);
        Assert.NotEqual(Docking.NoDock, assets);
        Assert.NotEqual(Docking.NoDock, console);

        // Side by side, both shown.
        Assert.NotEqual(assets, console);
        Assert.NotEqual(central, assets);
        Assert.NotEqual(central, console);

        // Under the document: a split one above another, the document 70% of the height.
        DockNode? column = bed.ParentOf(central);
        Assert.NotNull(column);
        Assert.Equal(DockAxis.Vertical, column.Axis);
        Assert.Equal(2, column.Children.Count);
        Assert.Equal(central, column.Children[0]);
        Assert.True(Near(column.Weights[0], 0.7f));
        Assert.True(Near(column.Weights[1], 0.3f));

        // The pane: Assets then the Console side by side, Assets 65% of it.
        DockNode? pane = bed.ParentOf(assets);
        Assert.NotNull(pane);
        Assert.Same(bed.ParentOf(console), pane);
        Assert.Equal(column.Children[1], pane.Id);
        Assert.Equal(DockAxis.Horizontal, pane.Axis);
        Assert.Equal(2, pane.Children.Count);
        Assert.Equal(assets, pane.Children[0]);
        Assert.Equal(console, pane.Children[1]);
        Assert.True(Near(pane.Weights[0], 0.65f));
        Assert.True(Near(pane.Weights[1], 0.35f));

        DockController controller = dock.Controller;

        // And the Profiler, a page closed until shown.
        Assert.Equal(5, controller.Panels.Count);

        DockPanelDescription? project = controller.Describe(EditorDock.PanelProject);
        Assert.NotNull(project);
        Assert.Equal("Project", project.Title);
        Assert.False(project.Closable);
        Assert.False(controller.Close(EditorDock.PanelProject).Ok);
        Assert.Equal(central, layout.StackOf(EditorDock.PanelProject));
        Assert.Equal("Assets", controller.Describe(EditorDock.PanelAssets)!.Title);
        Assert.True(controller.Describe(EditorDock.PanelAssets)!.Closable);
        Assert.Equal("Console", controller.Describe(EditorDock.PanelConsole)!.Title);
        Assert.True(controller.Describe(EditorDock.PanelConsole)!.Closable);

        // The MCP panel a tab behind the Console, which stays in front.
        Assert.Equal(console, layout.StackOf(EditorDock.PanelMcp));
        DockNode tabs = layout.FindNode(console)!;
        Assert.Equal(2, tabs.Panels.Count);
        Assert.Equal(EditorDock.PanelConsole, tabs.Panels[0]);
        Assert.Equal(EditorDock.PanelMcp, tabs.Panels[1]);
        Assert.Equal(EditorDock.PanelConsole, tabs.Panels[(int)tabs.Active]);
        Assert.Equal("MCP", controller.Describe(EditorDock.PanelMcp)!.Title);
        Assert.True(controller.Describe(EditorDock.PanelMcp)!.Closable);
    }

    [Fact]
    public void ALayoutThatPlacesNoPanelPutsTheProjectCentralAndAssetsAndConsoleAtTheBottom()
    {
        using DockBed bed = new DockBed();
        Assert.True(bed.Dock.Controller.Adopt(new DockLayout()).Ok);

        DockLayout layout = bed.Layout;
        DockNodeId central = layout.CentralStack;
        Assert.Equal(central, layout.StackOf(EditorDock.PanelProject));

        // Each along the main surface's bottom edge: in the column under the document.
        DockNode? column = bed.ParentOf(central);
        Assert.NotNull(column);
        Assert.Equal(DockAxis.Vertical, column.Axis);

        int at = column.Children.IndexOf(central);
        int assets = column.Children.IndexOf(layout.StackOf(EditorDock.PanelAssets));
        int console = column.Children.IndexOf(layout.StackOf(EditorDock.PanelConsole));
        Assert.True(assets > at);
        Assert.True(console > at);
    }

    [Fact]
    public void TheProjectPanelShowsTheWelcomeTheOpenProjectsPageWhileOneIsOpenTheWelcomeAgainAfter()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        Node? holder = controller.Content(EditorDock.PanelProject);
        Assert.NotNull(holder);
        Assert.True(((UIWidget)holder).HasClass("project-panel"));
        Assert.Equal(1, holder.ChildCount);
        Assert.Same(bed.Welcome, holder.GetChildAt(0));

        Label page = new Label();
        bed.Dock.SetProjectContent(page);
        Assert.Equal(1, holder.ChildCount);
        Assert.Same(page, holder.GetChildAt(0));
        Assert.Null(bed.Welcome.Parent);

        // Moved to another stack, the panel keeps its content: the same holder.
        Assert.True(controller.Edit(l => Docking.ApplyDrop(l, EditorDock.PanelProject,
            new DockDrop(DockDropKind.Tab, l.StackOf(EditorDock.PanelAssets), Docking.NoDock, 0,
                DockSide.Start))).Ok);
        Assert.Equal(bed.Layout.StackOf(EditorDock.PanelAssets),
            bed.Layout.StackOf(EditorDock.PanelProject));
        Assert.Same(holder, controller.Content(EditorDock.PanelProject));
        Assert.Same(page, holder.GetChildAt(0));

        bed.Dock.SetProjectContent(null);
        Assert.Equal(1, holder.ChildCount);
        Assert.Same(bed.Welcome, holder.GetChildAt(0));
        Assert.Null(page.Parent);

        // The welcome made once, kept after.
        Assert.Equal(1, bed.WelcomesMade);
    }

    [Fact]
    public void AssetsAndConsoleAreWhatTheirContentsMakeElseAnEmptyPanel()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        Assert.Same(bed.Assets, controller.Content(EditorDock.PanelAssets));

        // Given nothing: an empty panel.
        Node? console = controller.Content(EditorDock.PanelConsole);
        Assert.NotNull(console);
        Assert.IsType<Panel>(console);
        Assert.Equal(0, console.ChildCount);
    }

    [Fact]
    public void ResetLayoutTakesTheDefaultAgainAClosedPanelShownWhereItBelongs()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        Assert.True(controller.Close(EditorDock.PanelConsole).Ok);
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf(EditorDock.PanelConsole));

        // The Project panel tabbed in with Assets: the central stack left empty.
        Assert.True(controller.Edit(l =>
            l.MoveToTab(EditorDock.PanelProject, l.StackOf(EditorDock.PanelAssets))).Ok);
        Assert.NotEqual(bed.Layout.CentralStack, bed.Layout.StackOf(EditorDock.PanelProject));

        bed.Dock.ResetLayout();
        DockLayout layout = bed.Layout;
        Assert.Equal(layout.CentralStack, layout.StackOf(EditorDock.PanelProject));

        DockNodeId assets = layout.StackOf(EditorDock.PanelAssets);
        DockNodeId console = layout.StackOf(EditorDock.PanelConsole);
        Assert.NotEqual(Docking.NoDock, console);
        Assert.NotEqual(assets, console);

        // Beside Assets again.
        Assert.Same(bed.ParentOf(assets), bed.ParentOf(console));
        Assert.Equal(DockAxis.Horizontal, bed.ParentOf(assets)!.Axis);
    }

    /// The layout a project opens with: its store's, over whatever the dock showed; a store with
    /// none captured, or none, the default. A capture is the dock's layout, a copy.
    [Fact]
    public void TakeLayoutTakesTheStoresLayoutElseTheDefault()
    {
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();

        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        DockLayout layout = bed.Layout;

        // The console tabbed in with the assets: an arrangement the default does not make.
        Assert.True(controller.Edit(l =>
            l.MoveToTab(EditorDock.PanelConsole, l.StackOf(EditorDock.PanelAssets))).Ok);

        SettingsStore store = new SettingsStore();
        bed.Dock.CaptureLayout(store);

        EditorDockLayoutSettings? section = store.Find<EditorDockLayoutSettings>();
        Assert.NotNull(section);
        Assert.True(section.Captured);
        Assert.NotSame(layout, section.Document.Layout);
        Assert.Equal(section.Document.Layout.StackOf(EditorDock.PanelAssets),
            section.Document.Layout.StackOf(EditorDock.PanelConsole));

        // Shown otherwise, then taken from the store: the store's.
        bed.Dock.ResetLayout();
        Assert.NotEqual(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));
        bed.Dock.TakeLayout(store);
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));
        Assert.Equal(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));

        // A store with none captured: the default, over the store's.
        bed.Dock.TakeLayout(new SettingsStore());
        DockNodeId assets = layout.StackOf(EditorDock.PanelAssets);
        DockNodeId console = layout.StackOf(EditorDock.PanelConsole);
        Assert.NotEqual(Docking.NoDock, console);
        Assert.NotEqual(assets, console);

        // Beside the assets, as the default has it.
        Assert.Same(bed.ParentOf(assets), bed.ParentOf(console));

        // No store: the default too.
        bed.Dock.TakeLayout(store);
        Assert.Equal(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));
        bed.Dock.TakeLayout(null);
        Assert.NotEqual(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));
        Assert.Equal(layout.CentralStack, layout.StackOf(EditorDock.PanelProject));
    }

    [Fact]
    public void ClosedTheAreaGoesAndThePanelsStayForAnOpenAfter()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        Node? holder = controller.Content(EditorDock.PanelProject);
        bed.Dock.Close();
        Assert.Null(bed.Dock.Area);
        Assert.Equal(0, bed.Into.ChildCount);
        Assert.False(bed.Dock.FloatsInWindows);
        Assert.Equal(bed.Layout.CentralStack, bed.Layout.StackOf(EditorDock.PanelProject));

        // Again: nothing left to close.
        bed.Dock.Close();

        Panel other = new Panel();
        bed.Root.AddChild(other);
        bed.Dock.Open(other, null, new EditorDockContents());
        Assert.Same(other, bed.Dock.Area!.Parent);

        // Registered once: the Profiler and MCP among them.
        Assert.Equal(5, controller.Panels.Count);
        Assert.Same(holder, controller.Content(EditorDock.PanelProject));

        // The welcome kept.
        Assert.Same(bed.Welcome, holder!.GetChildAt(0));
    }

    [Fact]
    public void WithAHostThatOpensWindowsAFloatOpensAWindowOfItsOwnClosedWithTheDock()
    {
        using DockWindowsBed bed = new DockWindowsBed();
        EditorDock dock = bed.Dock;
        Assert.True(bed.Host.CanOpenWindows);
        Assert.True(dock.FloatsInWindows);
        Assert.NotNull(dock.Area!.Windows);
        bed.Frame();
        Assert.Equal(1, bed.Host.WindowCount);

        Assert.True(dock.Controller.Edit(l => l.Float(EditorDock.PanelConsole,
            new Rectangle(100.0f, 80.0f, 300.0f, 200.0f))).Ok);
        bed.Frame();

        // The Console's float in a window of its own, not over the main window.
        Assert.Equal(2, bed.Host.WindowCount);
        Assert.Single(bed.Opened);
        Assert.Equal(0, dock.Area.FloatCount);

        dock.Close();
        Assert.Equal(1, bed.Closed);
        Assert.Equal(1, bed.Host.WindowCount);
        Assert.False(dock.FloatsInWindows);
        Assert.Equal(0, bed.Into.ChildCount);
    }

    [Fact]
    public void AClosedConsoleOrAssetsComesBackWhereItBelongsTheRestOfTheLayoutKept()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;

        // Moved first, so a reset would show: Assets beside the Project panel instead of under
        // it.
        Assert.True(controller.Edit(l =>
            l.MoveBeside(EditorDock.PanelAssets, l.CentralStack, DockSide.End, 0.3f)).Ok);
        DockNodeId assetsStack = bed.Layout.StackOf(EditorDock.PanelAssets);
        Assert.True(controller.Close(EditorDock.PanelConsole).Ok);
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf(EditorDock.PanelConsole));
        bed.Dock.BringToFront(EditorDock.PanelConsole);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf(EditorDock.PanelConsole));

        // Not reset.
        Assert.Equal(assetsStack, bed.Layout.StackOf(EditorDock.PanelAssets));

        Assert.True(controller.Close(EditorDock.PanelAssets).Ok);
        bed.Dock.BringToFront(EditorDock.PanelAssets);
        Assert.NotEqual(Docking.NoDock, bed.Layout.StackOf(EditorDock.PanelAssets));
    }

    /// BringToFront shows a closed panel where it belongs, and puts a docked one's tab in front
    /// of the tab before it in its stack (Show alone refuses a docked panel): an asset slot's
    /// Reveal reaches the Assets panel either way.
    [Fact]
    public void BringToFrontShowsAClosedPanelAndPutsADockedOnesTabInFront()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        Assert.True(controller.Close(EditorDock.PanelAssets).Ok);
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf(EditorDock.PanelAssets));
        bed.Dock.BringToFront(EditorDock.PanelAssets);

        DockNodeId stack = bed.Layout.StackOf(EditorDock.PanelAssets);
        Assert.NotEqual(Docking.NoDock, stack);

        // The Console tabbed into its stack, in front of it.
        Assert.True(controller.Edit(l => l.MoveToTab(EditorDock.PanelConsole, stack)).Ok);
        Assert.True(controller.Edit(l => l.Activate(EditorDock.PanelConsole)).Ok);

        DockNode? node = bed.Layout.FindNode(bed.Layout.StackOf(EditorDock.PanelAssets));
        Assert.NotNull(node);
        Assert.Equal(2, node.Panels.Count);
        Assert.Equal(EditorDock.PanelConsole, node.Panels[(int)node.Active]);

        bed.Dock.BringToFront(EditorDock.PanelAssets);
        node = bed.Layout.FindNode(bed.Layout.StackOf(EditorDock.PanelAssets));

        // Its tab in front.
        Assert.Equal(EditorDock.PanelAssets, node!.Panels[(int)node.Active]);
    }

    /// The Profiler is a page: out of the default layout until presented, then in the page area,
    /// and to the front when presented again behind another tab.
    [Fact]
    public void TheProfilerIsAPageOutOfTheDefaultLayoutUntilPresentedThenInThePageAreaAndToTheFront()
    {
        using DockBed bed = new DockBed();
        DockController controller = bed.Dock.Controller;
        DockPanelDescription? profiler = controller.Describe(EditorDock.PanelProfiler);
        Assert.NotNull(profiler);
        Assert.Equal("Profiler", profiler.Title);
        Assert.True(profiler.Default.Central);
        Assert.Equal(Docking.NoDock, bed.Layout.StackOf(EditorDock.PanelProfiler));

        bed.Dock.BringToFront(EditorDock.PanelProfiler);
        Assert.Equal(bed.Layout.CentralStack, bed.Layout.StackOf(EditorDock.PanelProfiler));

        // Presented again behind the Project panel's tab: to the front.
        Assert.True(controller.Edit(l => l.Activate(EditorDock.PanelProject)).Ok);
        bed.Dock.BringToFront(EditorDock.PanelProfiler);

        DockNode? central = bed.Layout.FindNode(bed.Layout.CentralStack);
        Assert.NotNull(central);
        Assert.Equal(EditorDock.PanelProfiler, central.Panels[(int)central.Active]);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-4f;
}
