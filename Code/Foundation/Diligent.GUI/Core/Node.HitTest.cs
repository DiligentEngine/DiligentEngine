using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// What lies under the pointer, which is the same walk as drawing but backwards: the topmost thing
// drawn is the first thing hit, so children are visited last to first.
//
// WHAT A NODE CLIPS IS HIT ONLY WHERE IT SHOWS. A row scrolled out of a list takes no press over
// where it would have been, which is why the child walk happens only when the node does not clip
// or the point is inside its box. Navigation skips such a row for the same reason.
//
// A SCROLL CONTAINER'S BARS ARE CHECKED BEFORE ITS CHILDREN, because they are drawn over the
// content: a press on a bar belongs to the container, not to whatever row lies beneath it.
//
// TOUCH ACTIONS NARROW DOWNWARD AND ARE NOT INHERITED. A node's own value is intersected with
// every ancestor's, as CSS intersects them, so an ancestor can take away what a node allows but a
// node cannot take back what an ancestor forbids.

public partial class Node
{
    private Cursor m_cursor = Cursor.Auto;
    private byte m_touchActions = Events.TouchAuto;

    /// Takes no input at all, which is HTML's `inert`.
    private bool m_inert;

    /// CSS `pointer-events`: `none` is HitTestVisible false, `auto` the default.
    [GuiProperty("pointer-events")]
    public string PointerEvents
    {
        get => m_hitTestVisible ? "auto" : "none";
        set => HitTestVisible = value != "none";
    }

    /// The pointer's look over this node, which is CSS `cursor`; Auto takes its parent's.
    public Cursor Cursor
    {
        get => m_cursor;
        set => m_cursor = value;
    }

    /// The look the pointer takes over it now: its `cursor`, unless what is under the pointer says
    /// otherwise, as a rich text's link shows the pointer hand.
    public virtual Cursor CursorNow => m_cursor;

    [GuiProperty("cursor")]
    public string CursorName
    {
        get => Events.CursorName(m_cursor);
        set => m_cursor = Events.CursorNamed(value);
    }

    /// What a finger over it may do that the GUI does itself, which is CSS `touch-action`. Not
    /// inherited: an ancestor narrows it instead.
    public byte TouchActions
    {
        get => m_touchActions;
        set => m_touchActions = (byte)(value & Events.TouchAuto);
    }

    /// Its own value narrowed by every ancestor's, as CSS intersects them.
    public byte EffectiveTouchActions
    {
        get
        {
            byte bits = Events.TouchAuto;
            for (Node? n = this; n != null; n = n.Parent)
            {
                bits &= n.m_touchActions;
            }

            return bits;
        }
    }

    /// A text it does not know is `auto`, its initial value, as a dropped declaration leaves it.
    [GuiProperty("touch-action")]
    public string TouchActionName
    {
        get => NodeDetail.TouchActionNames[m_touchActions & Events.TouchAuto];
        set => m_touchActions = Events.TouchActionsNamed(value) ?? Events.TouchAuto;
    }

    public virtual bool PointInside(Float2 worldPoint) =>
        m_hitTestVisible && WithinBox(worldPoint);

    /// Whether a world point lies in its box, whether or not it takes the pointer.
    public bool WithinBox(Float2 worldPoint)
    {
        Float2 p = ConvertToNodeSpace(worldPoint);
        return (p.X >= 0.0f) && (p.X <= m_size.X) && (p.Y >= 0.0f) && (p.Y <= m_size.Y);
    }

    /// The topmost visible descendant, or itself, under a world point; null if none.
    public virtual Node? OverFind(Float2 worldPoint)
    {
        // A leaving or inert node takes no pointer.
        if (!m_visible || !Displayed || m_leaving || m_inert)
        {
            return null;
        }

        // A scroll container's bars lie over its content: a press on one is the container's.
        if (IsScrollContainer && m_hitTestVisible)
        {
            Float2 p = ConvertToNodeSpace(worldPoint);
            if (ScrollBarTrack(0).Contains(p) || ScrollBarTrack(1).Contains(p))
            {
                return this;
            }
        }

        // What it clips is hit only where it shows.
        if (!ClipsChildren || WithinBox(worldPoint))
        {
            // The topmost first: the last drawn, by z-index, then the order they stand in.
            List<Node> order = [];
            if (HasStackedChildren)
            {
                ChildrenInPaintOrder(order);
            }
            else if (m_children.Count >= IndexedChildren)
            {
                // Many children: those whose drawing holds the point, from the index.
                Float2 p = ConvertToNodeSpace(worldPoint);
                if ((m_scrollOffset.X != 0.0f) || (m_scrollOffset.Y != 0.0f))
                {
                    Float2 shift = ScrollShift;
                    p = new Float2(p.X + shift.X, p.Y + shift.Y);
                }

                ChildrenReaching(new Rect(p.X, p.Y, 0.0f, 0.0f), order);
                for (int i = order.Count - 1; i >= 0; i--)
                {
                    if (!order[i].m_topLayer)
                    {
                        Node? hit = order[i].OverFind(worldPoint);
                        if (hit != null)
                        {
                            return hit;
                        }
                    }
                }

                return PointInside(worldPoint) ? this : null;
            }

            int count = (order.Count == 0) ? m_children.Count : order.Count;
            for (int i = count - 1; i >= 0; i--)
            {
                Node child = (order.Count == 0) ? m_children[i] : order[i];

                // The top layer is hit tested first, from the root.
                if (!child.m_topLayer)
                {
                    Node? hit = child.OverFind(worldPoint);
                    if (hit != null)
                    {
                        return hit;
                    }
                }
            }
        }

        return PointInside(worldPoint) ? this : null;
    }
}
