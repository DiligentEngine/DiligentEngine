using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// What a layout does: a panel docked, moved, floated, closed and shown again; a floating surface
// or a whole stack moved; the shares set; a stack maximized; a restored layout adopted. Each
// either does what it says or refuses with its reason and changes nothing, and each is followed by
// Normalize.
public sealed partial class DockLayout
{
    /// A panel not docked yet (or hidden) as a tab of `stack`, at `index` (past the end: last),
    /// and made its active one.
    public DockOutcome InsertTab(string panel, DockNodeId stack, int index = -1)
    {
        DockOutcome refused = CanEnter(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        refused = CanTabInto(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        Unhide(panel);
        PlaceTab(panel, stack, index);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A panel not docked yet (or hidden) in a stack of its own beside `stack`, taking `share` of
    /// the room `stack` had.
    public DockOutcome InsertBeside(string panel, DockNodeId stack, DockSide side,
        float share = 0.5f)
    {
        DockOutcome refused = CanEnter(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        refused = CanDockBeside(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        Unhide(panel);
        PlaceBeside(panel, stack, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A panel not docked yet (or hidden) in a stack of its own along a whole surface's edge,
    /// taking `share` of the surface.
    public DockOutcome InsertAtEdge(string panel, DockSurfaceId surface, DockSide side,
        float share = 0.25f)
    {
        DockOutcome refused = CanEnter(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        if (FindSurface(surface) == null)
        {
            return DockOutcome.Refuse("no such surface");
        }

        Unhide(panel);
        PlaceAtEdge(panel, surface, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A docked panel moved to a tab of `stack` (its own: to another place among its tabs).
    public DockOutcome MoveToTab(string panel, DockNodeId stack, int index = -1)
    {
        DockOutcome refused = CanLeave(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        DockNodeId from = StackOf(panel);
        if (from != stack)
        {
            refused = CanTabInto(stack);
            if (!refused.Ok)
            {
                return refused;
            }
        }

        if ((from == stack) && (index >= 0))
        {
            // Reordered among its own tabs: the index is where it ends up.
            DockNode node = FindNode(stack)!;
            uint at = IndexIn(node, panel);
            string moved = node.Panels[(int)at];
            node.Panels.RemoveAt((int)at);
            node.Panels.Insert(System.Math.Min(index, node.Panels.Count), moved);
            node.Active = IndexIn(node, panel);
            return DockOutcome.Fine;
        }

        TakeOut(panel);
        PlaceTab(panel, stack, index);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A docked panel moved into a stack of its own beside `stack`.
    public DockOutcome MoveBeside(string panel, DockNodeId stack, DockSide side,
        float share = 0.5f)
    {
        DockOutcome refused = CanLeave(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        refused = CanDockBeside(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        if ((StackOf(panel) == stack) && (FindNode(stack)!.Panels.Count == 1))
        {
            return DockOutcome.Refuse("a panel alone in its stack cannot go beside itself");
        }

        TakeOut(panel);
        PlaceBeside(panel, stack, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A docked panel moved to a whole surface's edge.
    public DockOutcome MoveToEdge(string panel, DockSurfaceId surface, DockSide side,
        float share = 0.25f)
    {
        DockOutcome refused = CanLeave(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        if (FindSurface(surface) == null)
        {
            return DockOutcome.Refuse("no such surface");
        }

        DockNode from = FindNode(StackOf(panel))!;
        if ((from.Panels.Count == 1) && (from.Parent == Docking.NoDock)
            && (SurfaceOf(from.Id) == surface))
        {
            return DockOutcome.Refuse("a surface's only panel cannot go to its own edge");
        }

        TakeOut(panel);
        PlaceAtEdge(panel, surface, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A panel (docked, hidden or new) in a floating surface of its own at `bounds`.
    public DockOutcome Float(string panel, Rectangle bounds) => Float(panel, bounds, out _);

    /// Float, with the surface it made.
    public DockOutcome Float(string panel, Rectangle bounds, out DockSurfaceId made)
    {
        made = Docking.NoDock;
        if (string.IsNullOrEmpty(panel))
        {
            return DockOutcome.Refuse("a panel needs an id");
        }

        if (StackOf(panel) != Docking.NoDock)
        {
            DockOutcome refused = CanLeave(panel);
            if (!refused.Ok)
            {
                return refused;
            }

            TakeOut(panel);
        }

        Unhide(panel);
        DockNode stack = MakeNode(DockNodeKind.Stack);
        stack.Panels.Add(panel);
        DockSurface surface = new DockSurface
        {
            Id = NextSurface++,
            Kind = DockSurfaceKind.Floating,
            Root = stack.Id,
            Bounds = bounds,
        };

        SurfaceList.Add(surface);
        made = surface.Id;
        Normalize();
        return DockOutcome.Fine;
    }

    /// Every panel of floating `surface` as tabs of `stack`, in its stacks' order (the float's
    /// active panel active there); the surface goes.
    public DockOutcome DockSurfaceInto(DockSurfaceId surface, DockNodeId stack)
    {
        DockOutcome refused = CanDockWhole(surface, stack);
        if (!refused.Ok)
        {
            return refused;
        }

        refused = CanTabInto(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        List<string> panels = [];
        string active = string.Empty;
        CollectPanels(FindSurface(surface)!.Root, panels, ref active);
        if (FindNode(stack)!.Has(Docking.DockStackNoTabs) && (panels.Count > 1))
        {
            return DockOutcome.Refuse("that stack holds one panel");
        }

        List<DockNodeId> stacks = [];
        StacksOf(surface, stacks);
        foreach (DockNodeId id in stacks)
        {
            if (FindNode(id)!.Has(Docking.DockStackLocked))
            {
                return DockOutcome.Refuse("a stack in it is locked");
            }
        }

        foreach (string panel in panels)
        {
            TakeOut(panel);
            PlaceTab(panel, stack, -1);
        }

        DockNode into = FindNode(stack)!;
        into.Active = IndexIn(into, active);

        // The emptied surface goes.
        Normalize();
        return DockOutcome.Fine;
    }

    /// Floating `surface`'s whole tree beside `stack`, taking `share` of its room; the surface
    /// goes.
    public DockOutcome DockSurfaceBeside(DockSurfaceId surface, DockNodeId stack, DockSide side,
        float share = 0.5f)
    {
        DockOutcome refused = CanDockWhole(surface, stack);
        if (!refused.Ok)
        {
            return refused;
        }

        refused = CanDockBeside(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        PlaceNodeBeside(Lift(surface), stack, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// Floating `surface`'s whole tree along the edge of surface `into`; the floating one goes.
    public DockOutcome DockSurfaceAtEdge(DockSurfaceId surface, DockSurfaceId into, DockSide side,
        float share = 0.25f)
    {
        DockSurface? from = FindSurface(surface);
        if ((from == null) || (from.Kind != DockSurfaceKind.Floating))
        {
            return DockOutcome.Refuse("not a floating surface");
        }

        if (FindSurface(into) == null)
        {
            return DockOutcome.Refuse("no such surface");
        }

        if (into == surface)
        {
            return DockOutcome.Refuse("a surface cannot dock into itself");
        }

        PlaceNodeAtEdge(Lift(surface), into, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// Every panel of `stack` as tabs of `into` at `index` (-1: last), in order, its active panel
    /// active there; the emptied stack goes (the central one stays, empty).
    public DockOutcome MoveStackInto(DockNodeId stack, DockNodeId into, int index = -1)
    {
        DockOutcome refused = CanMoveStack(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        if (stack == into)
        {
            return DockOutcome.Refuse("a stack cannot go into itself");
        }

        refused = CanTabInto(into);
        if (!refused.Ok)
        {
            return refused;
        }

        DockNode from = FindNode(stack)!;
        if (FindNode(into)!.Has(Docking.DockStackNoTabs) && (from.Panels.Count > 1))
        {
            return DockOutcome.Refuse("that stack holds one panel");
        }

        List<string> panels = [..from.Panels];
        string active = panels[System.Math.Min((int)from.Active, panels.Count - 1)];
        int intoCount = FindNode(into)!.Panels.Count;
        int at = (index < 0) ? intoCount : System.Math.Min(index, intoCount);
        foreach (string panel in panels)
        {
            TakeOut(panel);
            PlaceTab(panel, into, at++);
        }

        DockNode target = FindNode(into)!;
        target.Active = IndexIn(target, active);
        Normalize();
        return DockOutcome.Fine;
    }

    /// `stack` beside `target`, taking `share` of its room (a float it was all of goes).
    public DockOutcome MoveStackBeside(DockNodeId stack, DockNodeId target, DockSide side,
        float share = 0.5f)
    {
        DockOutcome refused = CanMoveStack(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        if (stack == target)
        {
            return DockOutcome.Refuse("a stack cannot go beside itself");
        }

        refused = CanDockBeside(target);
        if (!refused.Ok)
        {
            return refused;
        }

        PlaceNodeBeside(TakeStack(stack), target, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// `stack` along the whole edge of `surface`.
    public DockOutcome MoveStackToEdge(DockNodeId stack, DockSurfaceId surface, DockSide side,
        float share = 0.25f)
    {
        DockOutcome refused = CanMoveStack(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        DockSurface? into = FindSurface(surface);
        if (into == null)
        {
            return DockOutcome.Refuse("no such surface");
        }

        if (into.Root == stack)
        {
            return DockOutcome.Refuse("a surface's only stack cannot go to its own edge");
        }

        PlaceNodeAtEdge(TakeStack(stack), surface, side, share);
        Normalize();
        return DockOutcome.Fine;
    }

    /// `stack` in a floating surface of its own at `bounds`.
    public DockOutcome FloatStack(DockNodeId stack, Rectangle bounds) =>
        FloatStack(stack, bounds, out _);

    /// FloatStack, with the surface it made.
    public DockOutcome FloatStack(DockNodeId stack, Rectangle bounds, out DockSurfaceId made)
    {
        made = Docking.NoDock;
        DockOutcome refused = CanMoveStack(stack);
        if (!refused.Ok)
        {
            return refused;
        }

        DockSurface from = FindSurface(SurfaceOf(stack))!;
        if ((from.Kind == DockSurfaceKind.Floating) && (from.Root == stack))
        {
            return DockOutcome.Refuse("it floats alone already");
        }

        DockNodeId moved = TakeStack(stack);
        DockSurface surface = new DockSurface
        {
            Id = NextSurface++,
            Kind = DockSurfaceKind.Floating,
            Root = moved,
            Bounds = bounds,
        };

        SurfaceList.Add(surface);
        made = surface.Id;
        Normalize();
        return DockOutcome.Fine;
    }

    /// A docked panel closed: no longer docked, its place kept to show it there again.
    public DockOutcome Close(string panel)
    {
        DockOutcome refused = CanLeave(panel);
        if (!refused.Ok)
        {
            return refused;
        }

        DockNodeId stackId = StackOf(panel);
        DockNode stack = FindNode(stackId)!;
        DockHidden hidden = new DockHidden
        {
            Panel = panel,
        };

        hidden.Last.Surface = SurfaceOf(stackId);
        hidden.Last.Stack = stackId;
        hidden.Last.Index = IndexIn(stack, panel);
        foreach (string other in stack.Panels)
        {
            if (!string.Equals(other, panel, StringComparison.Ordinal))
            {
                hidden.Last.Neighbours.Add(other);
            }
        }

        if (hidden.Last.Neighbours.Count == 0)
        {
            // Alone: those in the stack beside it.
            NeighboursBeside(stackId, hidden.Last.Neighbours);
        }

        TakeOut(panel);
        HiddenList.Add(hidden);
        Normalize();
        return DockOutcome.Fine;
    }

    /// A closed panel shown again where it was: among its stack's tabs; that stack gone, beside a
    /// neighbour from then; none of them docked, in the central stack.
    public DockOutcome Show(string panel)
    {
        DockHidden? hidden = FindHidden(panel);
        if (hidden == null)
        {
            return DockOutcome.Refuse(
                (StackOf(panel) != Docking.NoDock) ? "it is docked" : "it was never closed");
        }

        // Its place copied: the insert lets the hidden entry go.
        DockPlace last = new DockPlace();
        last.Set(hidden.Last);
        DockNode? stack = FindNode(last.Stack);
        if ((stack != null) && stack.IsStack && CanTabInto(last.Stack).Ok)
        {
            return InsertTab(panel, last.Stack, (int)last.Index);
        }

        foreach (string neighbour in last.Neighbours)
        {
            DockNodeId near = StackOf(neighbour);
            if ((near != Docking.NoDock) && CanDockBeside(near).Ok)
            {
                return InsertBeside(panel, near, DockSide.End);
            }
        }

        DockNodeId central = CentralStack;
        if (central != Docking.NoDock)
        {
            return InsertTab(panel, central);
        }

        return DockOutcome.Refuse("there is nowhere to show it");
    }

    /// A closed panel's place let go: it is no longer remembered.
    public DockOutcome Forget(string panel)
    {
        if (FindHidden(panel) == null)
        {
            return DockOutcome.Refuse("it is not closed");
        }

        Unhide(panel);
        return DockOutcome.Fine;
    }

    /// A docked panel made its stack's active tab.
    public DockOutcome Activate(string panel)
    {
        DockNodeId stack = StackOf(panel);
        if (stack == Docking.NoDock)
        {
            return DockOutcome.Refuse("it is not docked");
        }

        DockNode node = FindNode(stack)!;
        node.Active = IndexIn(node, panel);
        return DockOutcome.Fine;
    }

    /// A split's children's shares (any scale; one each).
    public DockOutcome SetWeights(DockNodeId split, ReadOnlySpan<float> weights)
    {
        DockNode? node = FindNode(split);
        if ((node == null) || node.IsStack)
        {
            return DockOutcome.Refuse("not a split");
        }

        if (weights.Length != node.Children.Count)
        {
            return DockOutcome.Refuse("a share for each child");
        }

        for (int i = 0; i < weights.Length; i++)
        {
            node.Weights[i] = CoreMath.Max(weights[i], 0.0f);
        }

        Normalize();
        return DockOutcome.Fine;
    }

    /// A stack shown alone over its surface (NoDock on a surface: none).
    public DockOutcome Maximize(DockNodeId stack)
    {
        DockNode? node = FindNode(stack);
        if ((node == null) || !node.IsStack)
        {
            return DockOutcome.Refuse("not a stack");
        }

        FindSurface(SurfaceOf(stack))!.Maximized = stack;
        return DockOutcome.Fine;
    }

    public DockOutcome Restore(DockSurfaceId surface)
    {
        DockSurface? found = FindSurface(surface);
        if (found == null)
        {
            return DockOutcome.Refuse("no such surface");
        }

        found.Maximized = Docking.NoDock;
        return DockOutcome.Fine;
    }

    public DockOutcome SetStackFlags(DockNodeId stack, uint flags)
    {
        DockNode? node = FindNode(stack);
        if ((node == null) || !node.IsStack)
        {
            return DockOutcome.Refuse("not a stack");
        }

        if (node.Has(Docking.DockStackCentral)
            != ((flags & Docking.DockStackCentral) != 0))
        {
            return DockOutcome.Refuse("the central stack is the layout's own");
        }

        node.Flags = flags;
        return DockOutcome.Fine;
    }

    /// A floating surface's place and screen (what a host reports when the layout is taken).
    public DockOutcome SetSurfaceBounds(DockSurfaceId surface, Rectangle bounds, string screen,
        float scale)
    {
        DockSurface? found = FindSurface(surface);
        if (found == null)
        {
            return DockOutcome.Refuse("no such surface");
        }

        found.Bounds = bounds;
        found.Screen = screen;
        found.Scale = scale;
        return DockOutcome.Fine;
    }

    /// `read` (a layout restored from text) made this one, if it holds together; refused with what
    /// does not, this one unchanged. A panel it names that is not registered stays, a placeholder
    /// for when it is; one registered (in `known`) that it names nowhere goes to its default
    /// place; a floating surface off every one of `screens` (logical units; none: no check) comes
    /// back onto the first, no larger than it. `read` itself is left as it is: a copy of it is
    /// adopted.
    public DockOutcome Adopt(DockLayout read, ReadOnlySpan<DockDefault> known,
        ReadOnlySpan<Rectangle> screens = default)
    {
        ArgumentNullException.ThrowIfNull(read);

        string broken = read.Broken();
        if (broken.Length != 0)
        {
            return DockOutcome.Refuse(broken);
        }

        DockLayout taken = new DockLayout();
        taken.Set(read);
        foreach (DockDefault panel in known)
        {
            if ((taken.StackOf(panel.Panel) != Docking.NoDock)
                || (taken.FindHidden(panel.Panel) != null))
            {
                continue;
            }

            DockOutcome placed = panel.Central
                ? taken.InsertTab(panel.Panel, taken.CentralStack)
                : taken.InsertAtEdge(
                    panel.Panel, taken.MainSurface, panel.Side, panel.Share);
            if (!placed.Ok)
            {
                return placed;
            }
        }

        if (!screens.IsEmpty)
        {
            foreach (DockSurface surface in taken.SurfaceList)
            {
                if (surface.Kind != DockSurfaceKind.Floating)
                {
                    continue;
                }

                bool on = false;
                Rectangle bounds = surface.Bounds;
                foreach (Rectangle screen in screens)
                {
                    on = on
                        || ((bounds.X < screen.X + screen.Width)
                            && (bounds.X + bounds.Width > screen.X)
                            && (bounds.Y < screen.Y + screen.Height)
                            && (bounds.Y + bounds.Height > screen.Y));
                }

                if (on)
                {
                    continue;
                }

                Rectangle first = screens[0];
                bounds.Width = CoreMath.Min(bounds.Width, first.Width);
                bounds.Height = CoreMath.Min(bounds.Height, first.Height);
                bounds.X = first.X + ((first.Width - bounds.Width) * 0.5f);
                bounds.Y = first.Y + ((first.Height - bounds.Height) * 0.5f);
                surface.Bounds = bounds;
            }
        }

        Swap(taken);
        return DockOutcome.Fine;
    }
}
