// The namespace is DockingTests, not Docking.Tests: the module's own static class is Docking, and
// a namespace of that name would shadow it here.

namespace Diligent.GUI.DockingTests;

using System;
using System.Text;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.DockingTests.DockingFixtures;

/// The docking bed with docking's commands defined.
public sealed class KeyBed : DockBed
{
    public KeyBed() => Docking.DefineDockingCommands(Root.Context);

    public DockNodeId Focused => Space.FocusedStack;

    public bool Run(string command) => Root.RunCommand(command);
}

/// Docking from the keyboard: a docked panel's tab picked up (`drag.pick`) and dropped on another
/// stack's tab; `dock.focus-*` and `dock.move-*` by direction (into the stack that way, else along
/// the surface's edge, the focus going with the panel); `dock.maximize` and back; `dock.close`;
/// none bound to a key, the keyboard's way in a tab's context menu (Move to, Float, Close).
public class DockKeyboardTests
{
    [Fact]
    public void ATabPickedUpFromTheKeyboardIsDroppedOnAnotherStacksTab()
    {
        using KeyBed bed = new KeyBed();
        bed.TabOf("inspector")!.RequestFocus();
        Assert.True(bed.D.PickDrag());
        bed.TabOf("hierarchy")!.RequestFocus();
        Assert.Equal(bed.ViewOf("hierarchy")!.Bar, bed.D.DropTarget);
        Assert.True(bed.Preview(out Rect preview));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(bed.StackOf("hierarchy"), bed.StackOf("inspector"));
    }

    [Fact]
    public void FocusAndMoveByDirectionIntoTheStackThatWayElseAlongTheEdge()
    {
        using KeyBed bed = new KeyBed();
        DockNodeId central = bed.Controller.Layout.CentralStack;
        DockNodeId hierarchy = bed.StackOf("hierarchy");
        DockNodeId console = bed.StackOf("console");
        bed.TabOf("inspector")!.RequestFocus();
        Assert.Equal(central, bed.Focused);
        Assert.True(bed.Run("dock.focus-down"));
        Assert.Equal(console, bed.Focused);

        // The hierarchy spans the whole height.
        Assert.True(bed.Run("dock.focus-left"));
        Assert.Equal(hierarchy, bed.Focused);

        // Nothing that way: it stays.
        _ = bed.Run("dock.focus-left");
        Assert.Equal(hierarchy, bed.Focused);

        bed.TabOf("inspector")!.RequestFocus();

        // Into the hierarchy's stack, the focus with it.
        Assert.True(bed.Run("dock.move-left"));
        Assert.Equal(hierarchy, bed.StackOf("inspector"));
        Assert.Equal(hierarchy, bed.Focused);
        bed.Lay();

        // Nothing above: along the surface's top.
        Assert.True(bed.Run("dock.move-up"));
        DockLayout layout = bed.Controller.Layout;
        DockNode root = layout.FindNode(layout.FindSurface(layout.MainSurface)!.Root)!;
        Assert.Equal(DockAxis.Vertical, root.Axis);
        Assert.Equal(bed.StackOf("inspector"), root.Children[0]);
        Assert.Equal(bed.StackOf("inspector"), bed.Focused);
    }

    [Fact]
    public void MaximizeAndBackCloseNoKeyBoundToThem()
    {
        using KeyBed bed = new KeyBed();
        DockNodeId central = bed.Controller.Layout.CentralStack;
        bed.TabOf("inspector")!.RequestFocus();
        Assert.True(bed.Run("dock.maximize"));
        Assert.Equal(
            central,
            bed.Controller.Layout.FindSurface(bed.Controller.Layout.MainSurface)!.Maximized);
        Assert.Equal(central, bed.Focused);
        Assert.True(bed.Run("dock.maximize"));
        Assert.Equal(
            Docking.NoDock,
            bed.Controller.Layout.FindSurface(bed.Controller.Layout.MainSurface)!.Maximized);

        Assert.True(bed.Run("dock.close"));
        Assert.Equal(Docking.NoDock, bed.StackOf("inspector"));

        // No key is bound to them: docking is the pointer's, and the keys a desktop leaves free
        // differ.
        string[] commands =
        [
            "dock.focus-left", "dock.move-down", "dock.maximize", "dock.close", "dock.move-to",
            "dock.float", "dock.next-surface", "dock.previous-surface",
        ];

        foreach (string command in commands)
        {
            Assert.NotNull(bed.Root.Context.Commands.Find(command));
            StringBuilder shortcut = new StringBuilder();
            bed.Root.Context.Keymap.ShortcutText(command, shortcut);
            Assert.Equal(0, shortcut.Length);
        }
    }

    [Fact]
    public void TheKeyboardsWayInIsAFocusedTabsContextMenuShiftF10MoveTo()
    {
        using KeyBed bed = new KeyBed();
        bed.TabOf("inspector")!.RequestFocus();
        _ = bed.D.InjectKeyDown((uint)KeyCode.F10, Events.KeyModShift);

        // The binding runs in the frame.
        bed.Root.Context.Update(Seconds(0.016));
        Menu? menu = bed.Space.MoveMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
    }

    [Fact]
    public void TheMoveToMenuFromATabsContextMenuOrDockMoveToEachPlaceThoseRefusedDisabled()
    {
        using KeyBed bed = new KeyBed();
        Assert.True(bed.Controller.Edit(
            l => l.SetStackFlags(bed.StackOf("console"), Docking.DockStackNoTabs)).Ok);
        bed.Lay();
        Float2 at = Centre(Bounds(bed.TabOf("inspector")!));
        _ = bed.D.InjectMouseDown(at, MouseButton.Right);
        _ = bed.D.InjectMouseUp(at, MouseButton.Right);
        Menu? menu = bed.Space.MoveMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
        Menu? into = Sub(menu, "Into");
        Assert.NotNull(into);

        // Not its own stack.
        Assert.Null(Row(into, "scene, inspector"));
        Assert.NotNull(Row(into, "console"));

        // The console's stack takes no tabs.
        Assert.False(Row(into, "console")!.Enabled);
        Assert.NotNull(Row(into, "hierarchy"));
        Assert.True(Row(into, "hierarchy")!.Enabled);
        Menu? beside = Sub(menu, "Beside");
        Assert.NotNull(beside);
        Menu? besideConsole = Sub(beside, "console");
        Assert.NotNull(besideConsole);
        Assert.NotNull(Row(besideConsole, "Right"));

        // As Return on it.
        _ = Row(besideConsole, "Right")!.HandleActivate();
        Assert.False(menu.IsOpen);
        DockNodeId inspector = bed.StackOf("inspector");
        DockNode? split = bed.Controller.Layout.FindNode(
            bed.Controller.Layout.FindNode(inspector)!.Parent);
        Assert.NotNull(split);
        Assert.Equal(inspector, split.Children[1]);
        Assert.Equal(bed.StackOf("console"), split.Children[0]);

        // The focus went with it.
        Assert.Equal(inspector, bed.Focused);

        bed.Lay();
        Assert.True(bed.Run("dock.move-to"));
        menu = bed.Space.MoveMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
        Menu? edge = Sub(menu, "Along the Edge");
        Assert.NotNull(edge);
        _ = Row(edge, "Top")!.HandleActivate();
        DockLayout layout = bed.Controller.Layout;
        DockNode root = layout.FindNode(layout.FindSurface(layout.MainSurface)!.Root)!;
        Assert.Equal(DockAxis.Vertical, root.Axis);
        Assert.Equal(bed.StackOf("inspector"), root.Children[0]);
    }

    [Fact]
    public void ATabsContextMenuEndsWithCloseDisabledForAPanelThatCannotBeClosed()
    {
        using KeyBed bed = new KeyBed();
        Assert.True(bed.Controller.Register(PanelNamed("fixed", string.Empty, false)));
        Assert.True(bed.Controller.Edit(
            l => l.InsertTab("fixed", bed.StackOf("hierarchy"))).Ok);
        bed.Lay();

        bed.TabOf("inspector")!.RequestFocus();
        Assert.True(bed.Run("dock.move-to"));
        Menu? menu = bed.Space.MoveMenu;
        Assert.NotNull(menu);
        MenuItem? close = Row(menu, "Close");
        Assert.NotNull(close);
        Assert.True(close.Enabled);
        _ = close.HandleActivate();
        Assert.False(menu.IsOpen);
        Assert.Equal(Docking.NoDock, bed.StackOf("inspector"));

        bed.Lay();
        bed.TabOf("fixed")!.RequestFocus();
        Assert.True(bed.Run("dock.move-to"));
        menu = bed.Space.MoveMenu;
        Assert.NotNull(menu);
        Assert.NotNull(Row(menu, "Close"));
        Assert.False(Row(menu, "Close")!.Enabled);
    }

    /// `dock.float` with no area about the space: the focused stack's panel floats into a surface
    /// of its own with no bounds (an area would cascade it), and leaves the space.
    [Fact]
    public void DockFloatWithNoAreaFloatsTheFocusedPanelIntoASurfaceOfItsOwn()
    {
        using KeyBed bed = new KeyBed();
        bed.TabOf("console")!.RequestFocus();
        Assert.Equal(bed.StackOf("console"), bed.Focused);
        Assert.True(bed.Run("dock.float"));
        DockLayout layout = bed.Controller.Layout;
        Assert.Equal(2, layout.Surfaces.Count);
        DockSurface? surface = layout.FindSurface(layout.SurfaceOf(bed.StackOf("console")));
        Assert.NotNull(surface);
        Assert.Equal(DockSurfaceKind.Floating, surface.Kind);
        Assert.Equal(0.0f, surface.Bounds.Width);
        Assert.Equal(0.0f, surface.Bounds.Height);
        bed.Lay();

        // The main surface's space shows it no more.
        Assert.Null(bed.Space.PageOf("console"));
        Assert.True(layout.CheckInvariants(out string why), why);
    }

    private static MenuItem? Row(Menu menu, string text)
    {
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item)
                && string.Equals(item.Text, text, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    private static Menu? Sub(Menu menu, string text) =>
        (Row(menu, text) is MenuSubItem sub) ? sub.SubMenu : null;
}
