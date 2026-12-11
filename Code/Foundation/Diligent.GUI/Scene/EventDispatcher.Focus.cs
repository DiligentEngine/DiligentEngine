namespace Diligent.GUI;

// Where the keys go, and the care it takes to move it.
//
// SETTING THE FOCUS IS REENTRANT, which is the whole reason this is not one assignment. Telling a
// node it lost the focus runs its handler, and that handler may focus something else; so the
// setter records the request instead of recursing, applies it once the current change is whole,
// and repeats while requests keep arriving. Every node told it gained the focus is therefore
// later told it lost it, and no `:focus-within` is left behind.
//
// THE LOOP IS BOUNDED AT EIGHT and the last applied change stays. Handlers that bounce the focus
// between each other would otherwise never settle.
//
// THE REFERENCE DANCE IS GONE, and this is the clearest case of it in the port. The Beef took a
// reference on the node losing the focus, because a handler might remove it from the tree mid
// telling and it had to survive being told; it took another on the node gaining it, in
// m_focusHold, for the same reason; and it released both at the end. All of that was keeping
// objects alive, so all of it goes, and m_focusHold goes with it. What does NOT go is the
// IsInSubtree check at the end: a node removed while the focus settled must not be left as the
// focus, and that is about the tree, not about memory.
//
// A FOCUS GIVEN NOW OUTRANKS ONE STILL WAITING FOR THE SHEET. RequestFocusAfterStyle holds one
// request for the next style pass; any focus actually granted clears it, so a widget shown by a
// class change does not steal the focus a moment later.

public partial class EventDispatcher
{
    /// Handlers bouncing the focus give up after this many changes in one settling.
    private const int MaxFocusSettles = 8;

    /// The focused node. Set, focus moves there, and null moves it nowhere; what leaves or is
    /// inert takes no focus.
    public Node? FocusNode
    {
        get => m_focusNode;
        set
        {
            if (value != null)
            {
                // A focus given now outranks one still waiting for the sheet.
                m_pendingFocus = null;
            }

            if (m_settlingFocus)
            {
                m_focusRequest = value;
                m_focusRequested = true;
                return;
            }

            m_settlingFocus = true;
            ApplyFocus(value);
            for (int i = 0; m_focusRequested && (i < MaxFocusSettles); i++)
            {
                m_focusRequested = false;
                Node? next = m_focusRequest;
                m_focusRequest = null;
                ApplyFocus(next);
            }

            // Handlers that kept moving it past the bound: the last applied stays.
            m_focusRequested = false;
            m_focusRequest = null;
            m_settlingFocus = false;

            if ((m_focusNode != null) && !NavigationDetail.IsInside(m_focusNode, m_root))
            {
                // Removed while it settled, and the bound cut its loss short.
                m_focusNode = null;
            }
        }
    }

    /// The focus waiting for the next style pass, or null.
    public Node? PendingFocus => m_pendingFocus;

    /// The focused node, read as a binding's dependency: a binding that asked reruns when the
    /// focus moves. Which commands are available is the main reader.
    public Node? ObserveFocus()
    {
        m_focusChanged.Track();
        return m_focusNode;
    }

    /// A focused node no longer shown, meaning it or a node above it hidden or out of the layout,
    /// gives the focus up, as a removed one does: the keys go to its scope then, never to what
    /// cannot be seen, so a screen's button left focused as the screen hides is not pressed by
    /// Return. Run each tick and before a key or a pad button.
    public void DropHiddenFocus()
    {
        if ((m_focusNode != null) && !m_focusNode.IsTreeVisible)
        {
            FocusNode = null;
        }
    }

    /// Asks for focus on `node`, or its entry, once the next style pass has run: it cannot take
    /// focus now, most often because a class that hid it was just taken off and the sheet has not
    /// applied yet. One request waits at a time; the latest wins.
    public void RequestFocusAfterStyle(Node node) => m_pendingFocus = node;

    /// Grants the waiting request, at the end of a style pass: its node, or the entry inside it,
    /// takes focus if it can now. If it still cannot, the request is DROPPED, never kept for a
    /// later frame that shows the node for some other reason.
    public void GrantPendingFocus()
    {
        Node? waiting = m_pendingFocus;
        m_pendingFocus = null;
        if (waiting == null)
        {
            return;
        }

        Node? target = Navigation.FocusTargetOf(waiting);
        if (target != null)
        {
            FocusNode = target;
        }
    }

    /// One focus change, with its handlers' own requests waiting.
    private void ApplyFocus(Node? node)
    {
        if ((node == m_focusNode) || ((node != null) && node.IsTreeInert))
        {
            return;
        }

        if ((node != null) && !NavigationDetail.IsInside(node, m_root))
        {
            // Asked for, then taken out of the tree, while the focus settled.
            return;
        }

        Node? previous = m_focusNode;
        m_focusNode = node;

        // The focus path: which commands are available.
        m_focusChanged.Notify();

        previous?.HandleFocusLost();

        if (node != null)
        {
            // Coming back to a scope returns here.
            Navigation.RememberInScopes(node);
            node.FocusVisible = m_inputKind != InputKind.Pointer;
            node.HandleFocusGained();

            // Scrollers around it bring it into view: those inside the popup it is in, not the
            // ones its owner sits in. A popup is placed in the root's space and not scrolled with
            // them, so otherwise a page would scroll to a menu opened in it, a little further
            // each time it opened.
            for (Node? n = node; (n != null) && !n.InTopLayer; n = n.Parent)
            {
                n.Parent?.OnDescendantFocused(node);
            }
        }

        if (m_dragActive && m_dragFromKeyboard)
        {
            // A keyboard drag asks where the focus went.
            QueryAtFocus();
        }
    }
}
