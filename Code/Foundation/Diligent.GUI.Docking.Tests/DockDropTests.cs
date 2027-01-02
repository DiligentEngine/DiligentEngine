// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using Diligent.Core;
using Xunit;
using static Diligent.GUI.DockingTests.DockingFixtures;

/// Drag to dock within one window: a tab torn from a stack's strip carries its panel; over a strip
/// it goes in at a tab's place, over a stack's middle into it, over its edge band beside it, over
/// the surface's band along the whole edge. Each drop is the layout's move, tried on a copy first:
/// the preview is where the panel would be, and a move the layout refuses shows its reason and
/// does nothing. Meanwhile the torn tab dims (or its strip closes up, as the theme says), shown
/// again as the layout has it when the drag ends. A stack's grip (its strip's list button) carries
/// the whole stack the same ways, and lists its tabs when clicked; the cross past it closes every
/// closable panel of the stack.
public class DockDropTests
{
    [Fact]
    public void OverAStacksMiddleThePanelTabsIntoItThePreviewIsTheStack()
    {
        using DockBed bed = new DockBed();
        DockNodeId hierarchy = bed.StackOf("hierarchy");
        bed.Tear("inspector");
        Rect stack = Bounds(bed.Space.WidgetOf(hierarchy)!);
        Float2 middle = Centre(stack);
        bed.Over(middle);
        Assert.Equal(bed.Space.WidgetOf(hierarchy), bed.D.DropTarget);
        Assert.True(bed.Preview(out Rect preview));
        Assert.True(Near(preview.X, stack.X, 0.02));
        Assert.True(Near(preview.Width, stack.Width, 0.05));

        // Nothing moved yet.
        Assert.NotEqual(hierarchy, bed.Controller.Layout.StackOf("inspector"));
        bed.Release(middle);
        Assert.Equal(hierarchy, bed.StackOf("inspector"));
        Assert.False(bed.Preview(out preview));
        Assert.NotNull(bed.Space.PageOf("inspector"));
    }

    [Fact]
    public void OverAStacksEdgeBandThePanelGoesBesideItThePreviewItsHalf()
    {
        using DockBed bed = new DockBed();
        DockNodeId console = bed.StackOf("console");
        bed.Tear("inspector");
        Rect stack = Bounds(bed.Space.WidgetOf(console)!);

        // In its band (64).
        Float2 right = new Float2(
            stack.X + stack.Width - 30.0f, stack.Y + (stack.Height * 0.5f));
        bed.Over(right);
        Assert.True(bed.Preview(out Rect preview));
        Assert.True(Near(preview.X, stack.X + (stack.Width * 0.5f), 0.03));
        Assert.True(Near(preview.Width, stack.Width * 0.5f, 0.05));
        bed.Release(right);
        DockNodeId inspector = bed.StackOf("inspector");
        Assert.NotEqual(Docking.NoDock, inspector);
        Assert.NotEqual(console, inspector);
        DockLayout layout = bed.Controller.Layout;
        DockNode? split = layout.FindNode(layout.FindNode(inspector)!.Parent);
        Assert.NotNull(split);
        Assert.Equal(DockAxis.Horizontal, split.Axis);
        Assert.Equal(console, split.Children[0]);
        Assert.Equal(inspector, split.Children[1]);
    }

    [Fact]
    public void OverTheSurfacesBandThePanelGoesAlongTheWholeEdge()
    {
        using DockBed bed = new DockBed();
        bed.Tear("inspector");

        // Over the central strip, in the band's outer third (20 / 3).
        Float2 top = new Float2(400.0f, 4.0f);

        // Down the left side, over the hierarchy's body: the surface's band too.
        bed.Over(new Float2(6.0f, 300.0f));
        Assert.Equal(bed.Space, bed.D.DropTarget);
        bed.Over(top);

        // The strip under it, which leaves the band its due.
        Assert.NotNull(bed.D.DropTarget);
        Assert.True(bed.Preview(out Rect preview));
        Assert.True(Near(preview.Y, 0.0f));
        Assert.True(Near(preview.Width, 800.0f));

        // A quarter.
        Assert.True(Near(preview.Height, 150.0f, 0.05));
        bed.Release(top);
        DockLayout layout = bed.Controller.Layout;
        DockNode? root = layout.FindNode(layout.FindSurface(layout.MainSurface)!.Root);
        Assert.NotNull(root);
        Assert.Equal(DockAxis.Vertical, root.Axis);
        Assert.Equal(bed.StackOf("inspector"), root.Children[0]);
    }

    [Fact]
    public void OverAStripThePanelGoesInAtATabsPlaceCountedAsTheTabsAre()
    {
        using DockBed bed = new DockBed();

        // Into the console's strip, before the console.
        bed.Tear("scene");
        Rect consoleTab = Bounds(bed.TabOf("console")!);
        Float2 before = new Float2(consoleTab.X + 10.0f, consoleTab.Y + 10.0f);
        bed.Over(before);
        Assert.Equal(bed.ViewOf("console")!.Bar, bed.D.DropTarget);
        bed.Release(before);
        DockNode? stack = bed.Controller.Layout.FindNode(bed.StackOf("console"));
        Assert.NotNull(stack);
        Assert.Equal(2, stack.Panels.Count);
        Assert.Equal("scene", stack.Panels[0]);
        Assert.Equal("console", stack.Panels[1]);
        bed.Lay();

        // Within its own strip, torn and dropped after the console: last.
        bed.Tear("scene");
        Rect after = Bounds(bed.TabOf("console")!);
        Float2 end = new Float2(after.X + after.Width - 5.0f, after.Y + 10.0f);
        bed.Over(end);
        bed.Release(end);
        stack = bed.Controller.Layout.FindNode(bed.StackOf("console"));
        Assert.Equal("console", stack!.Panels[0]);
        Assert.Equal("scene", stack.Panels[1]);
    }

    [Fact]
    public void AMoveTheLayoutRefusesShowsItsReasonNoPreviewAndDoesNothingEscapeLeavesItAsItWas()
    {
        using DockBed bed = new DockBed();
        DockNodeId hierarchy = bed.StackOf("hierarchy");
        Assert.True(bed.Controller.Edit(
            l => l.SetStackFlags(hierarchy, Docking.DockStackNoTabs)).Ok);
        bed.Lay();
        bed.Tear("inspector");
        Float2 middle = Centre(Bounds(bed.Space.WidgetOf(hierarchy)!));
        bed.Over(middle);
        Assert.Null(bed.D.DropTarget);
        Assert.NotEqual(string.Empty, bed.D.DropReason);
        Assert.False(bed.Preview(out Rect preview));
        bed.Release(middle);
        Assert.Equal(bed.Controller.Layout.CentralStack, bed.StackOf("inspector"));

        bed.Tear("inspector");
        Float2 console = Centre(Bounds(bed.Space.WidgetOf(bed.StackOf("console"))!));
        bed.Over(console);
        Assert.True(bed.Preview(out preview));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(bed.D.IsDragging);
        Assert.False(bed.Preview(out preview));
        Assert.Equal(bed.Controller.Layout.CentralStack, bed.StackOf("inspector"));
    }

    [Fact]
    public void TheBandsAreTheSheetsThroughTheThemesTokens()
    {
        using DockBed bed = new DockBed();
        StyleManager styles = new StyleManager();
        string css = Docking.DockingSheetCSS()
            + " :root { --dock-edge: 40px; --dock-surface-edge: 12px; }";
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        styles.StyleSheet = sheet;
        styles.ApplyTree(bed.Root);
        Assert.True(Near(bed.Space.EdgeBand, 40.0f));
        Assert.True(Near(bed.Space.SurfaceBand, 12.0f));
    }

    [Fact]
    public void ATornTabClosesUpItsStripANeighbourShownAndEscapeShowsTheStackAsItWas()
    {
        using DockBed bed = new DockBed();
        bed.Space.TornTab = DockTornTab.Close;
        TabView? central = bed.ViewOf("inspector");
        Assert.NotNull(central);
        Tab inspector = bed.TabOf("inspector")!;
        central.SelectedIndex = central.Bar.IndexOf(inspector);
        bed.Lay();
        bed.Tear("inspector");
        Assert.False(inspector.Displayed);

        // The view's, not the layout's.
        Assert.Equal(bed.Space.PageOf("scene"), central.SelectedPage);
        DockNode stack = bed.Controller.Layout.FindNode(bed.StackOf("inspector"))!;
        Assert.Equal("inspector", stack.Panels[(int)stack.Active]);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.True(inspector.Displayed);
        Assert.Equal(bed.Space.PageOf("inspector"), central.SelectedPage);

        // Dropped into another stack: it is there, shown, and its old stack shows what the layout
        // has.
        bed.Tear("inspector");
        Float2 middle = Centre(Bounds(bed.Space.WidgetOf(bed.StackOf("console"))!));
        bed.Over(middle);
        bed.Release(middle);
        Assert.NotNull(bed.TabOf("inspector"));
        Assert.True(bed.TabOf("inspector")!.Displayed);
        Assert.Equal(bed.Space.PageOf("scene"), central.SelectedPage);
    }

    [Fact]
    public void ATornTabDimsByDefaultTheThemesTornTabClosesItUpAStacksOnlyTabDimsItsStack()
    {
        using DockBed bed = new DockBed();
        {
            StyleManager styles = new StyleManager();
            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(Docking.DockingSheetCSS(), sheet);
            styles.StyleSheet = sheet;
            styles.ApplyTree(bed.Root);
            Assert.Equal(DockTornTab.Dim, bed.Space.TornTab);
            string css = Docking.DockingSheetCSS()
                + " :root { --dock-torn-tab: close; }";
            StyleSheet closing = new StyleSheet();
            CSSParser.Parse(css, closing);
            styles.StyleSheet = closing;
            styles.ApplyTree(bed.Root);
            Assert.Equal(DockTornTab.Close, bed.Space.TornTab);
        }

        bed.Space.TornTab = DockTornTab.Dim;
        bed.Tear("inspector");
        Tab inspector = bed.TabOf("inspector")!;
        Assert.True(inspector.Displayed);
        Assert.True(inspector.HasClass("dock-torn"));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(inspector.HasClass("dock-torn"));

        bed.Space.TornTab = DockTornTab.Close;

        // Alone in its stack: the stack dims, the tab stays.
        bed.Tear("hierarchy");
        Assert.True(bed.TabOf("hierarchy")!.Displayed);
        Assert.True(bed.ViewOf("hierarchy")!.HasClass("dock-torn"));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(bed.ViewOf("hierarchy")!.HasClass("dock-torn"));
    }

    [Fact]
    public void ATabMovedAFewPixelsAlongItsStripIsADragAtOnceDroppedFurtherAlongTheLayoutReordersIt()
    {
        using DockBed bed = new DockBed();
        DockNodeId central = bed.Controller.Layout.CentralStack;
        Assert.Equal("scene", bed.Controller.Layout.FindNode(central)!.Panels[0]);
        bed.Space.TornTab = DockTornTab.Close;
        Tab scene = bed.TabOf("scene")!;
        Float2 start = Centre(Bounds(scene));
        _ = bed.D.InjectMouseDown(start, MouseButton.Left);
        bed.Over(new Float2(start.X + 8.0f, start.Y));
        Assert.True(bed.D.IsDragging);

        // Its strip closed up from the first move.
        Assert.False(scene.Displayed);
        bed.Lay();
        Rect inspector = Bounds(bed.TabOf("inspector")!);
        Float2 end = new Float2(inspector.X + inspector.Width - 5.0f, start.Y);
        bed.Over(end);
        bed.Release(end);
        DockNode stack = bed.Controller.Layout.FindNode(central)!;
        Assert.Equal("inspector", stack.Panels[0]);
        Assert.Equal("scene", stack.Panels[1]);
        Assert.True(bed.TabOf("scene")!.Displayed);
    }

    [Fact]
    public void AStacksGripDraggedCarriesTheWholeStackIntoAStackOverItsStripBesideOneByItsEdge()
    {
        {
            using DockBed bed = new DockBed();
            TabView central = bed.ViewOf("scene")!;

            // Scene and inspector.
            GrabStack(bed, "scene");

            // The stack dims while it is carried.
            Assert.True(central.HasClass("dock-torn"));
            Assert.Null(bed.ViewOf("hierarchy")!.Bar.TabListMenu);
            Float2 strip = Centre(Bounds(bed.TabOf("hierarchy")!));
            bed.Over(strip);
            Assert.Equal(bed.ViewOf("hierarchy")!.Bar, bed.D.DropTarget);
            Assert.True(bed.Preview(out Rect preview));
            bed.Release(strip);
            DockNode into = bed.Controller.Layout.FindNode(bed.StackOf("hierarchy"))!;
            Assert.Equal(3, into.Panels.Count);
            Assert.Equal("scene", into.Panels[1]);
            Assert.Equal("inspector", into.Panels[2]);

            // The central stack stays, emptied; the drag opened no list.
            Assert.Empty(
                bed.Controller.Layout.FindNode(bed.Controller.Layout.CentralStack)!.Panels);
            Assert.False(central.HasClass("dock-torn"));
            Assert.Null(central.Bar.TabListMenu);
        }

        {
            using DockBed bed = new DockBed();
            DockNodeId console = bed.StackOf("console");
            GrabStack(bed, "console");

            // Into the hierarchy's bottom edge band: the stack beside it, below.
            Rect h = Bounds(bed.Space.WidgetOf(bed.StackOf("hierarchy"))!);

            // Past the surface's own band.
            Float2 low = new Float2(h.X + (h.Width * 0.5f), h.Y + h.Height - 40.0f);
            bed.Over(low);
            bed.Release(low);

            // The same stack, moved.
            Assert.Equal(console, bed.StackOf("console"));
            DockLayout layout = bed.Controller.Layout;
            DockNode split = layout.FindNode(layout.FindNode(console)!.Parent)!;
            Assert.Equal(DockAxis.Vertical, split.Axis);
            Assert.Equal(bed.StackOf("hierarchy"), split.Children[0]);
            Assert.Equal(console, split.Children[1]);

            // Shown again, not dimmed.
            Assert.False(bed.Space.WidgetOf(console)!.HasClass("dock-torn"));
        }

        {
            // Along the whole area's bottom edge (the surface's own band): moved there, not
            // dimmed.
            using DockBed bed = new DockBed();
            DockNodeId console = bed.StackOf("console");
            GrabStack(bed, "console");
            Rect area = Bounds(bed.Space);
            Float2 bottom = new Float2(
                area.X + (area.Width * 0.5f), area.Y + area.Height - 4.0f);
            bed.Over(bottom);
            bed.Release(bottom);
            Assert.NotNull(bed.Space.WidgetOf(bed.StackOf("console")));
            DockNodeId[] stacks = [bed.StackOf("console"), console];
            foreach (DockNodeId stack in stacks)
            {
                UIWidget? widget = bed.Space.WidgetOf(stack);
                if (widget != null)
                {
                    Assert.False(widget.HasClass("dock-torn"));
                }
            }
        }
    }

    [Fact]
    public void AStacksGripClickedListsItsTabsTheCrossPastItClosesEveryClosablePanelOfTheStack()
    {
        using DockBed bed = new DockBed();
        Assert.True(bed.Controller.Register(PanelNamed("fixed", string.Empty, false)));
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("fixed", bed.StackOf("scene"), 0)).Ok);
        bed.Lay();
        TabBar bar = bed.ViewOf("scene")!.Bar;
        Float2 grip = Centre(Bounds(bar.ListButton));
        _ = bed.D.InjectMouseDown(grip, MouseButton.Left);
        _ = bed.D.InjectMouseUp(grip, MouseButton.Left);
        Menu? list = bar.TabListMenu;
        Assert.NotNull(list);
        Assert.Equal(3, list.ItemCount);
        list.Close();

        Assert.True(bar.CloseAllPart.Displayed);
        Float2 cross = Centre(Bounds(bar.CloseAllPart));
        _ = bed.D.InjectMouseDown(cross, MouseButton.Left);
        _ = bed.D.InjectMouseUp(cross, MouseButton.Left);
        Assert.Equal(Docking.NoDock, bed.StackOf("scene"));
        Assert.Equal(Docking.NoDock, bed.StackOf("inspector"));

        // It cannot be closed.
        Assert.Equal(bed.Controller.Layout.CentralStack, bed.StackOf("fixed"));
        bed.Lay();

        // Nothing left to close.
        Assert.False(bed.ViewOf("fixed")!.Bar.CloseAllPart.Displayed);
    }

    /// The drop a point means, asked directly: the surface's band first (its outer part only where
    /// a share of it is asked), then the stack's edge band, then its middle; nowhere over no
    /// stack.
    [Fact]
    public void ThePointsDropTheSurfacesBandThenTheStacksEdgeBandThenItsMiddle()
    {
        using DockBed bed = new DockBed();
        DockNodeId console = bed.StackOf("console");
        Rect c = Bounds(bed.Space.WidgetOf(console)!);

        // The surface's bottom edge, under the console: along the whole edge.
        Assert.True(bed.Space.DropAt(
            new Float2(c.X + (c.Width * 0.5f), 598.0f), console, out DockDrop drop));
        Assert.Equal(DockDropKind.Edge, drop.Kind);
        Assert.Equal(DockSide.Bottom, drop.Side);
        Assert.Equal(bed.Controller.Layout.MainSurface, drop.Surface);

        // The same point with a third of the band asked (a strip's): 2 is still in its outer
        // third.
        Assert.True(bed.Space.DropAt(
            new Float2(c.X + (c.Width * 0.5f), 598.0f), console, out drop, 1.0f / 3.0f));
        Assert.Equal(DockDropKind.Edge, drop.Kind);

        // 15 from the edge is in the band, but not in its outer third: the console's own band.
        Assert.True(bed.Space.DropAt(
            new Float2(c.X + (c.Width * 0.5f), 585.0f), console, out drop, 1.0f / 3.0f));
        Assert.Equal(DockDropKind.Beside, drop.Kind);
        Assert.Equal(console, drop.Stack);
        Assert.Equal(DockSide.Bottom, drop.Side);

        // Its left band, well inside the surface: beside it, at its start.
        Assert.True(bed.Space.DropAt(
            new Float2(c.X + 30.0f, c.Y + (c.Height * 0.5f)), console, out drop));
        Assert.Equal(DockDropKind.Beside, drop.Kind);
        Assert.Equal(DockSide.Start, drop.Side);

        // Its middle: into it.
        Assert.True(bed.Space.DropAt(Centre(c), console, out drop));
        Assert.Equal(DockDropKind.Middle, drop.Kind);
        Assert.Equal(console, drop.Stack);

        // Over no stack and in no band: nothing.
        Assert.False(bed.Space.DropAt(new Float2(400.0f, 300.0f), Docking.NoDock, out drop));
    }

    /// The bands are at most what they are set to and at most a third of what they edge: a point
    /// past the stack's band is its middle however wide the stack, and a surface's band set past a
    /// third of the surface takes only that third.
    [Fact]
    public void EachBandIsAtMostItsSettingAndAThirdOfWhatItEdges()
    {
        using DockBed bed = new DockBed();
        DockNodeId central = bed.Controller.Layout.CentralStack;
        Rect c = Bounds(bed.Space.WidgetOf(central)!);

        // Its third wider than the band below.
        Assert.True(c.Width > 150.0f);
        bed.Space.EdgeBand = 40.0f;
        Assert.True(bed.Space.DropAt(
            new Float2(c.X + 45.0f, c.Y + (c.Height * 0.5f)), central, out DockDrop drop));
        Assert.Equal(DockDropKind.Middle, drop.Kind);
        Assert.True(bed.Space.DropAt(
            new Float2(c.X + 35.0f, c.Y + (c.Height * 0.5f)), central, out drop));
        Assert.Equal(DockDropKind.Beside, drop.Kind);

        Rect s = bed.Space.ScreenBounds;
        bed.Space.SurfaceBand = 10000.0f;
        float third = System.Math.Min(s.Width, s.Height) / 3.0f;
        Assert.False(bed.Space.DropAt(
            new Float2(third + 5.0f, s.Height * 0.5f), Docking.NoDock, out drop));
        Assert.True(bed.Space.DropAt(
            new Float2(third - 5.0f, s.Height * 0.5f), Docking.NoDock, out drop));
        Assert.Equal(DockDropKind.Edge, drop.Kind);
    }

    // A drag of `panel`'s stack by its strip's grip, past the threshold.
    private static void GrabStack(DockBed bed, string panel)
    {
        Node grip = bed.ViewOf(panel)!.Bar.ListButton;
        Assert.True(grip.Displayed);
        Float2 at = Centre(Bounds(grip));
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(at.X - 20.0f, at.Y + 20.0f));
        _ = bed.D.InjectMouseMove(new Float2(at.X - 30.0f, at.Y + 30.0f));
        Assert.True(bed.D.IsDragging);
    }
}
