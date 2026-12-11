using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// DockLayout: a dock layout as plain data.
//
// The layout is data, not widgets: what the dock widgets show is reconciled from it, a drop's
// preview is an operation run on a copy of it, and it is tested without a GUI. Surfaces are the
// main window's and each floating window's, each a whole tree (a floating window can be docked
// into, and docks whole: its panels as a stack's tabs, or its tree beside a stack or along an
// edge). Nodes live in one table by stable id: a split has an axis, children and their weights (a
// share each, summing to one), a stack its panels (by registered id, never by title), the active
// one and its flags. The main surface has one central stack (the documents' area), kept when it is
// empty. A panel closed keeps its last place, to be shown there again.
//
// An operation either does what it says or refuses with its reason and changes nothing; none falls
// back to doing something else. After each, the layout is normalized: a stack left empty goes (not
// the central one), a split left with one child gives way to it, a split inside a split of the
// same axis is merged into it, weights sum to one, a floating surface left empty goes. A child
// that goes gives its share to its neighbours, the rest keeping theirs.
//
// WHAT THE PORT DROPPED, and it runs through the whole file: the Beef copied every panel id it was
// handed before it changed anything, because a caller's StringView could be a view of a string the
// layout was about to delete. A C# string cannot be let go under its holder, so those copies and
// the comments explaining them are gone; what is left is the operations themselves.

/// What a layout's nodes and surfaces are numbered from, and what a stack allows.
public static partial class Docking
{
    /// No node, no surface.
    public const uint NoDock = 0;

    /// The main surface's documents area: kept when empty.
    public const uint DockStackCentral = 1 << 0;

    /// No panel tabs into it or leaves it.
    public const uint DockStackLocked = 1 << 1;

    /// Nothing docks beside it.
    public const uint DockStackNoSplit = 1 << 2;

    /// One panel, no more tabs into it.
    public const uint DockStackNoTabs = 1 << 3;

    public static DockAxis AxisOf(DockSide side) =>
        ((side == DockSide.Start) || (side == DockSide.End))
            ? DockAxis.Horizontal
            : DockAxis.Vertical;

    public static bool IsBefore(DockSide side) =>
        (side == DockSide.Start) || (side == DockSide.Top);
}

public enum DockAxis : byte
{
    /// Side by side, from the inline start.
    Horizontal,

    /// One above another.
    Vertical,
}

/// Where beside a stack (or at a surface's edge) a panel goes: the inline start or end, the top or
/// the bottom.
public enum DockSide : byte
{
    Start,
    End,
    Top,
    Bottom,
}

public enum DockNodeKind : byte
{
    Split,
    Stack,
}

public sealed class DockNode
{
    public DockNodeId Id { get; set; } = Docking.NoDock;

    /// NoDock: a surface's root.
    public DockNodeId Parent { get; set; } = Docking.NoDock;

    public DockNodeKind Kind { get; set; } = DockNodeKind.Stack;

    /// A split's.
    public DockAxis Axis { get; set; } = DockAxis.Horizontal;

    public List<DockNodeId> Children { get; } = [];

    /// A share each, summing to one.
    public List<float> Weights { get; } = [];

    /// A stack's.
    public List<string> Panels { get; } = [];

    public uint Active { get; set; }

    public uint Flags { get; set; }

    public bool IsStack => Kind == DockNodeKind.Stack;

    public bool Has(uint flag) => (Flags & flag) != 0;

    public void Set(DockNode other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Id = other.Id;
        Parent = other.Parent;
        Kind = other.Kind;
        Axis = other.Axis;
        Children.Clear();
        Children.AddRange(other.Children);
        Weights.Clear();
        Weights.AddRange(other.Weights);
        Panels.Clear();
        Panels.AddRange(other.Panels);
        Active = other.Active;
        Flags = other.Flags;
    }
}

public enum DockSurfaceKind : byte
{
    Main,
    Floating,
}

public sealed class DockSurface
{
    public DockSurfaceId Id { get; set; } = Docking.NoDock;

    public DockSurfaceKind Kind { get; set; } = DockSurfaceKind.Main;

    public DockNodeId Root { get; set; } = Docking.NoDock;

    /// A floating one's, in logical units on its screen.
    public Rectangle Bounds { get; set; } = new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);

    /// The screen it was on (by name).
    public string Screen { get; set; } = string.Empty;

    /// That screen's scale.
    public float Scale { get; set; } = 1.0f;

    /// A stack shown alone over the surface.
    public DockNodeId Maximized { get; set; } = Docking.NoDock;

    public void Set(DockSurface other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Id = other.Id;
        Kind = other.Kind;
        Root = other.Root;
        Bounds = other.Bounds;
        Screen = other.Screen;
        Scale = other.Scale;
        Maximized = other.Maximized;
    }
}

/// Where a panel was: its stack and its place among its tabs, and the panels about it then (to
/// find a place near them when the stack is gone).
public sealed class DockPlace
{
    public DockSurfaceId Surface { get; set; } = Docking.NoDock;

    public DockNodeId Stack { get; set; } = Docking.NoDock;

    public uint Index { get; set; }

    public List<string> Neighbours { get; } = [];

    public void Set(DockPlace other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Surface = other.Surface;
        Stack = other.Stack;
        Index = other.Index;
        Neighbours.Clear();
        Neighbours.AddRange(other.Neighbours);
    }
}

public sealed class DockHidden
{
    public string Panel { get; set; } = string.Empty;

    public DockPlace Last { get; } = new DockPlace();

    public void Set(DockHidden other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Panel = other.Panel;
        Last.Set(other.Last);
    }
}

/// A registered panel's place when a restored layout does not name it: a tab of the central stack,
/// or a stack of its own along the main surface's `Side` with `Share` of it.
public readonly struct DockDefault : IEquatable<DockDefault>
{
    public DockDefault(string panel, bool central, DockSide side, float share)
    {
        Panel = panel;
        Central = central;
        Side = side;
        Share = share;
    }

    public string Panel { get; }

    public bool Central { get; }

    public DockSide Side { get; }

    public float Share { get; }

    public static bool operator ==(DockDefault left, DockDefault right) => left.Equals(right);

    public static bool operator !=(DockDefault left, DockDefault right) => !left.Equals(right);

    public bool Equals(DockDefault other) =>
        (Panel == other.Panel) && (Central == other.Central) && (Side == other.Side)
            && (Share.Equals(other.Share));

    public override bool Equals(object? obj) => (obj is DockDefault other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Panel, Central, Side, Share);
}

/// What an operation did: nothing refused, or its reason.
public readonly struct DockOutcome : IEquatable<DockOutcome>
{
    private DockOutcome(string refused)
    {
        Refused = refused;
    }

    public string Refused { get; }

    public bool Ok => string.IsNullOrEmpty(Refused);

    public static DockOutcome Fine => default;

    public static DockOutcome Refuse(string why) => new DockOutcome(why);

    public static bool operator ==(DockOutcome left, DockOutcome right) => left.Equals(right);

    public static bool operator !=(DockOutcome left, DockOutcome right) => !left.Equals(right);

    public bool Equals(DockOutcome other) =>
        string.Equals(Refused, other.Refused, StringComparison.Ordinal);

    public override bool Equals(object? obj) => (obj is DockOutcome other) && Equals(other);

    public override int GetHashCode() => (Refused ?? string.Empty).GetHashCode(
        StringComparison.Ordinal);
}

public sealed partial class DockLayout
{
    internal readonly List<DockNode> NodeList = [];
    internal readonly List<DockSurface> SurfaceList = [];
    internal readonly List<DockHidden> HiddenList = [];

    internal DockNodeId NextNode = 1;
    internal DockSurfaceId NextSurface = 1;

    /// A main surface holding its central stack, empty.
    public DockLayout()
    {
        DockNode central = MakeNode(DockNodeKind.Stack);
        central.Flags = Docking.DockStackCentral;
        SurfaceList.Add(new DockSurface
        {
            Id = NextSurface++,
            Kind = DockSurfaceKind.Main,
            Root = central.Id,
        });
    }

    public IReadOnlyList<DockSurface> Surfaces => SurfaceList;

    public IReadOnlyList<DockNode> Nodes => NodeList;

    public IReadOnlyList<DockHidden> Hidden => HiddenList;

    public DockSurfaceId MainSurface =>
        (SurfaceList.Count == 0) ? Docking.NoDock : SurfaceList[0].Id;

    public DockNodeId CentralStack
    {
        get
        {
            foreach (DockNode node in NodeList)
            {
                if (node.IsStack && node.Has(Docking.DockStackCentral))
                {
                    return node.Id;
                }
            }

            return Docking.NoDock;
        }
    }

    /// This layout made a copy of `other` (a drop's preview runs on one).
    public void Set(DockLayout other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        NodeList.Clear();
        foreach (DockNode node in other.NodeList)
        {
            DockNode copy = new DockNode();
            copy.Set(node);
            NodeList.Add(copy);
        }

        SurfaceList.Clear();
        foreach (DockSurface surface in other.SurfaceList)
        {
            DockSurface copy = new DockSurface();
            copy.Set(surface);
            SurfaceList.Add(copy);
        }

        HiddenList.Clear();
        foreach (DockHidden hidden in other.HiddenList)
        {
            DockHidden copy = new DockHidden();
            copy.Set(hidden);
            HiddenList.Add(copy);
        }

        NextNode = other.NextNode;
        NextSurface = other.NextSurface;
    }

    public DockSurface? FindSurface(DockSurfaceId id)
    {
        foreach (DockSurface surface in SurfaceList)
        {
            if (surface.Id == id)
            {
                return surface;
            }
        }

        return null;
    }

    public DockNode? FindNode(DockNodeId id)
    {
        foreach (DockNode node in NodeList)
        {
            if (node.Id == id)
            {
                return node;
            }
        }

        return null;
    }

    /// The stack a panel is docked in; NoDock when it is not.
    public DockNodeId StackOf(ReadOnlySpan<char> panel)
    {
        foreach (DockNode node in NodeList)
        {
            if (!node.IsStack)
            {
                continue;
            }

            foreach (string p in node.Panels)
            {
                if (panel.Equals(p, StringComparison.Ordinal))
                {
                    return node.Id;
                }
            }
        }

        return Docking.NoDock;
    }

    public DockHidden? FindHidden(ReadOnlySpan<char> panel)
    {
        foreach (DockHidden hidden in HiddenList)
        {
            if (panel.Equals(hidden.Panel, StringComparison.Ordinal))
            {
                return hidden;
            }
        }

        return null;
    }

    /// The surface a node is in (through its parents to a root).
    public DockSurfaceId SurfaceOf(DockNodeId id)
    {
        DockNode? node = FindNode(id);
        while ((node != null) && (node.Parent != Docking.NoDock))
        {
            node = FindNode(node.Parent);
        }

        if (node != null)
        {
            foreach (DockSurface surface in SurfaceList)
            {
                if (surface.Root == node.Id)
                {
                    return surface.Id;
                }
            }
        }

        return Docking.NoDock;
    }

    /// Whether it holds together: every node in one place in one surface's tree, splits of two or
    /// more children whose shares sum to one and none of its own axis inside it, no empty stack
    /// but the central one, which is in the main surface, a panel in one stack at most and never
    /// also hidden, a floating surface never empty.
    public bool CheckInvariants() => Broken().Length == 0;

    /// CheckInvariants, with what does not hold together, for a test.
    public bool CheckInvariants(out string why)
    {
        why = Broken();
        return why.Length == 0;
    }
}
