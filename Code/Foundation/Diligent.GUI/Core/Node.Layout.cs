using System;

namespace Diligent.GUI;

// What a node asks of layout, and how it asks for one: the layout record itself, the dirty marks
// a pass reads, and the walk up through the containers whose own size follows what is inside them.
//
// REQUESTLAYOUT IS THE BEEF'S LAYOUTIMPL EXTENSION, not Node.bf. Beef's `extension Node` and C#'s
// `partial class Node` are the same mechanism, so the split survives the port: this file carries
// the part of Layout/LayoutImpl.bf that the tree calls, and the rest of that file, which is the
// measure and arrange passes, stays behind as a partial port with its .bf.
//
// THE UPWARD WALK IS THE WHOLE POINT and worth reading twice. A node whose content changed must
// measure again, and so must every container above it whose size follows its content; a container
// with a definite size of its own stops the walk, because its size cannot change. The exception is
// a container that once resolved a percentage against an axis with no limit: that resolved to
// nothing and the container followed its content instead, so it is not definite after all, which
// is what m_followedContent remembers.

public partial class Node
{
    private readonly LayoutStyle m_layoutStyle = new LayoutStyle();

    private bool m_layoutDirty;
    private bool m_childLayoutDirty;

    /// Inside OnLayout: the sizes it sets are its own.
    private bool m_layingOut;

    /// Inside Arrange: the size and place set are the layout's.
    private bool m_placing;

    /// A measure found its style giving no size on an axis, so it sized from its content. Kept,
    /// because the same node is measured again against a final size later in a pass, and a change
    /// inside it must still reach the containers that sized from it.
    private bool m_followedContent;

    /// Measure results in use; 0 means nothing cached.
    private byte m_measureCount;

    /// What it asks of layout. Read it here; set it whole, which takes a copy and pins what code
    /// changed, or edit it with EditLayoutStyle. Either lays out again.
    public LayoutStyle LayoutStyle
    {
        get => m_layoutStyle;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            // From code: what it changed is its own.
            PinStyle(LayoutStyle.ChangedSlots(m_layoutStyle, value));
            if ((value.ZIndex != m_layoutStyle.ZIndex) && (Parent != null))
            {
                // Its parent paints its children in another order.
                Parent.m_stackedKnown = false;
            }

            m_layoutStyle.Set(value);
            RequestBoxLayout();
        }
    }

    public bool IsLayoutDirty => m_layoutDirty;

    public bool HasLayoutDirtyDescendant => m_childLayoutDirty;

    /// Inside this node's own placement or its parent's layout: a size or a position set now is
    /// the layout's, not code's.
    public bool IsBeingPlaced => m_placing || ((Parent != null) && Parent.m_layingOut);

    /// Edits a copy of the layout style, then sets it, laying out again.
    public void EditLayoutStyle(Action<LayoutStyle> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        LayoutStyle edited = new LayoutStyle();
        edited.Set(m_layoutStyle);
        edit(edited);
        LayoutStyle = edited;
    }

    /// This node's content or children changed: it measures and lays out again, and so do the
    /// containers above it whose size follows it, at the next layout pass. A GUI runs one pass
    /// each frame, so a burst of changes costs one layout.
    public void RequestLayout()
    {
        m_measureCount = 0;
        m_layoutDirty = true;

        // Up through the containers whose size follows what is inside them: each measures and
        // lays out again. One of definite size stops it, since its size does not change; one out
        // of flow makes its container place it again, nothing more.
        Node n = this;
        while ((n.Parent != null) && !(HasDefiniteSize(n) && !n.m_followedContent))
        {
            bool outOfFlow = n.m_layoutStyle.Placement == Diligent.GUI.Position.Absolute;
            n = n.Parent;
            n.m_layoutDirty = true;
            if (outOfFlow)
            {
                break;
            }

            n.m_measureCount = 0;
        }

        for (Node? p = n.Parent; (p != null) && !p.m_childLayoutDirty; p = p.Parent)
        {
            p.m_childLayoutDirty = true;
        }

        Invalidate();
    }

    /// Its own box changed: it lays out again, and so does its parent, which placed it.
    public void RequestBoxLayout()
    {
        RequestLayout();
        Parent?.RequestLayout();
    }

    /// This node and everything under it measure and lay out again: for a change every node's
    /// layout reads, such as the display scale its edges round to.
    public void RequestLayoutTree()
    {
        MarkLayoutTree();
        RequestLayout();
    }

    private void MarkLayoutTree()
    {
        m_measureCount = 0;
        m_layoutDirty = true;
        foreach (Node child in m_children)
        {
            child.MarkLayoutTree();
        }
    }

    /// Both axes sized by its style, so what is inside it cannot change its size.
    private static bool HasDefiniteSize(Node node) =>
        IsDefinite(node.m_layoutStyle.Width) && IsDefinite(node.m_layoutStyle.Height);

    private static bool IsDefinite(LayoutLength length) =>
        (length.Kind == LayoutLengthKind.Px)
        || (length.Kind == LayoutLengthKind.Percent)
        || (length.Kind == LayoutLengthKind.Calc);
}
