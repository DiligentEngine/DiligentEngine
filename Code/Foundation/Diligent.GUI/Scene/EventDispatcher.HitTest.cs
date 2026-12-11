using Diligent.Core;

namespace Diligent.GUI;

// What the pointer reaches, and what counts as reachable at all.
//
// INPUT SEES THE LAYOUT AS IT IS NOW, not as the last frame left it. A hit test runs any layout
// still waiting for the frame's pass before it looks, because a click must land on the button
// where the button is, not where it was before a list grew above it. The round limit is the same
// guard UpdateLayout uses, and there is nothing to do when no layout waits.
//
// A MODAL POPUP MAKES EVERYTHING BELOW IT INERT, and that is enforced here rather than at each
// caller: IsLive answers for the whole dispatcher, so a hit under a modal is swallowed, the keys
// go to the modal, and nothing beneath it can be focused. Anything in the topmost modal or in a
// popup ABOVE it is live, which is what lets a dialog open a menu.
//
// POPUPS ARE HIT TOPMOST FIRST and before the tree, since that is the order they draw in. Two
// kinds opt out: a hint, which is a tooltip, and one that passes the pointer through, which is a
// drag's layer. Both are seen and neither is touchable.

public partial class EventDispatcher
{
    /// What the pointer at `position` reaches, with the layout brought up to date first.
    private Node? HitTest(Float2 position)
    {
        for (int round = 0;
            (round < 8) && (m_root.IsLayoutDirty || m_root.HasLayoutDirtyDescendant);
            round++)
        {
            m_root.ArrangeAgain();
        }

        PlacePopups();

        Node? hit = FindInPopups(position);
        hit ??= m_root.OverFind(position);

        // Below the topmost modal popup everything is inert: a hit there is swallowed.
        return IsLive(hit) ? hit : null;
    }

    /// The topmost open popup that the pointer can reach at `worldPoint`, or null.
    private Node? FindInPopups(Float2 worldPoint)
    {
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if ((m_popups[i].Options.Kind != PopupKind.Hint)
                && !m_popups[i].Options.PassesPointer)
            {
                Node? hit = m_popups[i].Popup?.OverFind(worldPoint);
                if (hit != null)
                {
                    return hit;
                }
            }
        }

        return null;
    }

    /// Whether `node` or anything up to the root takes the pointer, rather than only laying
    /// others out.
    private bool IsPointerTaken(Node? hit)
    {
        for (Node? n = hit; (n != null) && (n != m_root); n = n.Parent)
        {
            if (n.TakesPointer)
            {
                return true;
            }
        }

        return false;
    }

    /// Whether `node` takes input: anything while no modal is open; else what is in the topmost
    /// modal popup or in a popup above it. Never what is leaving or inert.
    private bool IsLive(Node? node)
    {
        if ((node != null) && node.IsTreeInert)
        {
            return false;
        }

        int modal = TopModal();
        if ((modal < 0) || (node == null))
        {
            return true;
        }

        for (int i = modal; i < m_popups.Count; i++)
        {
            if (NavigationDetail.IsInside(node, m_popups[i].Popup!))
            {
                return true;
            }
        }

        return false;
    }

    /// Which open popup is the topmost modal one, or -1 when none is.
    private int TopModal()
    {
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if (m_popups[i].Options.Modal)
            {
                return i;
            }
        }

        return -1;
    }
}
