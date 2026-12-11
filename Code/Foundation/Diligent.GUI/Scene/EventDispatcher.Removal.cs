using System.Collections.Generic;

namespace Diligent.GUI;

// What the dispatcher lets go of when a subtree leaves the tree, is made inert, or starts to
// leave. This is the one method Node calls on the way out, and the order inside it matters.
//
// POPUPS GO FIRST, TOPMOST FIRST, because dropping one gives focus back to what it took it from,
// and that must happen before the focus itself is examined. The loop re-checks its index each
// time, since closing a popup can close the ones it holds.
//
// A CAPTURED NODE IS TOLD WHILE IT STILL LIVES. The capture is cleared first and the node told
// second, so a handler that asks about the capture during PointerCaptureLost sees it already
// gone, which is what the web does.
//
// THIS IS NOT ABOUT MEMORY, which is worth saying because it looks like cleanup. Nothing here
// would dangle under a collector; what would happen instead is worse and quieter: the dispatcher
// would keep routing moves to a node no longer in the tree, hold a focus nothing can see, and
// keep a removed row as a drop target. The Beef needed this for both reasons and the port needs
// it for the second.

public partial class EventDispatcher
{
    /// A subtree is leaving the tree, going inert, or starting to play its exit: everything the
    /// dispatcher held inside it lets go.
    public void NotifySubtreeRemoved(Node removed)
    {
        // Popups leaving with the subtree, meaning their owner went: dropped, topmost first,
        // with focus given back to what they took it from when that stays.
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if ((i < m_popups.Count)
                && NavigationDetail.IsInside(m_popups[i].Popup, removed))
            {
                DropPopupAt(i, PopupCloseReason.OwnerRemoved, removed);
            }
        }

        if (NavigationDetail.IsInside(m_tipProvider, removed))
        {
            m_tipProvider = null;
        }

        PrunePath(m_hoverPath, removed, true);
        m_overNode = (m_hoverPath.Count == 0) ? null : m_hoverPath[^1];
        PrunePath(m_pressPath, removed, false);

        if (NavigationDetail.IsInside(m_downNode, removed))
        {
            m_downNode = null;
        }

        if (NavigationDetail.IsInside(m_panScroller, removed))
        {
            // The finger pans nothing now.
            m_panScroller = null;
        }

        if (NavigationDetail.IsInside(m_captureNode, removed))
        {
            Node lost = m_captureNode!;
            m_captureNode = null;

            // Told while it still lives.
            SendCaptureLost(lost);
        }

        if (NavigationDetail.IsInside(m_focusNode, removed))
        {
            FocusNode = null;
        }

        if (NavigationDetail.IsInside(m_pendingFocus, removed))
        {
            m_pendingFocus = null;
        }

        if (NavigationDetail.IsInside(m_dropTarget, removed))
        {
            HoldDropTarget(null);
        }

        if (NavigationDetail.IsInside(m_dragSource, removed))
        {
            // Gone: it is told nothing.
            m_dragSource = null;
            CancelDrag();
        }
    }

    /// Clears the hover or press state from a path at and below the first node inside `removed`,
    /// and cuts the path there.
    ///
    /// THE WHOLE TAIL GOES, not only the nodes inside `removed`: a path is a chain from the root
    /// down, so once one node of it has left, nothing below it is reachable either.
    private static void PrunePath(List<Node> path, Node removed, bool hover)
    {
        for (int i = 0; i < path.Count; i++)
        {
            if (NavigationDetail.IsInside(path[i], removed))
            {
                for (int j = i; j < path.Count; j++)
                {
                    if (hover)
                    {
                        path[j].Hovered = false;
                    }
                    else
                    {
                        path[j].Pressed = false;
                    }
                }

                path.RemoveRange(i, path.Count - i);
                return;
            }
        }
    }

    /// The current drop target, which a drag over another root's window keeps.
    ///
    /// THE BEEF'S BODY WAS ENTIRELY ADDREF AND RELEASEREF, and its comment explained that only
    /// this root's dispatcher hears of the target's removal, so a raw pointer could be used after
    /// it was freed. The collector answers that, and what is left is the assignment; the method
    /// stays because every caller reads as an intention rather than a field write, and because
    /// the removal path above still has to clear it.
    private void HoldDropTarget(Node? node) => m_dropTarget = node;
}
