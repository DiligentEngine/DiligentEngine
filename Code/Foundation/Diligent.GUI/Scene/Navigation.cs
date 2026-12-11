using System;
using System.Collections.Generic;

namespace Diligent.GUI;

public enum NavDirection : byte
{
    Up,
    Down,
    Left,
    Right,
}

/// What became of one candidate of a directional move.
public enum NavVerdict : byte
{
    /// The best: focus went there (or into the scope holding it).
    Chosen,
    /// Beyond the focused widget that way, with a worse score.
    Beaten,
    /// Not beyond it that way.
    Behind,
    /// Hidden by a clipping ancestor.
    Clipped,
}

/// One candidate a directional move weighed: where it was (in the GUI's world), its name, its
/// score (lower is better; at 1e6 and over, one not overlapping the focused widget across the
/// move) and what became of it. A class: it owns its name.
public partial class NavCandidate
{
}

/// What the last directional move weighed (the debug overlay draws it, the inspector lists it):
/// from where, which way, every candidate of the last search, and whether an override decided it
/// or the search wrapped round its scope. A class: it owns its candidates.
public partial class NavTrace
{
}

/// Moving focus about a GUI: what Node itself asks for, which is finding a widget by id and
/// working out where focus should land in a container.
///
/// ONLY THE PART NODE CALLS IS HERE. The directional search, its scoring and its trace are the
/// rest of Navigation.bf and land with it; these four are what Node.FindElement and
/// Node.FocusElement need, and they could come early because they read nothing but the tree, the
/// focus flags and a widget's id.
public static partial class Navigation
{
    /// Where focus goes when `node` is focused by a program: itself when it takes focus, else its
    /// entry, meaning the remembered one, the default one, or the first focusable widget under it.
    /// Null when nothing does.
    public static Node? FocusTargetOf(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (NavigationDetail.IsNavigable(node))
        {
            return node;
        }

        List<Node> all = [];
        NavigationDetail.CollectNavigable(node, all);
        return EntryInto(node, (all.Count == 0) ? null : all[0]);
    }

    /// Records `focused` as the remembered focus of every scope holding it, so coming back to
    /// one returns there.
    public static void RememberInScopes(Node focused)
    {
        ArgumentNullException.ThrowIfNull(focused);

        for (Node? s = NavigationDetail.ScopeOf(focused); s != null;
            s = NavigationDetail.ScopeOf(s))
        {
            s.RememberFocus(focused);
        }
    }

    /// The innermost containing scope holding `node`, such as a dialog's, which Tab stays inside,
    /// or null.
    public static Node? ContainingScopeOf(Node node)
    {
        for (Node? s = NavigationDetail.ScopeOf(node); s != null;
            s = NavigationDetail.ScopeOf(s))
        {
            if (s.NavScope == NavScope.Contain)
            {
                return s;
            }
        }

        return null;
    }

    /// Where focus enters `scopeNode`: what was last focused inside it, else its default focus,
    /// else, for a focus group no one has focused in yet, its current member, else `picked`.
    public static Node? EntryInto(Node scopeNode, Node? picked)
    {
        ArgumentNullException.ThrowIfNull(scopeNode);

        Node? remembered = scopeNode.RememberedFocus;
        if ((remembered != null) && NavigationDetail.IsInside(remembered, scopeNode)
            && NavigationDetail.IsNavigable(remembered))
        {
            return remembered;
        }

        if (scopeNode.DefaultFocusId.Length != 0)
        {
            Node? fallback = NavigationDetail.FindWidgetById(scopeNode, scopeNode.DefaultFocusId);
            if ((fallback != null) && NavigationDetail.IsNavigable(fallback))
            {
                return fallback;
            }
        }

        // A focus group no one has focused in yet: its current member, such as a checked radio.
        if (scopeNode.FocusGroup)
        {
            List<Node> members = [];
            NavigationDetail.CollectNavigable(scopeNode, members);
            foreach (Node member in members)
            {
                if (member.IsCurrentInGroup)
                {
                    return member;
                }
            }
        }

        return picked;
    }
}

internal static partial class NavigationDetail
{
    /// Whether focus can land on `node` now: it opts in, and nothing above it disables, hides or
    /// inerts it.
    public static bool IsNavigable(Node node) =>
        node.TabFocusable && node.IsTreeEnabled && node.IsTreeVisible && !node.IsTreeInert;

    /// The nearest scope ABOVE `node`, which is the first ancestor that sets one. A node that
    /// sets a scope itself is not its own scope.
    public static Node? ScopeOf(Node? node)
    {
        for (Node? n = node?.Parent; n != null; n = n.Parent)
        {
            if (n.NavScope != NavScope.None)
            {
                return n;
            }
        }

        return null;
    }

    /// Whether `node` is `ancestor` or somewhere under it.
    public static bool IsInside(Node? node, Node ancestor)
    {
        for (Node? n = node; n != null; n = n.Parent)
        {
            if (n == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// Every widget focus can land on in this subtree, in tree order. A node that is not shown
    /// stops the walk, since nothing under it can be focused either.
    public static void CollectNavigable(Node node, List<Node> outNodes)
    {
        if (!node.Visible || !node.Displayed)
        {
            return;
        }

        if (IsNavigable(node))
        {
            outNodes.Add(node);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            CollectNavigable(node.GetChildAt(i)!, outNodes);
        }
    }

    /// The first widget in this subtree, depth first and `node` itself first, whose id is `id`.
    public static Node? FindWidgetById(Node node, ReadOnlySpan<char> id)
    {
        if ((node is UIWidget widget) && id.Equals(widget.Id, StringComparison.Ordinal))
        {
            return node;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? found = FindWidgetById(node.GetChildAt(i)!, id);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}
