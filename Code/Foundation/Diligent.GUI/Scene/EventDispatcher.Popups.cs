using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The top layer: popups.
//
// A POPUP STAYS IN ITS OWNER'S SUBTREE and is only PROMOTED into the top layer while open. That
// is the central idea and it explains nearly everything else here: it keeps its owner's styles
// and its place in its owner's event route, while being drawn after the whole tree in opening
// order, unclipped, hit tested first, and placed against its anchor every layout pass.
//
// NESTING COMES FROM THE TREE, not from the popup stack. Opening an auto popup closes the open
// ones that do not HOLD its owner, so a submenu opened from a menu item leaves its parent menu
// open because that menu holds the item; and closing one closes those it holds. Nothing has to
// declare a parent-child relation between popups.
//
// THE STYLE PASS RUNS OVER A POPUP BEFORE IT IS MEASURED, which is what IStylePass is for. A
// popup whose markup was built this frame has been styled by nothing, so it would measure at the
// markup's own sizes with no font, be placed on that, and then be measured again when the frame's
// pass arrives, visibly opening small in a corner and resizing. Joining the tree leaves it style
// dirty either way, so this is that pass's work run early, and the pass then finds it clean.
//
// A CLOSED POPUP LEAVES THE TREE, since its owner keeps it, unless ReturnHome puts it back where
// it stood. Its home is a weak reference for a reason given on the field: it may be this root.
//
// ONE THAT PLAYS AN EXIT GOES ON THE LEAVING LIST: out of the popup stack at once, so input,
// focus and OnClosed all move on, but still drawn over the tree and taking no input until the
// sheet has finished with it.

public partial class EventDispatcher
{
    public int PopupCount => m_popups.Count;

    public Node? TopPopup => (m_popups.Count == 0) ? null : m_popups[^1].Popup;

    public bool HasTopAutoPopup => TopAutoPopup() >= 0;

    /// Where focus, Tab and the arrows stay: the topmost popup taking focus, else the root.
    public Node FocusScopeRoot
    {
        get
        {
            for (int i = m_popups.Count - 1; i >= 0; i--)
            {
                PopupOptions o = m_popups[i].Options;
                if ((o.TakesFocus || o.Modal) && (o.Kind != PopupKind.Hint))
                {
                    return m_popups[i].Popup!;
                }
            }

            return m_root;
        }
    }

    /// Opens `popup` as a child of `owner`, attaching it there if it is not already.
    public void OpenPopup(Node owner, Node popup, PopupOptions options)
    {
        System.ArgumentNullException.ThrowIfNull(owner);
        System.ArgumentNullException.ThrowIfNull(popup);
        System.ArgumentNullException.ThrowIfNull(options);

        // A popup above its owner, or the owner itself, would take the owner into itself.
        if ((FindPopup(popup) >= 0) || popup.IsAncestorOrSelf(owner))
        {
            return;
        }

        TakeBackFromLeaving(popup);

        if (options.Kind != PopupKind.Manual)
        {
            CloseOthersFor(owner, options.Kind);
        }

        PopupEntry entry = new PopupEntry();
        if (options.ReturnHome && (popup.Parent != null))
        {
            entry.Home = popup.Parent.TakeElementRef();
            entry.HomeIndex = popup.Parent.GetChildIndex(popup);
        }

        if (popup.Parent != owner)
        {
            popup.RemoveFromParent();
            owner.AddChild(popup);
        }

        entry.Popup = popup;
        entry.Size = popup.Size;

        bool focusing = (options.TakesFocus || options.Modal) && (options.Kind != PopupKind.Hint);
        if (focusing)
        {
            // The focus it takes, and the nodes holding it: given back on close to the first
            // that is still there.
            for (Node? n = m_focusNode; n != null; n = n.Parent)
            {
                entry.SavedFocus.Add(n.TakeElementRef());
            }

            entry.ScopeBefore = popup.NavScope;
            if (popup.NavScope == NavScope.None)
            {
                popup.NavScope = NavScope.Contain;
            }
        }

        entry.Options = options;
        popup.InTopLayer = true;
        popup.RouteStop = options.Modal;
        m_popups.Add(entry);

        // Styled before PlacePopups measures it. See the file comment.
        m_stylePass?.StyleSubtree(popup);

        PlacePopups();

        // The sheet's entrance plays, each time it opens.
        popup.Enter();

        if (focusing)
        {
            List<Node> stops = [];
            CollectTabStops(popup, stops);
            FocusNode = (stops.Count != 0) ? stops[0] : (popup.TabFocusable ? popup : null);
        }

        // Told after focus moved in, so a listener may move it on, as a dialog's default button
        // does.
        popup.RouteEvent(new ToggleEvent(popup, true, PopupCloseReason.Code));
    }

    /// Closes `popup` and the popups it holds. False when it is not open.
    public bool ClosePopup(Node popup, PopupCloseReason reason = PopupCloseReason.Code)
    {
        int index = FindPopup(popup);
        if (index < 0)
        {
            return false;
        }

        ClosePopupAt(index, reason);
        return true;
    }

    public void CloseAllPopups(PopupCloseReason reason = PopupCloseReason.Code)
    {
        while (m_popups.Count != 0)
        {
            ClosePopupAt(0, reason);
        }
    }

    /// Input went to another root of the GUI, meaning another window: its auto popups and hints
    /// close, as a press outside them would close them. What is below a dialog stays.
    public void CloseLightPopups(PopupCloseReason reason = PopupCloseReason.OutsidePress)
    {
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if (i >= m_popups.Count)
            {
                continue;
            }

            if (m_popups[i].Options.Kind == PopupKind.Manual)
            {
                break;
            }

            ClosePopupAt(i, reason);
        }
    }

    public bool IsPopupOpen(Node popup) => FindPopup(popup) >= 0;

    /// Closes the topmost auto popup, not past a dialog, since a manual popup answers for itself.
    /// False when none is open there. The back command's first answer.
    public bool CloseTopAutoPopup(PopupCloseReason reason)
    {
        int top = TopAutoPopup();
        if (top < 0)
        {
            return false;
        }

        ClosePopupAt(top, reason);
        return true;
    }

    /// The open popups, bottom first.
    public Node? PopupAt(int index) =>
        ((index >= 0) && (index < m_popups.Count)) ? m_popups[index].Popup : null;

    public PopupOptions? PopupOptionsAt(int index) =>
        ((index >= 0) && (index < m_popups.Count)) ? m_popups[index].Options : null;

    /// Places every anchored popup against its anchor within the root: on its side, flipped,
    /// shrunk and clamped, with a centred one in the root's middle. Run every layout pass and
    /// before drawing, so a popup follows its anchor.
    public void PlacePopups()
    {
        Rect bounds = new Rect(0.0f, 0.0f, m_root.Size.X, m_root.Size.Y);
        for (int i = 0; i < m_popups.Count; i++)
        {
            PopupEntry e = m_popups[i];
            Node popup = e.Popup!;
            Rect anchor;
            PopupPlacement placement = e.Options.Placement;

            if (e.Options.Centered)
            {
                // Below a line across the root as far down as half the room it leaves, centred
                // along it: in the middle both ways.
                if (e.Options.FitContent)
                {
                    e.Size = popup.Measure(new LayoutConstraints());
                }

                anchor = new Rect(0.0f, Math.Max(0.0f, (bounds.Height - e.Size.Y) * 0.5f),
                    bounds.Width, 0.0f);
                placement.Side = PopupSide.Below;
                placement.Align = PopupAlign.Center;
                placement.Gap = 0.0f;
                placement.Shift = 0.0f;
            }
            else if (e.Options.Anchor != null)
            {
                Node a = e.Options.Anchor;
                Float2 p0 = a.ConvertToRootSpace(new Float2(0.0f, 0.0f));
                Float2 p1 = a.ConvertToRootSpace(a.Size);
                anchor = new Rect(Math.Min(p0.X, p1.X), Math.Min(p0.Y, p1.Y),
                    Math.Abs(p1.X - p0.X), Math.Abs(p1.Y - p0.Y));
            }
            else if (e.Options.HasAnchorRect)
            {
                anchor = e.Options.AnchorRect;
            }
            else
            {
                continue;
            }

            if (e.Options.FitContent && !e.Options.Centered)
            {
                e.Size = popup.Measure(new LayoutConstraints());
            }

            // Its sides and alignment in the anchor's direction, else its own, which is its
            // owner's.
            bool rightToLeft = ((e.Options.Anchor != null) && !e.Options.Centered)
                ? e.Options.Anchor.IsRightToLeft
                : popup.IsRightToLeft;

            if (placement.AlignContent)
            {
                // By its content's edge, its padding and border as styled NOW rather than when
                // it opened.
                Thickness chrome = popup.Chrome;
                bool along = (placement.Side == PopupSide.Below)
                    || (placement.Side == PopupSide.Above);
                placement.Shift -= along
                    ? (rightToLeft ? chrome.Right : chrome.Left)
                    : chrome.Top;
            }

            PlacedPopup placed = PopupPlacing.PlacePopup(anchor, e.Size, bounds, placement,
                rightToLeft);

            // On the device grid, as its arrange puts it, so the two agree: its near edge down
            // and its far edge up, so the grid never makes it smaller than it measured. A menu a
            // fraction short of its rows would scroll.
            float scale = Math.Max(popup.PixelScale, 0.01f);
            placed.Size = new Float2(
                EventDispatcherDetail.SnapFar(placed.Position.X + placed.Size.X, scale)
                    - EventDispatcherDetail.SnapNear(placed.Position.X, scale),
                EventDispatcherDetail.SnapFar(placed.Position.Y + placed.Size.Y, scale)
                    - EventDispatcherDetail.SnapNear(placed.Position.Y, scale));
            placed.Position = new Float2(
                EventDispatcherDetail.SnapNear(placed.Position.X, scale),
                EventDispatcherDetail.SnapNear(placed.Position.Y, scale));

            if (e.Options.FitContent)
            {
                // Sized by what it holds: arranged, so its style is left auto and the next
                // measure follows its content, as for a tooltip whose font arrives after it
                // opened.
                popup.Arrange(new Rect(placed.Position.X, placed.Position.Y,
                    placed.Size.X, placed.Size.Y));
                continue;
            }

            // The layer's, not code's: no pins.
            using (new Node.StyleWriteScope(popup))
            {
                if ((placed.Position.X != popup.Position.X)
                    || (placed.Position.Y != popup.Position.Y))
                {
                    popup.Position = placed.Position;
                }

                if ((placed.Size.X != popup.Size.X) || (placed.Size.Y != popup.Size.Y))
                {
                    popup.Size = placed.Size;
                }
            }
        }
    }

    /// A popup's size changed from code while it is open, as a list that grew: placed from it
    /// again.
    public void SetPopupSize(Node popup, Float2 size)
    {
        int index = FindPopup(popup);
        if (index < 0)
        {
            popup.Size = size;
            return;
        }

        m_popups[index].Size = size;
        popup.Size = size;
        PlacePopups();
    }

    /// The rectangle in root space an open popup is placed against moved, as a code editor's
    /// caret does when scrolled or typed on: placed against it from now on. False when it is not
    /// open.
    public bool SetPopupAnchorRect(Node popup, Rect anchor)
    {
        int index = FindPopup(popup);
        if (index < 0)
        {
            return false;
        }

        PopupOptions options = m_popups[index].Options;
        options.Anchor = null;
        options.AnchorRect = anchor;
        options.HasAnchorRect = true;
        PlacePopups();
        return true;
    }

    /// Draws the top layer, which the root's draw does after its tree: each popup in opening
    /// order, a modal one over its backdrop.
    public void DrawPopups(DrawContext ctx)
    {
        PlacePopups();

        // Those playing their exit first, under the open ones: a dialog fading out, with a menu
        // opened since over it.
        foreach (LeavingPopup leaving in m_leaving)
        {
            Node popup = leaving.Popup!;
            if (popup.Parent == null)
            {
                continue;
            }

            if (leaving.Modal)
            {
                popup.DrawBackdrop(ctx, new Rect(0.0f, 0.0f, m_root.Size.X, m_root.Size.Y));
            }

            popup.Draw(ctx);
        }

        for (int i = 0; i < m_popups.Count; i++)
        {
            Node popup = m_popups[i].Popup!;
            if (m_popups[i].Options.Modal)
            {
                popup.DrawBackdrop(ctx, new Rect(0.0f, 0.0f, m_root.Size.X, m_root.Size.Y));
            }

            popup.Draw(ctx);
        }
    }

    /// Whether `node` takes input now: everything while no modal popup is open, else what is in
    /// the topmost modal one or above it.
    public bool IsInputLive(Node node) => IsLive(node);

    /// Opened again while its exit plays: whole again, its exit and its going forgotten.
    private void TakeBackFromLeaving(Node popup)
    {
        for (int i = m_leaving.Count - 1; i >= 0; i--)
        {
            LeavingPopup leaving = m_leaving[i];
            if (leaving.Popup != popup)
            {
                continue;
            }

            popup.InTopLayer = false;

            // Ends its leaving.
            popup.RemoveFromParent();

            Node? home = leaving.Home.Resolve();
            home?.AddChildAt(popup, Math.Min(leaving.HomeIndex, home.ChildCount));
            m_leaving.RemoveAt(i);
        }
    }

    /// An auto popup closes the popups that do not hold its owner; a hint closes the other hints.
    private void CloseOthersFor(Node owner, PopupKind kind)
    {
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if (i >= m_popups.Count)
            {
                // Closed with one above it.
                continue;
            }

            PopupEntry e = m_popups[i];
            if (e.Options.Modal || (e.Options.Kind == PopupKind.Manual))
            {
                // What is below a dialog stays as it is.
                break;
            }

            bool closes = (kind == PopupKind.Hint)
                ? (e.Options.Kind == PopupKind.Hint)
                : !NavigationDetail.IsInside(owner, e.Popup!);
            if (closes)
            {
                ClosePopupAt(i, PopupCloseReason.Replaced);
            }
        }
    }

    private int FindPopup(Node popup)
    {
        for (int i = 0; i < m_popups.Count; i++)
        {
            if (m_popups[i].Popup == popup)
            {
                return i;
            }
        }

        return -1;
    }

    /// The topmost auto popup's index, a hint skipped and none past a manual one, or -1.
    private int TopAutoPopup()
    {
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if (m_popups[i].Options.Kind == PopupKind.Hint)
            {
                continue;
            }

            return (m_popups[i].Options.Kind == PopupKind.Auto) ? i : -1;
        }

        return -1;
    }

    private void ClosePopupAt(int index, PopupCloseReason reason)
    {
        Node closing = m_popups[index].Popup!;
        for (int i = m_popups.Count - 1; i >= index + 1; i--)
        {
            if ((i < m_popups.Count) && NavigationDetail.IsInside(m_popups[i].Popup, closing))
            {
                ClosePopupAt(i, reason);
            }
        }

        int at = FindPopup(closing);
        if (at < 0)
        {
            // Closed meanwhile, by a handler.
            return;
        }

        Node popup = m_popups[at].Popup!;
        popup.RouteEvent(new ToggleEvent(popup, false, reason));

        int still = FindPopup(popup);
        if (still < 0)
        {
            return;
        }

        PopupEntry entry = m_popups[still];
        m_popups.RemoveAt(still);

        bool focusInside = (m_focusNode == null)
            || NavigationDetail.IsInside(m_focusNode, popup);

        // One that plays an exit stays drawn on top, taking no input, until it has played it.
        bool leaves = entry.Options.LeavesOnClose && (popup.Parent != null)
            && popup.RootNode.HasStylePass;
        Demote(popup, entry);

        if (leaves)
        {
            // Drawn over the tree while it leaves.
            popup.InTopLayer = true;
            m_leaving.Add(new LeavingPopup
            {
                Popup = popup,
                Home = entry.Home,
                HomeIndex = entry.HomeIndex,
                Modal = entry.Options.Modal,

                // The callback moves to it.
                OnGone = entry.Options.OnGone,
            });
            entry.Options.OnGone = null;
            popup.Leave();
        }
        else
        {
            // A closed popup leaves the tree; its owner keeps it.
            popup.RemoveFromParent();

            // Or it goes back where it stood, while that is still there.
            Node? home = entry.Home.Resolve();
            home?.AddChildAt(popup, Math.Min(entry.HomeIndex, home.ChildCount));
        }

        if (focusInside && (entry.SavedFocus.Count != 0))
        {
            RestoreFocus(entry, null);
        }

        entry.Options.OnClosed?.Invoke(reason);
        if (!leaves)
        {
            entry.Options.OnGone?.Invoke();
        }
    }

    /// The popups whose exit has ended, meaning they left their parent: out of the top layer,
    /// back home where they came from, told they are gone.
    private void SettleLeavingPopups()
    {
        for (int i = 0; i < m_leaving.Count;)
        {
            Node popup = m_leaving[i].Popup!;
            if ((popup.Parent != null) && popup.IsLeaving)
            {
                i++;
                continue;
            }

            LeavingPopup gone = m_leaving[i];
            m_leaving.RemoveAt(i);
            popup.InTopLayer = false;
            if (popup.Parent == null)
            {
                Node? home = gone.Home.Resolve();
                home?.AddChildAt(popup, Math.Min(gone.HomeIndex, home.ChildCount));
            }

            gone.OnGone?.Invoke();
        }
    }

    /// A popup leaving with a subtree: out of the stack, told, focus given back when it can be.
    private void DropPopupAt(int index, PopupCloseReason reason, Node leaving)
    {
        PopupEntry entry = m_popups[index];
        m_popups.RemoveAt(index);

        bool focusInside = (m_focusNode == null)
            || NavigationDetail.IsInside(m_focusNode, entry.Popup!);
        Demote(entry.Popup!, entry);
        if (focusInside && (entry.SavedFocus.Count != 0))
        {
            RestoreFocus(entry, leaving);
        }

        entry.Options.OnClosed?.Invoke(reason);
    }

    private static void Demote(Node popup, PopupEntry entry)
    {
        popup.InTopLayer = false;
        popup.RouteStop = false;
        if ((entry.SavedFocus.Count != 0) || entry.Options.TakesFocus || entry.Options.Modal)
        {
            popup.NavScope = entry.ScopeBefore;
        }
    }

    /// Focus back to what the popup took it from, else the nearest holder of that still here,
    /// enabled and focusable; none means no focus.
    private void RestoreFocus(PopupEntry entry, Node? leaving)
    {
        foreach (Node.ElementRef saved in entry.SavedFocus)
        {
            Node? n = saved.Resolve();
            if ((n == null) || (n.RootNode != m_root)
                || ((leaving != null) && NavigationDetail.IsInside(n, leaving)))
            {
                continue;
            }

            if (n.TabFocusable && n.IsTreeEnabled && n.IsTreeVisible && IsLive(n))
            {
                FocusNode = n;
                return;
            }
        }

        FocusNode = null;
    }

    /// The outermost focus group holding `node` below `within`, or null when none.
    private static Node? OutermostFocusGroup(Node? node, Node within)
    {
        Node? group = null;
        for (Node? n = node?.Parent; (n != null) && (n != within); n = n.Parent)
        {
            if (n.FocusGroup)
            {
                group = n;
            }
        }

        return group;
    }

    /// What Tab steps through now, in order, added to `outStops`: the tab-focusable widgets
    /// shown and enabled, inside a modal while one is open, or inside the dialog focus is in.
    /// The debug overlay numbers them.
    ///
    /// A FOCUS GROUP IS ONE STOP, standing where its first member stood: the member focused now,
    /// else the group's entry. The later members are then removed, which is why the inner loop
    /// runs BACKWARDS: removing from the end leaves the indices ahead of it untouched.
    ///
    /// A NEGATIVE TAB INDEX IS SKIPPED ENTIRELY, and the compaction happens before the sort so
    /// the sort never sees one. Positive indices come first, lowest first, with ties and the
    /// zeros left in tree order by the insertion sort.
    public void TabStops(List<Node> outStops)
    {
        System.ArgumentNullException.ThrowIfNull(outStops);

        List<Node> stops = outStops;
        Node within = FocusScopeRoot;
        Node? contain = (m_focusNode != null)
            ? Navigation.ContainingScopeOf(m_focusNode)
            : null;
        if ((contain != null) && NavigationDetail.IsInside(contain, within))
        {
            within = contain;
        }

        CollectTabStops(within, stops);

        // A focus group is one stop. See the method comment on the backwards removal.
        for (int i = 0; i < stops.Count; i++)
        {
            Node? group = OutermostFocusGroup(stops[i], within);
            if (group == null)
            {
                continue;
            }

            Node? stop = ((m_focusNode != null) && NavigationDetail.IsInside(m_focusNode, group)
                && m_focusNode.TabFocusable)
                ? m_focusNode
                : Navigation.EntryInto(group, stops[i]);
            if (stop != null)
            {
                stops[i] = stop;
            }

            for (int j = stops.Count - 1; j >= i + 1; j--)
            {
                if (OutermostFocusGroup(stops[j], within) == group)
                {
                    stops.RemoveAt(j);
                }
            }
        }

        // A negative tab index is skipped. See the method comment.
        int kept = 0;
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].TabIndex >= 0)
            {
                stops[kept++] = stops[i];
            }
        }

        if (kept < stops.Count)
        {
            stops.RemoveRange(kept, stops.Count - kept);
        }

        // An insertion sort: the stops are few, and it keeps tree order for equal indices.
        for (int i = 1; i < stops.Count; i++)
        {
            for (int j = i; (j > 0) && EventDispatcherDetail.TabsBefore(stops[j], stops[j - 1]);
                j--)
            {
                (stops[j - 1], stops[j]) = (stops[j], stops[j - 1]);
            }
        }
    }

    /// Gathers the tab-focusable nodes under `node` in pre-order, skipping hidden subtrees, those
    /// out of the layout, and disabled nodes.
    private static void CollectTabStops(Node? node, List<Node> outStops)
    {
        if ((node == null) || !node.Visible || !node.Displayed)
        {
            return;
        }

        if (node.TabFocusable && node.IsTreeEnabled)
        {
            outStops.Add(node);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            CollectTabStops(node.GetChildAt(i), outStops);
        }
    }
}
