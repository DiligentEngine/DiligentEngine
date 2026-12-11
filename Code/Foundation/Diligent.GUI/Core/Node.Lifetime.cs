using System;

namespace Diligent.GUI;

// A node's end of life, which the Beef got from reference counting and C# has to say out loud.
//
// WHAT THE BEEF DID. Node was IRefCounted: the tree held one reference per child, anything else
// that wanted a node held it weakly through the element table, and RemoveChild released the tree's
// reference. A node whose last reference went ran `~this()`, which nulled its children's parents,
// released them in turn, and freed its slot in the table. So "destroyed" was not a verb a caller
// said; it was what happened when the last holder let go, and a weak handle read null from then on.
//
// WHAT THE PORT DOES. The collector decides when memory goes, which leaves two questions the
// refcount used to answer together, so the port answers them separately:
//
//   IDENTITY, which is "has this node been taken out of play?" ElementTable answers it, and it
//   answers it for an undisposed node too, because a slot holds its node weakly: a node nothing
//   references is collected and its handles read gone, exactly as a refcount reaching zero did.
//
//   THE DETERMINISTIC END, which is "I am finished with this node, now." Dispose answers that: it
//   takes the node out of its tree, ends the subtree it still holds, stops its bindings, and frees
//   its slot there and then rather than at the collector's convenience. That matters because an
//   Effect is held by the GUI's scheduler, not by its node, so a node with a binding is reachable
//   until something ends the binding: the collector alone would never reclaim it, and its binding
//   would go on running over a node no longer in any tree.
//
// DISPOSE CASCADES, as every C# container that owns its items disposes them. A node owns its
// children: markup made them under it, or they were handed to it, and nothing else holds them.
// A child meant to outlive its parent is REMOVED first, which is the same thing the Beef's caller
// did by holding a reference of its own, said in the language's own terms.
//
// REMOVAL IS NOT DEATH, and this is the one place the port deliberately parts from the Beef's
// shape rather than its behaviour. There, RemoveChild released, and whether that killed the child
// depended on who else held it; a combo box reopening its dropdown and a panel reparented between
// screens both worked because something else did. Here removal detaches and nothing more, and
// death is Dispose. Wiring Dispose into RemoveChild or Close would destroy the dropdown a combo
// box means to open again.

public partial class Node : IDisposable
{
    private bool m_disposed;

    /// Whether Dispose has run on this node: it is out of its tree, its bindings are ended, and
    /// every weak handle to it reads as gone.
    public bool IsDisposed => m_disposed;

    /// Takes this node out of play: out of its tree, with the subtree it still holds, its bindings
    /// ended and its slot in its GUI's element table freed, so every handle to it reads as gone
    /// and the slot serves another node under a new generation.
    ///
    /// Idempotent. A child meant to outlive this node is removed from it first.
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// The disposal a derived type adds to: a SceneRoot leaves its GUI's list of roots here.
    /// Always call the base.
    protected virtual void Dispose(bool disposing)
    {
        if (m_disposed || !disposing)
        {
            return;
        }

        // Set first: a callback below that reaches back here must not start again.
        m_disposed = true;

        // Found while this node is still in its tree: both walk up to the root, and answer null
        // for a node outside a GUI.
        ActionManager? actions = ActionManager;

        // Out of its tree before anything else, so the dispatcher drops the hover, the press, the
        // focus and any popup it held in this subtree while the nodes are still whole.
        RemoveFromParent();

        // The subtree this node still holds goes with it. Each child detaches itself as it is
        // disposed, which is what moves the loop along; the guard is for a child that somehow does
        // not, so this cannot spin.
        while (m_children.Count != 0)
        {
            Node child = m_children[^1];
            child.Dispose();
            if ((m_children.Count != 0) && ReferenceEquals(m_children[^1], child))
            {
                RemoveChild(child);
            }
        }

        // The scheduler holds these, not the node: nothing else would end them.
        ClearBindings();

        // The manager would drop these of its own accord at the next update, once the target it
        // holds weakly read gone, which is how the Beef did it. Dropping them here instead is the
        // same outcome one frame sooner, so nothing tweens a node that is out of play.
        _ = actions?.RemoveAllActionsFromTarget(this);

        // Its handles read gone from here, and the slot is free.
        m_elementTable?.Free(m_elementSlot);
        m_elementTable = null;
        m_elementSlot = 0;
    }
}
