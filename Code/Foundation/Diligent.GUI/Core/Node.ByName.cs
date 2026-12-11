using System;

namespace Diligent.GUI;

// Reaching the tree by name rather than by reference: making an element from its tag, finding one
// by its id, focusing one, and asking for one to be removed at the end of the update.
//
// THREE OF THIS SECTION'S MEMBERS DO NOT COME, and they are a different case from the markers.
// The no-scripting decision deletes [Scriptable] wherever it is met, and a member that merely
// CARRIED one still ports: AddElement, FindElement and FocusElement are real tree operations that
// happened to be reachable from a script under shorter names. But three members existed ONLY to
// serve the script layer, and with that layer gone they say nothing the port cannot already say:
//
//   ElementChildCount  was ChildCount under a script's name. ChildCount is right here.
//   Destroy            was Close under a script's name. Close is right here.
//   Off(token)         undid On and OnCommandScript, which are GuiScript.bf's and do not come at
//                      all; what it did is RemoveEventListener or RemoveCommandHandler, both
//                      public.
//
// That is the same reasoning that dropped TakeScriptWeak, which was TakeElementRef's answer
// rewrapped: a wrapper around a surface that is still here is not a gap.

public partial class Node
{
    private bool m_closed;

    /// Asked to be removed from its tree at the end of the GUI's update, so never from under a
    /// running handler.
    public bool IsClosed => m_closed;

    /// Creates the element `tag` names in this GUI's element set as the last child of where this
    /// node's children go. The new node, or null when the node is in no GUI or the set does not
    /// allow `tag`.
    public Node? AddElement(ReadOnlySpan<char> tag)
    {
        ElementSet? elements = ElementSet;
        Node? element = elements?.Create(tag);
        if (element == null)
        {
            return null;
        }

        ChildHost.AddChild(element);
        return element;
    }

    /// The first widget in this subtree, depth first and this node first, whose id is `id`.
    public Node? FindElement(ReadOnlySpan<char> id) => NavigationDetail.FindWidgetById(this, id);

    /// Focuses this widget, or, for a container such as a page or a dialog, its entry: what was
    /// last focused in it, else its default focus, else its first focusable widget. False when
    /// there is nothing to focus now, or the node is in no GUI.
    ///
    /// WITH NOTHING TO FOCUS NOW THE REQUEST WAITS for the next style pass, because a class just
    /// taken off, such as `hidden`, shows the node only once the sheet applies, the way a browser
    /// restyles before it focuses. The node takes focus after that pass if it can by then, unless
    /// another focus came first or it left.
    ///
    /// ONE OF NODE'S OUTWARD CALLS, null-guarded by the dispatcher lookup answering null outside
    /// a GUI.
    public bool FocusElement()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if (dispatcher == null)
        {
            return false;
        }

        Node? target = Navigation.FocusTargetOf(this);
        if (target == null)
        {
            // Shown by a class the sheet has not applied yet.
            dispatcher.RequestFocusAfterStyle(this);
            return false;
        }

        dispatcher.FocusNode = target;
        return true;
    }

    /// Removes this node from its tree at the end of the GUI's update, so never under a running
    /// handler; at once where there is no queue to defer it to.
    ///
    /// THE REMOVAL WAS MISSING HERE: this set the flag and nothing acted on it, so Close() did
    /// nothing at all. The Beef enqueued the removal and held a reference until it ran; here the
    /// closure's capture is that reference.
    public void Close()
    {
        m_closed = true;
        MutationQueue? queue = MutationQueue;
        if (queue != null)
        {
            queue.Enqueue(RemoveFromParent);
        }
        else
        {
            RemoveFromParent();
        }
    }

    [GuiProperty]
    public float Width
    {
        get => m_size.X;
        set => Size = new Diligent.Core.Float2(value, m_size.Y);
    }

    [GuiProperty]
    public float Height
    {
        get => m_size.Y;
        set => Size = new Diligent.Core.Float2(m_size.X, value);
    }
}
