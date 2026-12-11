namespace Diligent.GUI;

// How an event travels a node's ancestry, and how a node plays its way in and out.
//
// THE PATH IS TAKEN BEFORE THE WALK, not during it, because a handler may remove nodes from it.
// The Beef held a reference on each node of the path for that reason; the collector keeps them
// now, so the list alone is the hold. What is NOT the collector's is the check that each node is
// still under the same root before it is told: a handler that removed a node mid-walk has taken
// it out of the event, and delivering to it anyway would run handlers on something no longer in
// the tree.
//
// A MODAL POPUP STOPS THE PATH BEING BUILT AT ALL, through RouteStop: what holds it is inert, so
// the event never reaches those nodes in any phase.
//
// PAST AN OPEN POPUP, ITS OWNER HEARS THE EVENT IN ITS LISTENERS BUT NOT ITS OWN HANDLER. That is
// what `pastPopup` carries, and the reason is one sentence: a click in a menu is not a click on
// the button that opened it. The owner may still listen for it.

public partial class Node
{
    /// Routes `e` through this node's ancestry: capture from the root down, then this node, then
    /// bubble back up. True when something handled it.
    public bool RouteEvent(Event e)
    {
        System.ArgumentNullException.ThrowIfNull(e);

        // The path, target first, taken for the walk.
        System.Collections.Generic.List<Node> path = [];
        for (Node? n = this; n != null; n = n.Parent)
        {
            path.Add(n);
            if (n.m_routeStop)
            {
                // A modal popup: what holds it is inert.
                break;
            }
        }

        Node root = RootNode;
        e.Target = this;
        e.Handled = false;

        e.Phase = EventPhase.Capture;
        for (int i = path.Count - 1; i >= 1; i--)
        {
            if (path[i].RootNode != root)
            {
                continue;
            }

            path[i].DeliverRouted(e);
            if (e.Handled)
            {
                return true;
            }
        }

        e.Phase = EventPhase.Target;
        if (RootNode == root)
        {
            DeliverRouted(e);
        }

        e.Phase = EventPhase.Bubble;
        bool pastPopup = InTopLayer;
        for (int i = 1; (i < path.Count) && !e.Handled; i++)
        {
            if (path[i].RootNode == root)
            {
                path[i].DeliverRouted(e, !pastPopup);
            }

            pastPopup = pastPopup || path[i].InTopLayer;
        }

        return e.Handled;
    }

    /// Leaves its parent after its exit plays: at the GUI's next update when nothing plays one,
    /// which is no style pass or a node no sheet styles, and at once in no GUI.
    public void Leave()
    {
        if (m_leaving || (Parent == null))
        {
            return;
        }

        EventDispatcher? dispatcher = EventDispatcher;
        if (dispatcher == null)
        {
            // In no GUI: nothing to wait for, nothing walking it.
            RemoveFromParent();
            return;
        }

        m_leaving = true;
        if (m_enterPhase != 0)
        {
            // An entrance cut short: it leaves from where it is.
            m_enterPhase = 0;
            MarkStyleStateDirty(StateEntering);
        }

        // Out of input now, as a removed subtree is: a second Back while it fades does not
        // reach it.
        dispatcher.NotifySubtreeRemoved(this);
        MarkStyleStateDirty(StateLeaving);
        Invalidate();

        // A sheet plays the exit. In a GUI no style pass runs over, or not styled itself, since
        // a sheet styles widgets, it has none and goes at the GUI's next drain, never inside the
        // event that sent it away.
        if (!RootNode.HasStylePass || (this is not UIWidget))
        {
            FinishLeaving();
        }
    }

    /// An inert node and what it holds take no pointer, focus, navigation, keys or commands, and
    /// still draw. Made inert, what the dispatcher held in it lets go, as of a removed subtree.
    public void SetInert(bool inert)
    {
        if (inert == m_inert)
        {
            return;
        }

        m_inert = inert;
        if (inert)
        {
            // It holds nothing of the input now.
            EventDispatcher?.NotifySubtreeRemoved(this);
        }
    }

    /// The style pass's: what moves it has ended, so it goes, at the next safe point, once.
    public void FinishLeaving()
    {
        if (!m_leaving || m_leaveQueued)
        {
            return;
        }

        MutationQueue? queue = MutationQueue;
        if (queue == null)
        {
            RemoveFromParent();
            return;
        }

        m_leaveQueued = true;

        // Never inside the style pass's walk or an animation's tick: at the GUI's next drain.
        // Still leaving then, it goes; a node removed or taken back meanwhile is not leaving any
        // more.
        queue.Enqueue(() =>
        {
            if (m_leaving)
            {
                RemoveFromParent();
            }
        });
    }

    /// Plays its way in: `:entering` while the sheet's entrance runs, until what that started has
    /// ended; then `:entering` goes, the node moves to its own style through its transitions, and
    /// once that has settled it hears `entered`. Leave cuts an entrance short, leaving from where
    /// it is. In no GUI, in one no style pass runs over, or not styled, it has no entrance and
    /// hears `entered` at once.
    public void Enter()
    {
        if (m_leaving || (Parent == null))
        {
            return;
        }

        if ((EventDispatcher == null) || !RootNode.HasStylePass || (this is not UIWidget))
        {
            m_enterPhase = 0;

            // Nothing plays an entrance here.
            SendEvent(new Event(EventType.Entered, this));
            return;
        }

        m_enterPhase = 1;
        m_entranceStart = true;
        MarkStyleStateDirty(StateEntering);
        Invalidate();
    }
}
