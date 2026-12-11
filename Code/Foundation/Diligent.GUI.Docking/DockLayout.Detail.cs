using System;
using System.Collections.Generic;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// What a layout keeps to itself: the checks every operation runs first, the changes they make, and
// the normalizing that follows each.
public sealed partial class DockLayout
{
    // What does not hold together; empty when it all does.
    private string Broken()
    {
        if ((SurfaceList.Count == 0) || (SurfaceList[0].Kind != DockSurfaceKind.Main))
        {
            return "the main surface is not first";
        }

        foreach (DockNode node in NodeList)
        {
            // A new one would collide.
            if ((node.Id == Docking.NoDock) || (node.Id >= NextNode))
            {
                return "a node's id past the next one made";
            }
        }

        foreach (DockSurface surface in SurfaceList)
        {
            if ((surface.Id == Docking.NoDock) || (surface.Id >= NextSurface))
            {
                return "a surface's id past the next one made";
            }
        }

        List<DockNodeId> seen = [];
        List<string> panels = [];
        foreach (DockSurface surface in SurfaceList)
        {
            DockNode? root = FindNode(surface.Root);
            if ((root == null) || (root.Parent != Docking.NoDock))
            {
                return "a surface's root is missing or has a parent";
            }

            List<DockNodeId> todo = [root.Id];
            int surfacePanels = 0;
            while (todo.Count != 0)
            {
                DockNodeId id = todo[^1];
                todo.RemoveAt(todo.Count - 1);
                foreach (DockNodeId s in seen)
                {
                    if (s == id)
                    {
                        return "a node is in two places";
                    }
                }

                seen.Add(id);
                DockNode? node = FindNode(id);
                if (node == null)
                {
                    return "a child is missing";
                }

                if (node.IsStack)
                {
                    string stackBroken = BrokenStack(node, panels, ref surfacePanels);
                    if (stackBroken.Length != 0)
                    {
                        return stackBroken;
                    }

                    continue;
                }

                string splitBroken = BrokenSplit(node, todo);
                if (splitBroken.Length != 0)
                {
                    return splitBroken;
                }
            }

            if ((surface.Kind == DockSurfaceKind.Floating) && (surfacePanels == 0))
            {
                return "an empty floating surface";
            }
        }

        if (seen.Count != NodeList.Count)
        {
            return "a node in no surface";
        }

        DockNodeId central = CentralStack;
        if ((central == Docking.NoDock) || (SurfaceOf(central) != MainSurface))
        {
            return "the central stack is not in the main surface";
        }

        foreach (DockHidden hidden in HiddenList)
        {
            foreach (string p in panels)
            {
                if (string.Equals(p, hidden.Panel, StringComparison.Ordinal))
                {
                    return "a panel both docked and hidden";
                }
            }
        }

        return string.Empty;
    }

    private static string BrokenStack(DockNode node, List<string> panels, ref int surfacePanels)
    {
        if ((node.Panels.Count == 0) && !node.Has(Docking.DockStackCentral))
        {
            return "an empty stack";
        }

        if ((node.Panels.Count != 0) && (node.Active >= (uint)node.Panels.Count))
        {
            return "an active tab past the end";
        }

        foreach (string panel in node.Panels)
        {
            foreach (string p in panels)
            {
                if (string.Equals(p, panel, StringComparison.Ordinal))
                {
                    return "a panel docked twice";
                }
            }

            panels.Add(panel);
            surfacePanels++;
        }

        return string.Empty;
    }

    private string BrokenSplit(DockNode node, List<DockNodeId> todo)
    {
        if ((node.Children.Count < 2) || (node.Weights.Count != node.Children.Count))
        {
            return "a split of fewer than two, or shares not one each";
        }

        float sum = 0.0f;
        for (int c = 0; c < node.Children.Count; c++)
        {
            // Each a positive number: a NaN made the sum NaN, which no comparison refuses, and a
            // negative share could be made up by the others.
            float share = node.Weights[c];
            if (!float.IsFinite(share) || (share <= 0.0f))
            {
                return "a share that is not a positive number";
            }

            sum += share;
            DockNode? child = FindNode(node.Children[c]);
            if ((child == null) || (child.Parent != node.Id))
            {
                return "a child's parent is not its split";
            }

            if (!child.IsStack && (child.Axis == node.Axis))
            {
                return "a split inside a split of its axis";
            }

            todo.Add(child.Id);
        }

        if (CoreMath.Abs(sum - 1.0f) > 1.0e-3f)
        {
            return "shares that do not sum to one";
        }

        return string.Empty;
    }

    private static uint IndexIn(DockNode stack, ReadOnlySpan<char> panel)
    {
        for (int i = 0; i < stack.Panels.Count; i++)
        {
            if (panel.Equals(stack.Panels[i], StringComparison.Ordinal))
            {
                return (uint)i;
            }
        }

        return 0;
    }

    // Removes child `index` from `split`, its share to its neighbours in proportion to theirs.
    private static void RemoveChild(DockNode split, int index)
    {
        float gone = split.Weights[index];
        split.Children.RemoveAt(index);
        split.Weights.RemoveAt(index);
        float before = (index > 0) ? split.Weights[index - 1] : 0.0f;
        float after = (index < split.Weights.Count) ? split.Weights[index] : 0.0f;
        float both = before + after;
        if (index > 0)
        {
            split.Weights[index - 1] += (both > 0.0f) ? (gone * before / both) : gone;
        }

        if (index < split.Weights.Count)
        {
            split.Weights[index] +=
                (both > 0.0f) ? (gone * after / both) : ((index > 0) ? 0.0f : gone);
        }
    }

    private DockOutcome CanEnter(ReadOnlySpan<char> panel)
    {
        if (panel.Length == 0)
        {
            return DockOutcome.Refuse("a panel needs an id");
        }

        if (StackOf(panel) != Docking.NoDock)
        {
            return DockOutcome.Refuse("it is docked already: move it");
        }

        return DockOutcome.Fine;
    }

    private DockOutcome CanLeave(ReadOnlySpan<char> panel)
    {
        DockNodeId stack = StackOf(panel);
        if (stack == Docking.NoDock)
        {
            return DockOutcome.Refuse("it is not docked");
        }

        if (FindNode(stack)!.Has(Docking.DockStackLocked))
        {
            return DockOutcome.Refuse("its stack is locked");
        }

        return DockOutcome.Fine;
    }

    private DockOutcome CanTabInto(DockNodeId stack)
    {
        DockNode? node = FindNode(stack);
        if ((node == null) || !node.IsStack)
        {
            return DockOutcome.Refuse("not a stack");
        }

        if (node.Has(Docking.DockStackLocked))
        {
            return DockOutcome.Refuse("that stack is locked");
        }

        if (node.Has(Docking.DockStackNoTabs) && (node.Panels.Count != 0))
        {
            return DockOutcome.Refuse("that stack holds one panel");
        }

        return DockOutcome.Fine;
    }

    // A floating surface, docked whole at `stack` of another surface.
    private DockOutcome CanDockWhole(DockSurfaceId surface, DockNodeId stack)
    {
        DockSurface? from = FindSurface(surface);
        if ((from == null) || (from.Kind != DockSurfaceKind.Floating))
        {
            return DockOutcome.Refuse("not a floating surface");
        }

        if (FindNode(stack) == null)
        {
            return DockOutcome.Refuse("no such stack");
        }

        if (SurfaceOf(stack) == surface)
        {
            return DockOutcome.Refuse("a surface cannot dock into itself");
        }

        return DockOutcome.Fine;
    }

    // A stack picked up whole: one there, with panels, not locked.
    private DockOutcome CanMoveStack(DockNodeId stack)
    {
        DockNode? node = FindNode(stack);
        if ((node == null) || !node.IsStack)
        {
            return DockOutcome.Refuse("not a stack");
        }

        if (node.Panels.Count == 0)
        {
            return DockOutcome.Refuse("the stack is empty");
        }

        if (node.Has(Docking.DockStackLocked))
        {
            return DockOutcome.Refuse("its stack is locked");
        }

        return DockOutcome.Fine;
    }

    private DockOutcome CanDockBeside(DockNodeId stack)
    {
        DockNode? node = FindNode(stack);
        if ((node == null) || !node.IsStack)
        {
            return DockOutcome.Refuse("not a stack");
        }

        if (node.Has(Docking.DockStackNoSplit))
        {
            return DockOutcome.Refuse("nothing docks beside that stack");
        }

        return DockOutcome.Fine;
    }

    // A node of the table's.
    private DockNode MakeNode(DockNodeKind kind)
    {
        DockNode node = new DockNode
        {
            Id = NextNode++,
            Kind = kind,
        };

        NodeList.Add(node);
        return node;
    }

    private void Unhide(ReadOnlySpan<char> panel)
    {
        for (int i = 0; i < HiddenList.Count; i++)
        {
            if (panel.Equals(HiddenList[i].Panel, StringComparison.Ordinal))
            {
                HiddenList.RemoveAt(i);
                return;
            }
        }
    }

    // Out of its stack, which may be left empty until Normalize.
    private void TakeOut(ReadOnlySpan<char> panel)
    {
        DockNode stack = FindNode(StackOf(panel))!;
        uint at = IndexIn(stack, panel);
        stack.Panels.RemoveAt((int)at);
        if ((stack.Active > at) || (stack.Active >= (uint)stack.Panels.Count))
        {
            stack.Active = (stack.Active > 0) ? (stack.Active - 1) : 0;
        }
    }

    private void PlaceTab(string panel, DockNodeId stackId, int index)
    {
        DockNode stack = FindNode(stackId)!;
        int at = (index < 0)
            ? stack.Panels.Count
            : System.Math.Min(index, stack.Panels.Count);
        stack.Panels.Insert(at, panel);
        stack.Active = (uint)at;
    }

    // A new stack holding `panel`, `share` of `targetId`'s room, on `side` of it.
    private void PlaceBeside(string panel, DockNodeId targetId, DockSide side, float share)
    {
        DockNode made = MakeNode(DockNodeKind.Stack);
        made.Panels.Add(panel);
        PlaceNodeBeside(made.Id, targetId, side, share);
    }

    // Node `madeId` (a root of none) `share` of `targetId`'s room, on `side` of it.
    private void PlaceNodeBeside(DockNodeId madeId, DockNodeId targetId, DockSide side,
        float share)
    {
        share = CoreMath.Clamp(share, 0.05f, 0.95f);
        DockNode target = FindNode(targetId)!;
        DockAxis axis = Docking.AxisOf(side);
        DockNode? parent = FindNode(target.Parent);
        if ((parent != null) && (parent.Axis == axis))
        {
            // A sibling in the split it is in: its share parted between them.
            int at = 0;
            while (parent.Children[at] != targetId)
            {
                at++;
            }

            float had = parent.Weights[at];
            parent.Weights[at] = had * (1.0f - share);
            int place = Docking.IsBefore(side) ? at : (at + 1);
            parent.Children.Insert(place, madeId);
            parent.Weights.Insert(place, had * share);
            FindNode(madeId)!.Parent = parent.Id;
            return;
        }

        Wrap(targetId, madeId, axis, Docking.IsBefore(side), share);
    }

    // A new stack holding `panel` along the whole surface's edge.
    private void PlaceAtEdge(string panel, DockSurfaceId surfaceId, DockSide side, float share)
    {
        DockNode made = MakeNode(DockNodeKind.Stack);
        made.Panels.Add(panel);
        PlaceNodeAtEdge(made.Id, surfaceId, side, share);
    }

    // Node `madeId` (a root of none) along the whole surface's edge.
    private void PlaceNodeAtEdge(DockNodeId madeId, DockSurfaceId surfaceId, DockSide side,
        float share)
    {
        share = CoreMath.Clamp(share, 0.05f, 0.95f);
        DockAxis axis = Docking.AxisOf(side);
        DockNode root = FindNode(FindSurface(surfaceId)!.Root)!;
        if (!root.IsStack && (root.Axis == axis))
        {
            for (int w = 0; w < root.Weights.Count; w++)
            {
                root.Weights[w] *= 1.0f - share;
            }

            int place = Docking.IsBefore(side) ? 0 : root.Children.Count;
            root.Children.Insert(place, madeId);
            root.Weights.Insert(place, share);
            FindNode(madeId)!.Parent = root.Id;
            return;
        }

        Wrap(root.Id, madeId, axis, Docking.IsBefore(side), share);
    }

    // `targetId` and `madeId` in a new split of `axis` where `targetId` was, `madeId` first when
    // `before`, with `share` of the room.
    private void Wrap(DockNodeId targetId, DockNodeId madeId, DockAxis axis, bool before,
        float share)
    {
        DockNode split = MakeNode(DockNodeKind.Split);
        DockNodeId splitId = split.Id;
        split.Axis = axis;
        DockNode target = FindNode(targetId)!;
        split.Parent = target.Parent;
        DockNode? parent = FindNode(target.Parent);
        if (parent != null)
        {
            for (int c = 0; c < parent.Children.Count; c++)
            {
                if (parent.Children[c] == targetId)
                {
                    parent.Children[c] = splitId;
                }
            }
        }
        else
        {
            foreach (DockSurface surface in SurfaceList)
            {
                if (surface.Root == targetId)
                {
                    surface.Root = splitId;
                }
            }
        }

        split.Children.Add(before ? madeId : targetId);
        split.Children.Add(before ? targetId : madeId);
        split.Weights.Add(before ? share : (1.0f - share));
        split.Weights.Add(before ? (1.0f - share) : share);
        FindNode(targetId)!.Parent = splitId;
        FindNode(madeId)!.Parent = splitId;
    }

    private void Erase(DockNodeId id)
    {
        for (int i = 0; i < NodeList.Count; i++)
        {
            if (NodeList[i].Id == id)
            {
                NodeList.RemoveAt(i);
                return;
            }
        }
    }

    // Detaches `id` from where it is (its parent, or its surface: a floating surface goes; the
    // main one is never left without a root, since its central stack is never removed).
    private void Detach(DockNodeId id)
    {
        DockNode node = FindNode(id)!;
        DockNode? parent = FindNode(node.Parent);
        if (parent != null)
        {
            for (int i = 0; i < parent.Children.Count; i++)
            {
                if (parent.Children[i] == id)
                {
                    RemoveChild(parent, i);
                    break;
                }
            }

            return;
        }

        for (int i = 0; i < SurfaceList.Count; i++)
        {
            if ((SurfaceList[i].Root == id)
                && (SurfaceList[i].Kind == DockSurfaceKind.Floating))
            {
                SurfaceList.RemoveAt(i);
                return;
            }
        }
    }

    // Puts `childId` where `splitId` was (in its parent, with its share; or as a surface's root).
    private void Replace(DockNodeId splitId, DockNodeId childId)
    {
        DockNode split = FindNode(splitId)!;
        DockNodeId parentId = split.Parent;
        DockNode? parent = FindNode(parentId);
        if (parent != null)
        {
            for (int c = 0; c < parent.Children.Count; c++)
            {
                if (parent.Children[c] == splitId)
                {
                    parent.Children[c] = childId;
                }
            }
        }
        else
        {
            foreach (DockSurface surface in SurfaceList)
            {
                if (surface.Root == splitId)
                {
                    surface.Root = childId;
                }
            }
        }

        FindNode(childId)!.Parent = parentId;
    }

    // A stack taken from where it is, the root of none now, to be placed (a float it was all of
    // goes). The central stack stays where it is, emptied: a new stack takes its panels and goes.
    private DockNodeId TakeStack(DockNodeId stack)
    {
        if (FindNode(stack)!.Has(Docking.DockStackCentral))
        {
            DockNode made = MakeNode(DockNodeKind.Stack);
            DockNode central = FindNode(stack)!;
            made.Panels.AddRange(central.Panels);
            made.Active = central.Active;
            central.Panels.Clear();
            central.Active = 0;
            return made.Id;
        }

        Detach(stack);
        FindNode(stack)!.Parent = Docking.NoDock;
        return stack;
    }

    // A floating surface's root taken off it (the root of none now) and the surface gone.
    private DockNodeId Lift(DockSurfaceId surface)
    {
        DockNodeId root = FindSurface(surface)!.Root;

        // A floating surface's root: the surface goes.
        Detach(root);
        FindNode(root)!.Parent = Docking.NoDock;
        return root;
    }

    // The panels under `id`, in order (stacks depth first), appended to `outPanels`, and the first
    // stack's active one in `active`.
    private void CollectPanels(DockNodeId id, List<string> outPanels, ref string active)
    {
        DockNode? node = FindNode(id);
        if (node == null)
        {
            return;
        }

        if (node.IsStack)
        {
            if ((active.Length == 0) && (node.Panels.Count != 0))
            {
                active = node.Panels[System.Math.Min((int)node.Active, node.Panels.Count - 1)];
            }

            outPanels.AddRange(node.Panels);
            return;
        }

        foreach (DockNodeId child in node.Children)
        {
            CollectPanels(child, outPanels, ref active);
        }
    }

    private void StacksOf(DockSurfaceId surface, List<DockNodeId> outStacks)
    {
        foreach (DockNode node in NodeList)
        {
            if (node.IsStack && (SurfaceOf(node.Id) == surface))
            {
                outStacks.Add(node.Id);
            }
        }
    }

    // This layout and `other` trade what they hold.
    private void Swap(DockLayout other)
    {
        List<DockNode> nodes = [..NodeList];
        NodeList.Clear();
        NodeList.AddRange(other.NodeList);
        other.NodeList.Clear();
        other.NodeList.AddRange(nodes);

        List<DockSurface> surfaces = [..SurfaceList];
        SurfaceList.Clear();
        SurfaceList.AddRange(other.SurfaceList);
        other.SurfaceList.Clear();
        other.SurfaceList.AddRange(surfaces);

        List<DockHidden> hidden = [..HiddenList];
        HiddenList.Clear();
        HiddenList.AddRange(other.HiddenList);
        other.HiddenList.Clear();
        other.HiddenList.AddRange(hidden);

        (NextNode, other.NextNode) = (other.NextNode, NextNode);
        (NextSurface, other.NextSurface) = (other.NextSurface, NextSurface);
    }

    private void Normalize()
    {
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; (i < NodeList.Count) && !changed; i++)
            {
                DockNode node = NodeList[i];
                if (node.IsStack)
                {
                    // An empty stack goes, but the central one.
                    if ((node.Panels.Count == 0) && !node.Has(Docking.DockStackCentral))
                    {
                        DockNodeId emptied = node.Id;
                        Detach(emptied);
                        Erase(emptied);
                        changed = true;
                    }

                    continue;
                }

                DockNodeId id = node.Id;
                if (node.Children.Count <= 1)
                {
                    // A split of one gives way to it (of none, goes).
                    if (node.Children.Count == 1)
                    {
                        Replace(id, node.Children[0]);
                    }
                    else
                    {
                        Detach(id);
                    }

                    Erase(id);
                    changed = true;
                    continue;
                }

                changed = MergeSameAxis(node);
            }
        }

        NormalizeShares();
    }

    // A split of its own axis inside `node`: its children merged in, sharing its share.
    private bool MergeSameAxis(DockNode node)
    {
        DockNodeId id = node.Id;
        for (int c = 0; c < node.Children.Count; c++)
        {
            DockNode? child = FindNode(node.Children[c]);
            if ((child == null) || child.IsStack || (child.Axis != node.Axis))
            {
                continue;
            }

            DockNodeId childId = child.Id;
            List<DockNodeId> grand = [..child.Children];
            List<float> shares = [..child.Weights];
            float sum = 0.0f;
            foreach (float share in shares)
            {
                sum += share;
            }

            float had = node.Weights[c];
            node.Children.RemoveAt(c);
            node.Weights.RemoveAt(c);
            for (int g = 0; g < grand.Count; g++)
            {
                node.Children.Insert(c + g, grand[g]);
                node.Weights.Insert(
                    c + g, (sum > 0.0f) ? (had * shares[g] / sum) : (had / grand.Count));
                FindNode(grand[g])!.Parent = id;
            }

            Erase(childId);
            return true;
        }

        return false;
    }

    // Shares summing to one; actives within their stacks; maximized stacks still there.
    private void NormalizeShares()
    {
        foreach (DockNode node in NodeList)
        {
            if (node.IsStack)
            {
                if (node.Active >= (uint)node.Panels.Count)
                {
                    node.Active = (node.Panels.Count == 0) ? 0 : (uint)(node.Panels.Count - 1);
                }

                continue;
            }

            float sum = 0.0f;
            foreach (float weight in node.Weights)
            {
                sum += weight;
            }

            for (int w = 0; w < node.Weights.Count; w++)
            {
                node.Weights[w] =
                    (sum > 0.0f) ? (node.Weights[w] / sum) : (1.0f / node.Weights.Count);
            }
        }

        foreach (DockSurface surface in SurfaceList)
        {
            if ((surface.Maximized != Docking.NoDock)
                && (SurfaceOf(surface.Maximized) != surface.Id))
            {
                surface.Maximized = Docking.NoDock;
            }
        }
    }

    // The panels of the stacks beside `stack` (its split's other children), appended to
    // `outPanels`.
    private void NeighboursBeside(DockNodeId stack, List<string> outPanels)
    {
        DockNode? node = FindNode(stack);
        DockNode? parent = (node != null) ? FindNode(node.Parent) : null;
        if (parent == null)
        {
            return;
        }

        foreach (DockNodeId sibling in parent.Children)
        {
            if (sibling == stack)
            {
                continue;
            }

            // The stacks in the sibling's subtree, nearest first: enough to find a place near.
            List<DockNodeId> todo = [sibling];
            while (todo.Count != 0)
            {
                DockNode? at = FindNode(todo[0]);
                todo.RemoveAt(0);
                if (at == null)
                {
                    continue;
                }

                if (at.IsStack)
                {
                    outPanels.AddRange(at.Panels);
                }
                else
                {
                    todo.AddRange(at.Children);
                }
            }
        }
    }
}
