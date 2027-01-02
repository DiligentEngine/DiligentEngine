// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.DockingTests.DockingFixtures;

/// Floating surfaces in one window: a DockArea shows the main surface and each floating one as a
/// window over it, holding a dock space of its own; the windows follow the layout (made, placed,
/// titled, ended) and the layout follows what the user does to them (moved or resized, closed); a
/// float is docked into like the main surface; a tab dragged with Shift, Move to's Float and
/// dock.float float a panel; a float dragged by its title docks whole over a target, is only moved
/// with Shift, and goes back on Escape; the dock keys reach across the surfaces (past a float's
/// edge, the surface cycle) and so does the Move to menu; a stack's grip dragged with Shift floats
/// the whole stack. Floats as windows of their own: each floating surface a dock space in its
/// window, titled and placed on the screen, its moves and close heard back; a tab let go outside
/// every window floats there; a window that cannot open takes the area back to floats in it.
public class DockAreaTests
{
    [Fact]
    public void AFloatingSurfaceIsAWindowOverTheMainOneAtItsBoundsItsPanelsInADockSpaceOfItsOwn()
    {
        using AreaBed bed = new AreaBed();
        Assert.Equal(0, bed.Area.FloatCount);
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        Assert.Equal(1, bed.Area.FloatCount);
        DockFloat? window = bed.Area.FloatOf(floating);
        Assert.NotNull(window);
        Assert.True(window.HasClass("dock-float"));
        Assert.True(Near(window.Position.X, 100.0f));
        Assert.True(Near(window.Size.X, 300.0f));
        Assert.Equal("Profiler", window.Title);
        Assert.NotNull(window.Space);
        Assert.Equal(floating, window.Space.Surface);
        Assert.NotNull(window.Space.PageOf("profiler"));
        Assert.Null(bed.Area.MainSpace.PageOf("profiler"));

        // The main surface fills the area.
        Assert.True(Near(bed.Area.MainSpace.Size.X, 800.0f));

        // Docked into like the main one: a tab, then the title counts it.
        DockNodeId stack = bed.Controller.Layout.StackOf("profiler");
        Assert.True(bed.Controller.Edit(l => l.InsertTab("memory", stack)).Ok);
        bed.Lay();
        Assert.NotNull(window.Space.PageOf("memory"));

        // The shown one first.
        Assert.Equal("Memory +1", window.Title);

        // Docked away whole: the window ends, its panels' contents kept and shown in the main
        // surface.
        Node? content = bed.Controller.Content("profiler");
        Assert.True(bed.Controller.Edit(
            l => l.DockSurfaceInto(floating, l.CentralStack)).Ok);
        bed.Lay();
        Assert.Equal(0, bed.Area.FloatCount);
        Assert.NotNull(bed.Area.MainSpace.PageOf("profiler"));
        Assert.Equal(content, bed.Controller.Content("profiler"));
    }

    [Fact]
    public void AFloatMovedShiftOnItsTitleOrResizedByTheUserWritesItsBoundsBackKeptWhereItsTitleCanBeReached()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        DockFloat? window = bed.Area.FloatOf(floating);
        Assert.NotNull(window);
        Float2 at = new Float2(
            window.ScreenBounds.X + 150.0f, window.ScreenBounds.Y + 10.0f);
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);
        _ = bed.D.InjectMouseMove(
            new Float2(at.X + 20.0f, at.Y + 15.0f), Events.KeyModShift);
        _ = bed.D.InjectMouseMove(
            new Float2(at.X + 40.0f, at.Y + 30.0f), Events.KeyModShift);
        _ = bed.D.InjectMouseUp(
            new Float2(at.X + 40.0f, at.Y + 30.0f), MouseButton.Left, Events.KeyModShift);
        bed.Lay();
        Rectangle moved = bed.Controller.Layout.FindSurface(floating)!.Bounds;
        Assert.True(Near(moved.X, 140.0f));
        Assert.True(Near(moved.Y, 110.0f));
        Assert.True(Near(moved.Width, 300.0f));

        // Its grip: the size noted too.
        Rect box = window.ScreenBounds;
        Float2 grip = new Float2(
            box.X + box.Width - 7.0f, box.Y + box.Height - 7.0f);
        _ = bed.D.InjectMouseDown(grip, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(grip.X + 50.0f, grip.Y + 20.0f));
        _ = bed.D.InjectMouseUp(
            new Float2(grip.X + 50.0f, grip.Y + 20.0f), MouseButton.Left);
        bed.Lay();
        Assert.True(Near(
            bed.Controller.Layout.FindSurface(floating)!.Bounds.Width, 350.0f));
        Assert.True(Near(
            bed.Controller.Layout.FindSurface(floating)!.Bounds.Height, 220.0f));

        // Far off the area: its title bar kept in reach, and that is what is noted.
        Float2 from = new Float2(
            window.ScreenBounds.X + 150.0f, window.ScreenBounds.Y + 10.0f);
        _ = bed.D.InjectMouseDown(from, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(from.X + 20.0f, from.Y), Events.KeyModShift);
        _ = bed.D.InjectMouseMove(
            new Float2(from.X + 2000.0f, from.Y - 500.0f), Events.KeyModShift);
        _ = bed.D.InjectMouseUp(
            new Float2(from.X + 2000.0f, from.Y - 500.0f),
            MouseButton.Left,
            Events.KeyModShift);
        bed.Lay();
        Rectangle kept = bed.Controller.Layout.FindSurface(floating)!.Bounds;
        Assert.True(Near(kept.X, 800.0f - DockArea.KeepInView));
        Assert.True(Near(kept.Y, 0.0f));
        Assert.True(Near(window.Position.X, kept.X));
    }

    [Fact]
    public void ClosingAFloatClosesItsPanelsAsTheirPoliciesSayOneThatMayNotCloseKeepsIt()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);
        bed.Lay();
        DockFloat? window = bed.Area.FloatOf(floating);
        Assert.NotNull(window);

        // What its close button does.
        window.RequestClose();
        bed.Lay();
        Assert.Equal(0, bed.Area.FloatCount);

        // Hidden, its place kept.
        Assert.NotNull(bed.Controller.Layout.FindHidden("profiler"));
        Assert.NotNull(bed.Controller.Layout.FindHidden("memory"));

        DockSurfaceId other = bed.Float(
            "console", new Rectangle(50.0f, 50.0f, 300.0f, 200.0f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("console"))).Ok);
        bed.Lay();
        bed.Area.FloatOf(other)!.RequestClose();
        bed.Lay();

        // The console stays, and its window.
        Assert.NotNull(bed.Area.FloatOf(other));
        Assert.NotEqual(Docking.NoDock, bed.Controller.Layout.StackOf("console"));
        Assert.Equal(Docking.NoDock, bed.Controller.Layout.StackOf("memory"));
    }

    [Fact]
    public void FloatsWithNoBoundsOfTheirOwnCascadeAndARestoredLayoutsFloatsComeBackAsWindows()
    {
        using AreaBed bed = new AreaBed();
        _ = bed.Float("profiler", new Rectangle(0.0f, 0.0f, 0.0f, 0.0f));
        _ = bed.Float("memory", new Rectangle(0.0f, 0.0f, 0.0f, 0.0f));
        Assert.Equal(2, bed.Area.FloatCount);
        Float2 first = bed.Area.GetFloat(0)!.Position;
        Float2 second = bed.Area.GetFloat(1)!.Position;
        Assert.True(second.X > first.X);
        Assert.True(Near(bed.Area.GetFloat(0)!.Size.X, DockArea.FloatSize.X));
        Assert.True(Near(
            bed.Controller.Layout.FindSurface(bed.Area.GetFloat(0)!.Surface)!.Bounds.Width,
            DockArea.FloatSize.X));

        // The same layout adopted again (a restore): the windows stay one per float.
        DockLayout saved = new DockLayout();
        saved.Set(bed.Controller.Layout);
        Assert.True(bed.Controller.Adopt(saved).Ok);
        bed.Lay();
        Assert.Equal(2, bed.Area.FloatCount);
    }

    [Fact]
    public void ATabDraggedWithShiftHeldFloatsAtThePointerTheDockTargetsPassItOnThePreviewIsTheWindow()
    {
        using AreaBed bed = new AreaBed();
        Assert.True(bed.Controller.Edit(l => l.InsertTab("profiler", l.CentralStack)).Ok);
        bed.Lay();
        Tab? tab = bed.TabOf("profiler");
        Assert.NotNull(tab);
        Rect from = tab.ScreenBounds;
        Float2 press = new Float2(from.X + 10.0f, from.Y + 10.0f);
        _ = bed.D.InjectMouseDown(press, MouseButton.Left);

        // The central stack's middle.
        Float2 over = new Float2(400.0f, 300.0f);
        _ = bed.D.InjectMouseMove(new Float2(press.X + 10.0f, press.Y));
        _ = bed.D.InjectMouseMove(over);
        Assert.True(bed.D.IsDragging);

        // Docking: into the stack.
        Assert.NotEqual(bed.Area, bed.D.DropTarget);
        Assert.False(bed.Area.GetFloatPreview(out Rectangle preview));

        // Shift: a float.
        _ = bed.D.InjectMouseMove(over, Events.KeyModShift);
        Assert.Equal(bed.Area, bed.D.DropTarget);
        Assert.True(bed.Area.GetFloatPreview(out preview));
        Assert.True(preview.X < over.X);
        Assert.True(preview.X + preview.Width > over.X);

        // Its title bar under the pointer.
        Assert.True(Near(preview.Y, over.Y - 14.0f));

        // The dock's preview gone.
        Assert.False(bed.Area.MainSpace.GetPreviewBounds(out Rect docked));

        // Let go with Shift still held.
        _ = bed.D.InjectMouseUp(over, MouseButton.Left, Events.KeyModShift);
        bed.Lay();
        Assert.Equal(1, bed.Area.FloatCount);
        DockFloat window = bed.Area.GetFloat(0)!;
        Assert.NotNull(window.Space.PageOf("profiler"));
        Assert.True(Near(window.Position.X, preview.X));
        Assert.True(Near(window.Position.Y, preview.Y));
        Assert.False(bed.Area.GetFloatPreview(out preview));
    }

    [Fact]
    public void AtADisplayScaleMoveToOpensBelowItsTabNotAtThatPointScaledAgain()
    {
        using AreaBed bed = new AreaBed();

        // World space is device pixels, the root's units times 1.25.
        bed.Root.DisplayScale = 1.25f;
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("profiler", l.CentralStack, DockSide.End, 0.4f)).Ok);
        bed.Lay();
        Tab? tab = bed.TabOf("profiler");
        Assert.NotNull(tab);
        tab.RequestFocus();
        Menu? menu = bed.Area.MainSpace.OpenMoveToFocused();
        Assert.NotNull(menu);
        bed.Lay();
        Float2 below = tab.ConvertToWorldSpace(new Float2(0.0f, tab.Size.Y));
        Rect bounds = menu.ScreenBounds;
        Assert.True(Near(bounds.X, below.X, 0.01));
        Assert.True(Near(bounds.Y, below.Y, 0.01));
    }

    [Fact]
    public void MoveTosFloatAndDockFloatFloatAPanelOverItsStack()
    {
        using AreaBed bed = new AreaBed();
        Docking.DefineDockingCommands(bed.Root.Context);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("profiler", l.CentralStack, DockSide.End, 0.4f)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);
        bed.Lay();
        DockSpace main = bed.Area.MainSpace;
        Tab? tab = bed.TabOf("memory");
        Assert.NotNull(tab);
        Menu? menu = main.OpenMoveTo("memory", tab, default);
        Assert.NotNull(menu);
        MenuItem? floatItem = null;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item)
                && string.Equals(item.Text, "Float", StringComparison.Ordinal))
            {
                floatItem = item;
            }
        }

        Assert.NotNull(floatItem);
        Assert.True(floatItem.Enabled);
        Rect stack = main.WidgetOf(bed.Controller.Layout.StackOf("memory"))!.ScreenBounds;
        _ = floatItem.HandleActivate();
        bed.Lay();
        Assert.Equal(1, bed.Area.FloatCount);
        DockFloat window = bed.Area.GetFloat(0)!;
        Assert.NotNull(window.Space.PageOf("memory"));

        // Over its stack, a little in.
        Assert.True(Near(window.Position.X, stack.X + 24.0f, 0.01));
        Assert.True(Near(window.Position.Y, stack.Y + 24.0f, 0.01));

        // From the keys: the focused stack's panel.
        bed.TabOf("profiler")!.RequestFocus();
        Assert.True(bed.Root.RunCommand("dock.float"));
        bed.Lay();
        Assert.Equal(2, bed.Area.FloatCount);
        Assert.NotEqual(main, bed.SpaceOf("profiler"));
    }

    [Fact]
    public void AFloatDraggedByItsTitleFollowsThePointerAndDocksWholeWhereItIsLetGoOverATarget()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(420.0f, 300.0f, 300.0f, 200.0f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("memory", l.StackOf("profiler"), DockSide.End)).Ok);
        bed.Lay();
        DockFloat? window = bed.Area.FloatOf(floating);
        Assert.NotNull(window);

        // The central stack's middle.
        Float2 middle = new Float2(300.0f, 250.0f);
        DragTitle(bed, window, middle);
        Assert.True(bed.D.IsDragging);

        // The window is what follows.
        Assert.Null(bed.D.DragPreview);
        Assert.True(window.IsBeingDragged);
        Assert.True(window.HasClass("dock-dragging"));

        // Held where it was taken.
        Assert.True(Near(window.Position.X, middle.X - 60.0f));
        Assert.True(Near(window.Position.Y, middle.Y - 10.0f));

        // The target under it answered.
        Assert.True(bed.Area.MainSpace.GetPreviewBounds(out Rect preview));

        // Into the central stack: all of it.
        Assert.True(Near(preview.Width, 800.0f, 0.02));
        _ = bed.D.InjectMouseUp(middle, MouseButton.Left);
        bed.Lay();
        Assert.Equal(0, bed.Area.FloatCount);
        DockNode central = bed.Controller.Layout.FindNode(
            bed.Controller.Layout.CentralStack)!;

        // Scene, then the float's two.
        Assert.Equal(3, central.Panels.Count);
        Assert.NotNull(bed.Area.MainSpace.PageOf("memory"));
    }

    [Fact]
    public void AFloatLetGoInAStacksEdgeBandDocksBesideItItsOwnSplitKept()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(420.0f, 300.0f, 300.0f, 200.0f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("memory", l.StackOf("profiler"), DockSide.Bottom)).Ok);
        bed.Lay();

        // In the central stack's right band (64), not the surface's (20).
        Float2 right = new Float2(770.0f, 250.0f);
        DragTitle(bed, bed.Area.FloatOf(floating)!, right);
        Assert.True(bed.Area.MainSpace.GetPreviewBounds(out Rect preview));

        // Its half.
        Assert.True(Near(preview.X, 400.0f, 0.03));
        _ = bed.D.InjectMouseUp(right, MouseButton.Left);
        bed.Lay();
        DockLayout layout = bed.Controller.Layout;
        DockNode root = layout.FindNode(layout.FindSurface(layout.MainSurface)!.Root)!;
        Assert.Equal(DockAxis.Horizontal, root.Axis);
        Assert.Equal(2, root.Children.Count);
        DockNode moved = layout.FindNode(root.Children[1])!;

        // The float's split, kept.
        Assert.Equal(DockAxis.Vertical, moved.Axis);
        Assert.Equal(layout.MainSurface, layout.SurfaceOf(layout.StackOf("memory")));
    }

    [Fact]
    public void AFloatDraggedWithShiftIsOnlyMovedEscapePutsItBack()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(100.0f, 100.0f, 300.0f, 200.0f));
        DockFloat window = bed.Area.FloatOf(floating)!;
        Float2 to = new Float2(400.0f, 300.0f);
        DragTitle(bed, window, to, Events.KeyModShift);
        Assert.Equal(bed.Area, bed.D.DropTarget);
        Assert.False(bed.Area.MainSpace.GetPreviewBounds(out Rect preview));
        _ = bed.D.InjectMouseUp(to, MouseButton.Left, Events.KeyModShift);
        bed.Lay();
        Assert.Equal(window, bed.Area.FloatOf(floating));
        Rectangle bounds = bed.Controller.Layout.FindSurface(floating)!.Bounds;
        Assert.True(Near(bounds.X, to.X - 60.0f));
        Assert.True(Near(bounds.Y, to.Y - 10.0f));
        Assert.False(window.IsBeingDragged);

        DragTitle(bed, window, new Float2(600.0f, 500.0f));
        Assert.False(Near(window.Position.X, bounds.X));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        _ = bed.D.InjectMouseUp(new Float2(600.0f, 500.0f), MouseButton.Left);
        bed.Lay();
        Assert.True(Near(window.Position.X, bounds.X));
        Assert.True(Near(window.Position.Y, bounds.Y));

        // Nothing docked.
        Assert.NotNull(bed.Controller.Layout.FindSurface(floating));
    }

    [Fact]
    public void AFloatLaidOutBeforeTheAreaHasItsSizeStandsAtItsBoundsOnceItHas()
    {
        using AreaBed bed = new AreaBed();
        bed.Area.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(0.0f);
            s.Height = LayoutLength.Px(0.0f);
        });

        // Kept in an area of none.
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(350.0f, 70.0f, 220.0f, 160.0f));
        bed.Area.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(800.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        bed.Lay();
        DockFloat? window = bed.Area.FloatOf(floating);
        Assert.NotNull(window);
        Assert.True(Near(window.Position.X, 350.0f));
        Assert.True(Near(window.Position.Y, 70.0f));
    }

    [Fact]
    public void AnArrowPastAFloatsEdgeFocusesWhatLiesBeyondItTheTopmostOtherFloatElseTheMainSurface()
    {
        using AreaBed bed = new AreaBed();
        Docking.DefineDockingCommands(bed.Root.Context);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("console", l.CentralStack, DockSide.End, 0.3f)).Ok);
        bed.Lay();
        _ = bed.Float("profiler", new Rectangle(100.0f, 80.0f, 200.0f, 160.0f));

        // Over the first's right edge.
        _ = bed.Float("memory", new Rectangle(280.0f, 100.0f, 300.0f, 120.0f));
        DockLayout layout = bed.Controller.Layout;

        // Left of the first float: the main surface's stack there (the scene's).
        bed.TabOf("profiler")!.RequestFocus();
        Assert.True(bed.Root.RunCommand("dock.focus-left"));
        Assert.Equal(layout.StackOf("scene"), FocusedStackOf(bed));

        // Right of the first float: the second, over the main surface there.
        bed.TabOf("profiler")!.RequestFocus();
        Assert.True(bed.Root.RunCommand("dock.focus-right"));
        Assert.Equal(layout.StackOf("memory"), FocusedStackOf(bed));

        // The preview stays on top.
        Assert.Null(bed.Area.GetChildAt(bed.Area.ChildCount - 1) as DockFloat);

        // Right of the second: the main surface's stack there (the console's, along the right).
        Assert.True(bed.Root.RunCommand("dock.focus-right"));
        Assert.Equal(layout.StackOf("console"), FocusedStackOf(bed));

        // Past the main surface's own edge is outside the area: nothing.
        _ = bed.Root.RunCommand("dock.focus-right");
        Assert.Equal(layout.StackOf("console"), FocusedStackOf(bed));
    }

    [Fact]
    public void APanelMovedPastAFloatsEdgeGoesIntoTheStackBeyondAFloatItEmptiesEndsTheFocusWithThePanel()
    {
        using AreaBed bed = new AreaBed();
        Docking.DefineDockingCommands(bed.Root.Context);
        _ = bed.Float("profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);
        bed.Lay();
        DockNodeId scene = bed.Controller.Layout.StackOf("scene");

        bed.TabOf("memory")!.RequestFocus();
        Assert.True(bed.Root.RunCommand("dock.move-left"));
        bed.Lay();
        Assert.Equal(scene, bed.Controller.Layout.StackOf("memory"));
        Assert.Equal(bed.Area.MainSpace, FocusedSpace(bed));
        Assert.Equal(scene, FocusedStackOf(bed));
        Assert.Equal(1, bed.Area.FloatCount);

        // The float's last panel: the float ends with the move (its dock space with it), the focus
        // following the panel into the main surface.
        bed.TabOf("profiler")!.RequestFocus();
        Assert.True(bed.Root.RunCommand("dock.move-up"));
        bed.Lay();
        Assert.Equal(0, bed.Area.FloatCount);
        Assert.Equal(scene, bed.Controller.Layout.StackOf("profiler"));
        Assert.Equal(scene, FocusedStackOf(bed));
    }

    [Fact]
    public void DockNextSurfaceAndDockPreviousSurfaceGoAroundTheSurfacesBackToTheStackLastFocusedInEach()
    {
        using AreaBed bed = new AreaBed();
        Docking.DefineDockingCommands(bed.Root.Context);
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("console", l.CentralStack, DockSide.End, 0.3f)).Ok);
        bed.Lay();
        bed.TabOf("scene")!.RequestFocus();

        // No other surface to go to.
        _ = bed.Root.RunCommand("dock.next-surface");
        Assert.Equal(bed.Controller.Layout.StackOf("scene"), FocusedStackOf(bed));
        _ = bed.Float("profiler", new Rectangle(100.0f, 80.0f, 200.0f, 160.0f));
        _ = bed.Float("memory", new Rectangle(350.0f, 100.0f, 150.0f, 120.0f));
        DockLayout layout = bed.Controller.Layout;

        // The main surface's second stack.
        bed.TabOf("console")!.RequestFocus();
        Assert.True(bed.Root.RunCommand("dock.next-surface"));
        Assert.Equal(layout.StackOf("profiler"), FocusedStackOf(bed));

        // Brought to the front.
        Assert.Equal(
            bed.Area.GetFloat(0), bed.Area.GetChildAt(bed.Area.ChildCount - 2));
        Assert.True(bed.Root.RunCommand("dock.next-surface"));
        Assert.Equal(layout.StackOf("memory"), FocusedStackOf(bed));
        Assert.True(bed.Root.RunCommand("dock.next-surface"));

        // Around, to where it was.
        Assert.Equal(layout.StackOf("console"), FocusedStackOf(bed));
        Assert.True(bed.Root.RunCommand("dock.previous-surface"));
        Assert.Equal(layout.StackOf("memory"), FocusedStackOf(bed));
    }

    [Fact]
    public void AFloatsMoveToMenuListsTheOtherSurfacesStacksNamedForWhereTheyAre()
    {
        using AreaBed bed = new AreaBed();
        _ = bed.Float("profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        _ = bed.Float("memory", new Rectangle(420.0f, 100.0f, 200.0f, 160.0f));
        DockSpace? space = bed.SpaceOf("profiler");
        Assert.NotNull(space);
        Menu? menu = space.OpenMoveTo("profiler", bed.TabOf("profiler")!, default);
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
        MenuItem? scene = null;
        bool memory = false;
        for (int i = 0; i < into.ChildCount; i++)
        {
            if (into.GetChildAt(i) is not MenuItem item)
            {
                continue;
            }

            if (string.Equals(item.Text, "Scene (main)", StringComparison.Ordinal))
            {
                scene = item;
            }

            memory = memory
                || string.Equals(item.Text, "Memory (floating)", StringComparison.Ordinal);
        }

        Assert.True(memory);
        Assert.NotNull(scene);

        // The float's only panel: the float ends with it.
        _ = scene.HandleActivate();
        bed.Lay();
        Assert.Equal(
            bed.Controller.Layout.StackOf("scene"),
            bed.Controller.Layout.StackOf("profiler"));
        Assert.Equal(1, bed.Area.FloatCount);
        Assert.Equal(bed.Controller.Layout.StackOf("scene"), FocusedStackOf(bed));
    }

    [Fact]
    public void AStacksGripDraggedWithShiftFloatsTheWholeStackAtThePointerAFloatClosedWholeByItsCross()
    {
        using AreaBed bed = new AreaBed();
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("profiler", l.CentralStack, DockSide.End, 0.4f)).Ok);
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);
        bed.Lay();
        DockNodeId stack = bed.Controller.Layout.StackOf("profiler");
        TabView? view = bed.Area.MainSpace.WidgetOf(stack) as TabView;
        Assert.NotNull(view);
        Float2 grip = Centre(view.Bar.ListButton.ScreenBounds);
        Float2 over = new Float2(300.0f, 300.0f);
        _ = bed.D.InjectMouseDown(grip, MouseButton.Left);
        _ = bed.D.InjectMouseMove(
            new Float2(grip.X - 20.0f, grip.Y + 10.0f), Events.KeyModShift);
        _ = bed.D.InjectMouseMove(over, Events.KeyModShift);
        Assert.True(bed.D.IsDragging);
        Assert.Equal(bed.Area, bed.D.DropTarget);
        Assert.True(bed.Area.GetFloatPreview(out Rectangle preview));
        _ = bed.D.InjectMouseUp(over, MouseButton.Left, Events.KeyModShift);
        bed.Lay();
        Assert.Equal(1, bed.Area.FloatCount);
        DockFloat window = bed.Area.GetFloat(0)!;
        DockLayout layout = bed.Controller.Layout;

        // The stack itself, floated.
        Assert.Equal(stack, layout.FindSurface(window.Surface)!.Root);
        Assert.Equal(2, layout.FindNode(stack)!.Panels.Count);
        Assert.True(Near(window.Position.X, preview.X));

        // Its strip's cross closes both, and the float with them.
        TabView? floated = window.Space.WidgetOf(stack) as TabView;
        Assert.NotNull(floated);
        floated.Bar.CloseAll();
        Assert.Equal(Docking.NoDock, bed.Controller.Layout.StackOf("profiler"));
        Assert.Equal(Docking.NoDock, bed.Controller.Layout.StackOf("memory"));
        bed.Lay();
        Assert.Equal(0, bed.Area.FloatCount);
    }

    [Fact]
    public void GivenWindowsOfTheirOwnAFloatOpensInOneTitledAndPlacedOnTheScreenItsMovesAndCloseAreHeardBackAgain()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        Assert.Equal(1, bed.Area.FloatCount);
        FakeWindows windows = new FakeWindows(bed);

        // The area and the GUI let go of the windows however the test ends (before the windows
        // go).
        try
        {
            bed.Area.SetWindows(windows);

            // No float in the area.
            Assert.Equal(0, bed.Area.FloatCount);
            Assert.Equal(1, windows.Opens);
            Assert.Single(windows.Shown);
            Assert.Equal(floating, windows.Shown[0].Surface);
            Assert.Equal("Profiler", windows.Shown[0].Title);

            // The area's 100, on the screen.
            Assert.True(Near(windows.Shown[0].Bounds.X, 1100.0f));
            Assert.True(Near(windows.Shown[0].Bounds.Y, 580.0f));
            Assert.True(Near(
                bed.Controller.Layout.FindSurface(floating)!.Bounds.X, 1100.0f));
            DockSpace? space = bed.Area.WindowSpaceOf(floating);
            Assert.NotNull(space);
            Assert.NotNull(space.PageOf("profiler"));
            Assert.Equal(windows.Shown[0].Root, space.RootNode);

            // Moved by the user: the layout follows, and the window is not placed again.
            bed.Area.NoteWindowBounds(
                floating, new Rectangle(1200.0f, 600.0f, 320.0f, 210.0f));
            Assert.True(Near(
                bed.Controller.Layout.FindSurface(floating)!.Bounds.X, 1200.0f));
            Assert.True(bed.Controller.Edit(
                l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);

            // The chosen panel's, and how many more.
            Assert.Equal("Memory +1", windows.Shown[0].Title);
            Assert.Equal(0, windows.Places);

            // A layout that places it, the window placed there.
            bed.Controller.NoteSurfaceBounds(
                floating, new Rectangle(1300.0f, 650.0f, 320.0f, 210.0f));
            bed.Area.ShowLayout();
            Assert.Equal(1, windows.Places);
            Assert.True(Near(windows.Shown[0].Bounds.X, 1300.0f));

            // Floats in the area again: the window closes, the float comes back at the area's
            // 300,150.
            bed.Area.SetWindows(null);
            Assert.Equal(1, windows.Closes);
            Assert.Equal(1, bed.Area.FloatCount);
            Assert.True(Near(bed.Area.GetFloat(0)!.Position.X, 300.0f));
            Assert.True(Near(bed.Area.GetFloat(0)!.Position.Y, 150.0f));

            // In its own window again, closed by its window's close: its panels close, and the
            // window.
            bed.Area.SetWindows(windows);
            Assert.Single(windows.Shown);
            bed.Area.CloseFloat(floating);
            Assert.Null(bed.Controller.Layout.FindSurface(floating));
            Assert.Empty(windows.Shown);
            bed.Area.SetWindows(null);
        }
        finally
        {
            bed.Root.Context.RootPlaces = null;
            bed.Area.SetWindows(null);
        }
    }

    [Fact]
    public void InWindowsOfTheirOwnATabLetGoOutsideEveryWindowFloatsThereWithShiftAtThePointerOnTheScreen()
    {
        using AreaBed bed = new AreaBed();
        Assert.True(bed.Controller.Edit(l => l.InsertTab("profiler", l.CentralStack)).Ok);
        Assert.True(bed.Controller.Edit(l => l.InsertTab("memory", l.CentralStack)).Ok);
        bed.Lay();
        FakeWindows windows = new FakeWindows(bed);
        try
        {
            bed.Area.SetWindows(windows);
            bed.Root.Context.RootPlaces = windows;

            // Past the area's left edge: outside every window, at the screen's 970,600.
            Tab? tab = bed.TabOf("profiler");
            Assert.NotNull(tab);
            Rect from = tab.ScreenBounds;
            Float2 press = new Float2(from.X + 10.0f, from.Y + 10.0f);
            _ = bed.D.InjectMouseDown(press, MouseButton.Left);
            _ = bed.D.InjectMouseMove(new Float2(press.X, press.Y + 40.0f));
            _ = bed.D.InjectMouseMove(new Float2(-30.0f, 100.0f));
            Assert.True(bed.D.IsDragging);
            Assert.Null(bed.D.DragOver);
            _ = bed.D.InjectMouseUp(new Float2(-30.0f, 100.0f), MouseButton.Left);
            Assert.Single(windows.Shown);
            DockSurfaceId outside = windows.Shown[0].Surface;
            Assert.Equal(
                outside,
                bed.Controller.Layout.SurfaceOf(
                    bed.Controller.Layout.StackOf("profiler")));

            // Its title bar under the pointer.
            Assert.True(Near(windows.Shown[0].Bounds.Y, 586.0f));
            Assert.True(windows.Shown[0].Bounds.X < 970.0f);
            Assert.True(
                windows.Shown[0].Bounds.X + windows.Shown[0].Bounds.Width > 970.0f);

            // Its window moved off the area by the user (the system moves it), out of the way.
            Rectangle away = windows.Shown[0].Bounds;
            away.X = 3000.0f;
            away.Y = 3000.0f;
            windows.Shown[0].Bounds = away;
            bed.Area.NoteWindowBounds(outside, away);

            // With Shift over the area: the preview in the area, the window where it was, on the
            // screen.
            bed.Lay();
            tab = bed.TabOf("memory");
            Assert.NotNull(tab);
            Rect at = tab.ScreenBounds;
            Float2 p = new Float2(at.X + 10.0f, at.Y + 10.0f);
            Float2 over = new Float2(400.0f, 300.0f);
            _ = bed.D.InjectMouseDown(p, MouseButton.Left);
            _ = bed.D.InjectMouseMove(
                new Float2(p.X + 10.0f, p.Y), Events.KeyModShift);
            _ = bed.D.InjectMouseMove(over, Events.KeyModShift);
            Assert.True(bed.Area.GetFloatPreview(out Rectangle preview));
            _ = bed.D.InjectMouseUp(over, MouseButton.Left, Events.KeyModShift);
            Assert.Equal(2, windows.Shown.Count);
            Assert.True(Near(windows.Shown[1].Bounds.X, preview.X + 1000.0f));
            Assert.True(Near(windows.Shown[1].Bounds.Y, preview.Y + 500.0f));

            // The surface cycle raises the window it goes to.
            bed.Lay();
            bed.TabOf("scene")!.RequestFocus();
            Assert.True(bed.Area.FocusNextSurface(false));
            Assert.Equal(1, windows.Shown[0].Raises);

            bed.Root.Context.RootPlaces = null;
            bed.Area.SetWindows(null);
        }
        finally
        {
            bed.Root.Context.RootPlaces = null;
            bed.Area.SetWindows(null);
        }
    }

    [Fact]
    public void AWindowThatCannotBeOpenedTakesTheAreaBackToFloatsInIt()
    {
        using AreaBed bed = new AreaBed();
        _ = bed.Float("profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        FakeWindows windows = new FakeWindows(bed);
        try
        {
            windows.Refuse = true;
            bed.Area.SetWindows(windows);
            Assert.Null(bed.Area.Windows);
            Assert.Equal(1, bed.Area.FloatCount);

            // Its place back in the area's units.
            Assert.True(Near(bed.Area.GetFloat(0)!.Position.X, 100.0f));
        }
        finally
        {
            bed.Root.Context.RootPlaces = null;
            bed.Area.SetWindows(null);
        }
    }

    /// A float's title is its first stack's chosen panel's, then how many more it holds; choosing
    /// another tab there retitles it once the layout is shown again.
    [Fact]
    public void AFloatsTitleFollowsTheTabChosenInItsFirstStack()
    {
        using AreaBed bed = new AreaBed();
        DockSurfaceId floating = bed.Float(
            "profiler", new Rectangle(100.0f, 80.0f, 300.0f, 200.0f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("memory", l.StackOf("profiler"))).Ok);
        bed.Lay();
        DockFloat? window = bed.Area.FloatOf(floating);
        Assert.NotNull(window);
        Assert.Equal("Memory +1", window.Title);

        // The user chooses the profiler's tab: noted quietly, the title as it was until a show.
        TabView? view = window.Space.WidgetOf(
            bed.Controller.Layout.StackOf("profiler")) as TabView;
        Assert.NotNull(view);
        view.Bar.SelectByUser(0);
        Assert.Equal(
            0u,
            bed.Controller.Layout.FindNode(
                bed.Controller.Layout.StackOf("profiler"))!.Active);
        bed.Area.ShowLayout();
        Assert.Equal("Profiler +1", window.Title);

        // One panel left: no count.
        Assert.True(bed.Controller.Edit(
            l => l.MoveToTab("memory", l.CentralStack)).Ok);
        Assert.Equal("Profiler", window.Title);
    }

    /// A panel floated from its stack is no larger than most of the area and no smaller than a
    /// window can be used at, whatever its stack's size.
    [Fact]
    public void AFloatsSizeKeepsWithinMostOfTheAreaAndAUsableLeast()
    {
        using AreaBed bed = new AreaBed();

        // Alone: its stack is the whole area.
        Rectangle bounds = bed.Area.FloatBoundsFor("scene");
        Assert.True(Near(bounds.Width, 800.0f * 0.7f));
        Assert.True(Near(bounds.Height, 600.0f * 0.7f));
        Assert.True(bed.Controller.Edit(
            l => l.InsertBeside("console", l.CentralStack, DockSide.Bottom, 0.05f)).Ok);
        bed.Lay();

        // A thin strip along the bottom.
        bounds = bed.Area.FloatBoundsFor("console");
        Assert.True(Near(bounds.Width, 800.0f * 0.7f));
        Assert.True(Near(bounds.Height, 140.0f));
    }

    // A float's title bar pressed and dragged to `to` (in steps), the window following.
    private static void DragTitle(AreaBed bed, DockFloat window, Float2 to,
        uint modifiers = 0)
    {
        Rect at = window.ScreenBounds;
        Float2 press = new Float2(at.X + 60.0f, at.Y + 10.0f);
        _ = bed.D.InjectMouseDown(press, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(press.X + 10.0f, press.Y), modifiers);
        _ = bed.D.InjectMouseMove(to, modifiers);
    }

    // The dock space whose stack the focus is in; null when none.
    private static DockSpace? FocusedSpace(AreaBed bed)
    {
        if (bed.Area.MainSpace.FocusedStack != Docking.NoDock)
        {
            return bed.Area.MainSpace;
        }

        for (int i = 0; i < bed.Area.FloatCount; i++)
        {
            if (bed.Area.GetFloat(i)!.Space.FocusedStack != Docking.NoDock)
            {
                return bed.Area.GetFloat(i)!.Space;
            }
        }

        return null;
    }

    private static DockNodeId FocusedStackOf(AreaBed bed)
    {
        DockSpace? space = FocusedSpace(bed);
        return (space != null) ? space.FocusedStack : Docking.NoDock;
    }
}
