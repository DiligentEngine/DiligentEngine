using System;
using Diligent.Core;

namespace Diligent.GUI;

/// A stack as a DockSpace shows it: a TabView whose drops are the layout's to decide (its middle
/// tabs a dragged panel in, an edge band puts it beside).
[GuiReflect]
public partial class DockStack : TabView
{
    // The space that made it (which holds it).
    private readonly DockSpace m_space;
    private readonly DockNodeId m_node;

    public DockStack(DockSpace space, DockNodeId node)
    {
        ArgumentNullException.ThrowIfNull(space);

        m_space = space;
        m_node = node;
        using (new StyleWriteScope(this))
        {
            // Its splitter gives it the room the user left it: a panel wider or taller than that
            // wraps or is clipped here, never spilling onto its neighbours.
            EditLayoutStyle(s =>
            {
                s.OverflowX = Overflow.Hidden;
                s.OverflowY = Overflow.Hidden;
            });

            // A closable panel's close part on the chosen tab and the one hovered, and a middle
            // click closes one; a sheet's `close-display` says otherwise.
            Bar.CloseDisplay = TabCloseDisplay.Hover;

            // Its strip's end: the list button always (clicked it lists the tabs, dragged it
            // carries the stack), and past it a cross closing every closable tab.
            Bar.ListDisplay = TabListDisplay.Always;
            Bar.ShowsCloseAll = true;
        }
    }

    /// The layout's node it shows.
    public DockNodeId LayoutNode => m_node;

    public DockSpace Space => m_space;

    // The focus came into it: its chosen panel is the active one.
    public override void OnDescendantFocused(Node focused)
    {
        base.OnDescendantFocused(focused);
        m_space.NoteFocusedInternal(m_node);
    }

    // A stack's drops: the surface's band is the DockSpace's (left for the walk to reach it), the
    // rest the stack's own edge bands and middle.
    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        DockDragged dragged = new DockDragged();
        if (!m_space.Dragged(query.Payload, dragged) || DockSpace.AsksToFloat(query))
        {
            // A drag of another kind (not the layout's), or a float asked for (the area's).
            return;
        }

        DockDrop drop = new DockDrop(
            DockDropKind.Middle, m_node, Docking.NoDock, -1, DockSide.Start);

        // The keyboard aims at no band (the focus's middle is no aim): into the stack it is in.
        if (!query.FromKeyboard
            && (!m_space.DropAt(m_space.FromNodeInternal(this, query.Local), m_node, out drop)
                || (drop.Kind == DockDropKind.Edge)))
        {
            return;
        }

        m_space.OfferInternal(this, query, dragged, drop);
    }

    protected override void OnDragLeave(DragEvent e) => m_space.WithdrawInternal(this);

    protected override void OnDrop(DragEvent e) => m_space.TakeOfferInternal(this);

    // A tab's context menu: where its panel may go.
    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        for (Node? n = e.Target; (n != null) && (n != this); n = n.Parent)
        {
            if ((n is not Tab tab) || (tab.Bar != Bar))
            {
                continue;
            }

            Node? page = tab.Page;
            string? panel = (page != null) ? m_space.PanelOf(page) : null;
            if (panel != null)
            {
                // The pointer's world point, in root space.
                Node? root = tab.RootNode;
                Float2 at = (root != null)
                    ? root.ConvertToNodeSpace(e.Position)
                    : e.Position;
                e.Handled = m_space.OpenMoveTo(panel, tab, at) != null;
            }

            return;
        }
    }
}
