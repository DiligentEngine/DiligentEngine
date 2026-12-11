using System.Collections.Generic;

namespace Diligent.GUI;

// Node's tree: the children, the walks over them, the edits that join and part nodes, and the
// child order that is also the draw and hit order.
//
// THE TREE NO LONGER OWNS ITS CHILDREN, which is the largest single change the collector makes to
// this class. The Beef took a reference on a child as it joined and released it as it left, with
// the release placed carefully LAST in RemoveChild, after the detach and every callback, so a
// node whose last owner was its parent stayed alive while those callbacks ran on it. None of that
// ordering matters now, and the comments that explained it are gone with it; what is left is the
// ordering that is still load-bearing, which is the dispatcher being told BEFORE the child is
// detached, because it walks the subtree to drop its own holds.
//
// THE CYCLE REFUSAL STAYS, and is not about memory at all: a node added under itself makes the
// tree a loop, which every walk up or down then follows for ever.

public partial class Node
{
    /// A node with no parent: what GetChildIndex answers for a node that is not a child.
    public const int InvalidIndex = -1;

    /// The mark of "no generation": a child's cached index is stale when it carries this, and the
    /// children's generation never takes it.
    private const uint NoGeneration = uint.MaxValue;

    private readonly List<Node> m_children = [];

    /// Bumped by every change to the children, so each child's cached index is stale at once
    /// rather than being walked and cleared one by one.
    private uint m_childrenGeneration;

    /// This node's index in its parent, as of m_indexGeneration.
    private int m_indexInParent;

    /// Which of its parent's generations the cached index was taken in.
    private uint m_indexGeneration = NoGeneration;

    public int ChildCount => m_children.Count;

    public Node? FirstChild => (m_children.Count != 0) ? m_children[0] : null;

    public Node? LastChild => (m_children.Count != 0) ? m_children[^1] : null;

    /// Bumped by every change to the children.
    public uint ChildrenGeneration => m_childrenGeneration;

    /// The topmost ancestor, which is the SceneRoot when the node is in a GUI.
    public Node RootNode
    {
        get
        {
            Node n = this;
            while (n.Parent != null)
            {
                n = n.Parent;
            }

            return n;
        }
    }

    public Node? NextSibling
    {
        get
        {
            if (Parent == null)
            {
                return null;
            }

            int i = Parent.GetChildIndex(this);
            return ((i != InvalidIndex) && (i + 1 < Parent.m_children.Count))
                ? Parent.m_children[i + 1]
                : null;
        }
    }

    public Node? PrevSibling
    {
        get
        {
            if (Parent == null)
            {
                return null;
            }

            int i = Parent.GetChildIndex(this);
            return ((i != InvalidIndex) && (i > 0)) ? Parent.m_children[i - 1] : null;
        }
    }

    public Node? GetChildAt(int index) =>
        ((index >= 0) && (index < m_children.Count)) ? m_children[index] : null;

    /// Where `child` sits among this node's children, or InvalidIndex when it is none of them.
    ///
    /// EVERY CHILD'S INDEX IS CACHED AT ONCE, on the first ask after a change, rather than by
    /// walking the list for one of them: a container asking each of its children in turn is the
    /// common case, and that walk is quadratic.
    public int GetChildIndex(Node? child)
    {
        if ((child == null) || (child.Parent != this))
        {
            return InvalidIndex;
        }

        if (child.m_indexGeneration != m_childrenGeneration)
        {
            for (int i = 0; i < m_children.Count; i++)
            {
                m_children[i].m_indexInParent = i;
                m_children[i].m_indexGeneration = m_childrenGeneration;
            }
        }

        return (child.m_indexGeneration == m_childrenGeneration)
            ? child.m_indexInParent
            : InvalidIndex;
    }

    public bool HasChild(Node? child) => GetChildIndex(child) != InvalidIndex;

    /// Whether this node is `node` or somewhere above it.
    public bool IsAncestorOrSelf(Node? node)
    {
        for (Node? n = node; n != null; n = n.Parent)
        {
            if (n == this)
            {
                return true;
            }
        }

        return false;
    }

    /// Makes `child` its last child, taking it from its old parent. Refused for this node or one
    /// above it: that would make the tree a loop, which every walk then follows for ever.
    public virtual Node AddChild(Node? child)
    {
        if ((child == null) || (child.Parent == this) || child.IsAncestorOrSelf(this))
        {
            return this;
        }

        child.Parent?.RemoveChild(child);
        child.Parent = this;
        m_children.Add(child);
        ChildrenRearranged(child);

        // Its selectors may match differently here.
        child.MarkStyleDirty(true);
        ChildrenStyleChanged();
        child.HandleParentChange();
        OnChildrenChanged();

        // What it holds changed.
        RequestLayout();
        Invalidate();
        return this;
    }

    public Node AddChildAt(Node? child, int index)
    {
        AddChild(child);
        SetChildIndex(child, index);
        return this;
    }

    /// Takes `child` out.
    public void RemoveChild(Node? child)
    {
        if (GetChildIndex(child) == InvalidIndex)
        {
            return;
        }

        // The dispatcher first drops its own holds into the subtree (hover, press, focus, a
        // popup). It may close a popup, which edits the tree, so the index is found AFTER.
        NotifyRemovingChild(child!);
        int index = GetChildIndex(child);
        if (index == InvalidIndex)
        {
            return;
        }

        // Where it showed is to be drawn again.
        child!.NoteOldArea(null);
        child.Parent = null;

        // Out of its parent it has left; taken back, it is whole.
        child.m_leaving = false;
        child.m_leaveQueued = false;

        // And its entrance is over.
        child.m_enterPhase = 0;

        m_children.RemoveAt(index);
        ChildrenRearranged(child);
        ChildrenStyleChanged();
        child.HandleParentChange();
        OnChildrenChanged();
        RequestLayout();
        Invalidate();
    }

    public void RemoveAllChildren()
    {
        while (m_children.Count != 0)
        {
            RemoveChild(m_children[^1]);
        }
    }

    public void RemoveFromParent() => Parent?.RemoveChild(this);

    /// Moves `child` in the draw and hit order, which is the child order: last is topmost.
    public void SetChildIndex(Node? child, int newIndex)
    {
        int current = GetChildIndex(child);
        if (current == InvalidIndex)
        {
            return;
        }

        if (newIndex >= m_children.Count)
        {
            newIndex = m_children.Count - 1;
        }

        if (current == newIndex)
        {
            return;
        }

        m_children.RemoveAt(current);
        m_children.Insert(newIndex, child!);
        ChildrenRearranged(child!);
        ChildrenStyleChanged();

        // The flow follows the child order.
        RequestLayout();
        Invalidate();
    }

    public void ToFront() => Parent?.SetChildIndex(this, Parent.m_children.Count);

    public void ToBack() => Parent?.SetChildIndex(this, 0);

    /// The children changed, one joining, leaving or moving: every cached index is stale, and
    /// `moved`'s is stale even against another parent.
    public void ChildrenRearranged(Node moved)
    {
        // Never the mark of "none".
        if (++m_childrenGeneration == NoGeneration)
        {
            m_childrenGeneration = 0;
        }

        moved.m_indexGeneration = NoGeneration;
    }

    /// Tells the event dispatcher that a subtree is leaving, so it can drop its own holds into it
    /// before the detach.
    ///
    /// ONE OF NODE'S THREE OUTWARD SEAMS, and the reason this stage can land before the
    /// dispatcher: EventDispatcher is a virtual property that walks to the root and answers null
    /// outside a GUI, so a tree edit on a tree in no GUI reaches nothing here. The dispatcher's
    /// half of it comes with the dispatcher.
    protected void NotifyRemovingChild(Node child) =>
        EventDispatcher?.NotifySubtreeRemoved(child);
}
