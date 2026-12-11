using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// The geometric picker: directional focus navigation that needs no authoring, so most screens get
// sensible arrow-key movement for free.
//
// A CANDIDATE MUST LIE BEYOND THE FOCUSED WIDGET IN THE DIRECTION PRESSED, and "beyond" is two
// tests rather than one: its centre past ours, AND its near edge at or past our leading edge give
// or take a quarter of the smaller one's size. The slack is there for neighbours that touch or
// overlap a little. The Beef records the bug that made the second test necessary, and it is worth
// keeping: a wide field in the row above is not to the right of a button under it, even though its
// centre is, and without this, Back then Right took the settings text field.
//
// OVERLAP ON THE CROSS AXIS IS A TIER OF ITS OWN. Every candidate overlapping the focused widget
// across the move scores below NoOverlapTier and every other scores at or above it, so a row's
// neighbour always beats a widget that is diagonally nearer. Inside a tier it is the nearest along
// the axis, then the nearest across it.
//
// SCOPES BOUND THE SEARCH and the walk outward is what gives them meaning: the search starts in
// the focused widget's scope and, finding nothing, asks that scope what happens at its edge. Pass
// moves out to the scope around it, Wrap measures again from just past the scope's opposite edge,
// and Contain stops, which is what a dialog wants.
//
// CROSSING INTO A SCOPE LANDS ON ITS ENTRY rather than on the picked widget: what was last focused
// there, else its default focus, else the pick. The loop finds the OUTERMOST scope being crossed
// into, since entering a dialog that holds a toolbar should land by the dialog's rules.

/// One candidate a directional move weighed.
public partial class NavCandidate
{
    /// In the GUI's world space.
    public Rect Bounds { get; set; }

    public string Name { get; set; } = string.Empty;

    /// Lower is better; at NoOverlapTier and over, one not overlapping the focused widget across
    /// the move.
    public float Score { get; set; } = -1.0f;

    public NavVerdict Verdict { get; set; } = NavVerdict.Behind;

    public void Set(NavCandidate other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Bounds = other.Bounds;
        Name = other.Name;
        Score = other.Score;
        Verdict = other.Verdict;
    }
}

/// What the last directional move weighed.
public partial class NavTrace
{
    /// Every overlapping candidate's score is below it; every other's is at or above it.
    public const float NoOverlapTier = 1.0e6f;

    public NavDirection Direction { get; set; } = NavDirection.Down;

    public Rect From { get; set; }

    public List<NavCandidate> Candidates { get; } = [];

    /// A nav-up, or one of its kin, said where it went.
    public bool Overridden { get; set; }

    /// It measured again from the scope's other side.
    public bool Wrapped { get; set; }

    /// A move happened since the GUI began.
    public bool Any { get; set; }

    /// Back to a trace of no move.
    public void Reset()
    {
        Direction = NavDirection.Down;
        From = default;
        Candidates.Clear();
        Overridden = false;
        Wrapped = false;
        Any = false;
    }

    public void Set(NavTrace other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Direction = other.Direction;
        From = other.From;
        Candidates.Clear();
        foreach (NavCandidate c in other.Candidates)
        {
            NavCandidate copy = new NavCandidate();
            copy.Set(c);
            Candidates.Add(copy);
        }

        Overridden = other.Overridden;
        Wrapped = other.Wrapped;
        Any = other.Any;
    }
}

public static partial class Navigation
{
    /// The best focusable widget from `from` in `direction` among the navigable widgets under
    /// `within`, or null. `trace`, when given, gets every candidate weighed.
    public static Node? PickInDirection(Node within, Node? from, Rect fromBounds,
        NavDirection direction, NavTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(within);

        List<Node> candidates = [];
        NavigationDetail.CollectNavigable(within, candidates);

        // The last search is the one that decided.
        trace?.Candidates.Clear();

        Node? best = null;
        float bestScore = 0.0f;
        int bestEntry = 0;
        foreach (Node candidate in candidates)
        {
            if ((candidate == from)
                || ((from != null) && NavigationDetail.IsInside(from, candidate)))
            {
                // Not itself, nor what holds it, such as a focusable scroller around it.
                continue;
            }

            Rect bounds = candidate.ScreenBounds;
            bool clipped = NavigationDetail.IsClippedAway(candidate, bounds);
            float score = clipped
                ? -1.0f
                : NavigationDetail.Score(fromBounds, bounds, direction);

            if (trace != null)
            {
                StringBuilder name = new StringBuilder();
                candidate.DebugName(name);
                trace.Candidates.Add(new NavCandidate
                {
                    Bounds = bounds,
                    Name = name.ToString(),
                    Score = score,
                    Verdict = clipped
                        ? NavVerdict.Clipped
                        : ((score < 0.0f) ? NavVerdict.Behind : NavVerdict.Beaten),
                });
            }

            if (score < 0.0f)
            {
                continue;
            }

            if ((best == null) || (score < bestScore))
            {
                best = candidate;
                bestScore = score;
                bestEntry = (trace != null) ? trace.Candidates.Count - 1 : 0;
            }
        }

        if ((trace != null) && (best != null))
        {
            trace.Candidates[bestEntry].Verdict = NavVerdict.Chosen;
        }

        return best;
    }

    /// What `focused`'s override `which` says: `stop` set for none, the widget for an id found
    /// navigable under `root`, else null for auto, empty, or an id that is not there.
    public static Node? FollowOverride(Node root, Node focused, Node.NavOverride which,
        out bool stop)
    {
        ArgumentNullException.ThrowIfNull(focused);

        stop = false;
        string target = focused.GetNavOverride(which);
        if ((target.Length == 0) || (target == "auto"))
        {
            return null;
        }

        if (target == "none")
        {
            stop = true;
            return null;
        }

        Node? found = NavigationDetail.FindWidgetById(root, target);
        return ((found != null) && NavigationDetail.IsNavigable(found)) ? found : null;
    }

    /// The widget directional navigation moves focus to from `focused`, under `root` being the
    /// GUI or a modal, or null to stay. With nothing focused, the root's entry.
    public static Node? NavigateFrom(Node root, Node? focused, NavDirection direction,
        NavTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (trace != null)
        {
            trace.Reset();
            trace.Direction = direction;
            trace.Any = true;
            if (focused != null)
            {
                trace.From = focused.ScreenBounds;
            }
        }

        // Nothing focused, focus outside `root`, or on something that does not take focus: the
        // entry.
        if ((focused == null) || !NavigationDetail.IsInside(focused, root)
            || !NavigationDetail.IsNavigable(focused))
        {
            List<Node> all = [];
            NavigationDetail.CollectNavigable(root, all);
            return EntryInto(root, (all.Count == 0) ? null : all[0]);
        }

        // An override where the geometry is wrong comes first.
        Node.NavOverride which = direction switch
        {
            NavDirection.Up => Node.NavOverride.Up,
            NavDirection.Down => Node.NavOverride.Down,
            NavDirection.Left => Node.NavOverride.Left,
            _ => Node.NavOverride.Right,
        };

        Node? overridden = FollowOverride(root, focused, which, out bool stop);
        if (overridden != null)
        {
            if (trace != null)
            {
                trace.Overridden = true;
            }

            return overridden;
        }

        if (stop)
        {
            return null;
        }

        Rect from = focused.ScreenBounds;

        // Search the focused widget's scope, then outward while a scope passes its edge on.
        Node? current = NavigationDetail.ScopeOf(focused);
        while (true)
        {
            Node within = ((current != null) && NavigationDetail.IsInside(current, root))
                ? current
                : root;
            Node? picked = PickInDirection(within, focused, from, direction, trace);
            if (picked != null)
            {
                // Crossing into a scope, meaning one holding the pick but not the focused
                // widget: its entry. The outermost such scope wins.
                Node? entered = null;
                for (Node? s = NavigationDetail.ScopeOf(picked); (s != null) && (s != within);
                    s = NavigationDetail.ScopeOf(s))
                {
                    if (!NavigationDetail.IsInside(focused, s))
                    {
                        entered = s;
                    }
                }

                return (entered != null) ? EntryInto(entered, picked) : picked;
            }

            if (within.NavScope == NavScope.Wrap)
            {
                // From just past the scope's opposite edge, along the same line.
                Rect edge = within.ScreenBounds;
                Rect outside = from;
                switch (direction)
                {
                    case NavDirection.Down:
                        outside.Y = edge.Y - from.Height - 1.0f;
                        break;
                    case NavDirection.Up:
                        outside.Y = edge.Y + edge.Height + 1.0f;
                        break;
                    case NavDirection.Right:
                        outside.X = edge.X - from.Width - 1.0f;
                        break;
                    case NavDirection.Left:
                        outside.X = edge.X + edge.Width + 1.0f;
                        break;
                    default:
                        break;
                }

                if (trace != null)
                {
                    trace.Wrapped = true;
                }

                return PickInDirection(within, null, outside, direction, trace);
            }

            if ((within.NavScope == NavScope.Contain) || (within == root))
            {
                // A dialog's edge, or the GUI's.
                return null;
            }

            // Pass: on to the scope around this one.
            current = NavigationDetail.ScopeOf(current);
        }
    }
}

internal static partial class NavigationDetail
{
    /// Whether a clipping ancestor hides `node`. A scroller's clip does not count, since it
    /// scrolls a focused widget into view.
    public static bool IsClippedAway(Node node, Rect bounds)
    {
        for (Node? n = node.Parent; n != null; n = n.Parent)
        {
            if (n.ClipsChildren && !n.ScrollsDescendantsIntoView
                && ((n.Parent == null) || !n.Parent.ScrollsDescendantsIntoView))
            {
                Rect clip = n.ScreenBounds;
                if ((bounds.X + bounds.Width <= clip.X) || (bounds.X >= clip.X + clip.Width)
                    || (bounds.Y + bounds.Height <= clip.Y)
                    || (bounds.Y >= clip.Y + clip.Height))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// The score of moving from `from` to `to` in `direction`: lower is better, and negative when
    /// `to` is not beyond `from` that way. See the file comment on the tiers and the slack.
    public static float Score(Rect from, Rect to, NavDirection direction)
    {
        bool vertical = (direction == NavDirection.Up) || (direction == NavDirection.Down);
        float fromNear = direction switch
        {
            NavDirection.Down => from.Y + from.Height,
            NavDirection.Up => from.Y,
            NavDirection.Right => from.X + from.Width,
            _ => from.X,
        };
        float toNear = direction switch
        {
            NavDirection.Down => to.Y,
            NavDirection.Up => to.Y + to.Height,
            NavDirection.Right => to.X,
            _ => to.X + to.Width,
        };

        float toCenter = vertical ? to.Y + (to.Height * 0.5f) : to.X + (to.Width * 0.5f);
        float fromCenter = vertical
            ? from.Y + (from.Height * 0.5f)
            : from.X + (from.Width * 0.5f);
        bool forward = (direction == NavDirection.Down) || (direction == NavDirection.Right);

        if (forward ? (toCenter <= fromCenter) : (toCenter >= fromCenter))
        {
            return -1.0f;
        }

        float slack = 0.25f * Diligent.Core.Math.Min(
            vertical ? from.Height : from.Width,
            vertical ? to.Height : to.Width);
        if (forward ? (toNear < fromNear - slack) : (toNear > fromNear + slack))
        {
            return -1.0f;
        }

        float along = Diligent.Core.Math.Max(0.0f, forward ? toNear - fromNear : fromNear - toNear);
        float crossFromLo = vertical ? from.X : from.Y;
        float crossFromHi = vertical ? from.X + from.Width : from.Y + from.Height;
        float crossToLo = vertical ? to.X : to.Y;
        float crossToHi = vertical ? to.X + to.Width : to.Y + to.Height;
        float overlap = Diligent.Core.Math.Min(crossFromHi, crossToHi) - Diligent.Core.Math.Max(crossFromLo, crossToLo);
        float crossCenterGap = Diligent.Core.Math.Abs(((crossFromLo + crossFromHi) * 0.5f)
            - ((crossToLo + crossToHi) * 0.5f));

        if (overlap > 0.0f)
        {
            return along + (crossCenterGap * 0.01f);
        }

        // Every overlapping candidate beats every other.
        float crossGap = -overlap;
        return NavTrace.NoOverlapTier + along + (crossGap * 2.0f);
    }
}
