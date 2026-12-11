using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The pointer's entry points, and the paths a press and a hover keep.
//
// A CAPTURE, ELSE THE PRESSED NODE, ELSE THE HOVERED ONE gets a move or a release. That one rule
// is what makes a drag keep working after the pointer leaves the thing being dragged, and it is
// why PointerTarget exists rather than each handler deciding.
//
// A CLICK GOES TO THE COMMON ANCESTOR of the node pressed and the node released over, as the DOM
// does: a press dragged onto a sibling clicks their container, not either of them. Only the left
// button activates; right and middle still deliver down and up, for a context menu, but never
// click a control. A cancelled press leaves no pressed node, so no click follows at all.
//
// A PRESS CLOSES THE AUTO POPUPS ABOVE THE ONE IT IS IN, and a press in no popup is swallowed
// along with the rest of its gesture. That is what makes closing a menu never act on what lies
// under it, and what makes pressing the opener again close without reopening.
//
// CLICK-TO-FOCUS WALKS UP TO THE NEAREST FOCUSABLE WIDGET, and finding none CLEARS the focus, as
// browsers do, so navigation starts again from the GUI's entry rather than from a backdrop. A node
// that keeps the focus, met on the way up, leaves it alone.
//
// A DISABLED WIDGET STILL TAKES THE PRESS but is not told about it: nothing behind it should
// receive what landed on it.
//
// THE HOVER PATH IS DIFFED AGAINST THE NEW ONE, root first, and only the differing tail leaves and
// joins. Enter and leave handlers can change the tree, which is why the leaving and joining sets
// are gathered BEFORE any of them run.
//
// THE PRESS PATH IS THE PRESSED NODE AND EVERY NODE HOLDING IT, all reading as `:active` until the
// release, which is what lets a button inside a row light the row too.
//
// THE REFERENCE HOLDS ARE GONE, and this is the one place in the dispatcher where that needed
// thought. The Beef held `hit`, `target` and `down` across each call because a handler may mutate
// the tree and drop the last owning reference to a node still on the call stack: a header click
// re-sorts a model, the view rebuilds its header cells, and the cell that was clicked is freed
// under the call. The collector makes those holds unnecessary, so the locals alone are enough, and
// the ORDER of the remaining work is what still matters.

public partial class EventDispatcher
{
    public bool InjectMouseMove(Float2 position, uint modifiers = 0) =>
        PointerMove(position, PointerType.Mouse, 0, modifiers);

    public bool InjectMouseDown(Float2 position, MouseButton button, uint modifiers = 0) =>
        PointerDown(position, button, modifiers, PointerType.Mouse, 0);

    public bool InjectMouseUp(Float2 position, MouseButton button, uint modifiers = 0) =>
        PointerUp(position, button, modifiers, PointerType.Mouse, 0);

    private bool PointerMove(Float2 position, PointerType pointer, ulong id, uint modifiers = 0)
    {
        m_mousePos = position;
        if (m_longPressArmed
            && (Math.Abs(position.X - m_pressAt.X) + Math.Abs(position.Y - m_pressAt.Y)
                > Dips(TapSlop)))
        {
            // The finger moved: a drag or a scroll, not a long press.
            m_longPressArmed = false;
        }

        // A drag in progress: the pointer only asks where a drop would land.
        if (m_dragActive)
        {
            m_dragModifiers = modifiers;
            QueryDrop(position);
            return true;
        }

        // A press moved past the threshold: a drag, if a source up from the pressed node gives
        // one.
        if ((m_downNode != null) && !m_dragTried
            && ((pointer == PointerType.Mouse) || m_touchDragArmed)
            && (Math.Abs(position.X - m_pressAt.X) + Math.Abs(position.Y - m_pressAt.Y)
                > Dips(m_dragThreshold)))
        {
            if (TryDrag(position, modifiers, pointer))
            {
                return true;
            }
        }

        Node? hit = HitTest(position);
        UpdateHoverPath(hit, position);

        // See the file comment on which node gets the move.
        Node? target = PointerTarget(hit);
        bool used = false;
        if ((target != null) && target.IsTreeEnabled)
        {
            used = target.RouteEvent(new MouseEvent(EventType.MouseMove, target, position,
                MouseButton.Left, modifiers)
            {
                Pointer = pointer,
                PointerId = id,
            });
        }

        return used || IsPointerTaken(hit);
    }

    private bool PointerDown(Float2 position, MouseButton button, uint modifiers,
        PointerType pointer, ulong id)
    {
        NoteInput();

        // A pointer in use: the focus ring hides, shown again by the next key or pad move.
        ApplyInputKind(InputKind.Pointer);

        // The focus's tooltip waits for the keys again.
        m_keysMovedFocus = false;
        m_mousePos = position;

        if (m_dragActive)
        {
            // A second press while dragging: cancelled, the press eaten.
            CancelDrag();
            m_swallowing = true;
            return true;
        }

        // Only a left press, or a finger's, drags.
        m_dragTried = button != MouseButton.Left;
        m_touchDragArmed = false;

        Node? hit = HitTest(position);
        UpdateHoverPath(hit, position);

        // Any press hides a tooltip. See the file comment on the popups.
        ClosePopupsOfKind(PopupKind.Hint, PopupCloseReason.OutsidePress);
        if (DismissOutside(hit))
        {
            m_swallowing = true;
            m_downNode = null;
            return true;
        }

        CountClick(position, button, pointer);
        m_longPressArmed = (pointer == PointerType.Touch) && (hit != null);
        m_pressHeld = 0.0f;
        m_pressAt = position;
        m_downNode = hit;
        m_clickSuppressed = false;
        SetPressPath(hit);

        // Click-to-focus. See the file comment.
        Node? focusable = hit;
        bool keep = false;
        while ((focusable != null) && !(focusable.TabFocusable && focusable.IsTreeEnabled))
        {
            if (focusable.KeepsFocus)
            {
                keep = true;
                break;
            }

            focusable = focusable.Parent;
        }

        if (!keep)
        {
            FocusNode = focusable;
        }

        // A disabled widget still takes the press but is not told.
        bool used = false;
        if ((hit != null) && hit.IsTreeEnabled)
        {
            used = hit.RouteEvent(new MouseEvent(EventType.MouseDown, hit, position, button,
                modifiers)
            {
                ClickCount = m_clickCount,
                Pointer = pointer,
                PointerId = id,
            });
        }

        return used || IsPointerTaken(hit);
    }

    private bool PointerUp(Float2 position, MouseButton button, uint modifiers,
        PointerType pointer, ulong id)
    {
        m_mousePos = position;
        m_longPressArmed = false;

        if (m_swallowing)
        {
            // The end of a press that closed a popup: nothing more of it.
            m_swallowing = false;
            return true;
        }

        // A release while dragging drops on the target, if one takes it, and ends the drag; the
        // press was cancelled when it began.
        if (m_dragActive)
        {
            m_dragModifiers = modifiers;
            QueryDrop(position);
            Drop();
            return true;
        }

        Node? hit = HitTest(position);

        // The captured or pressed node gets the release.
        Node? target = PointerTarget(hit);

        bool used = false;
        if ((target != null) && target.IsTreeEnabled)
        {
            used = target.RouteEvent(new MouseEvent(EventType.MouseUp, target, position, button,
                modifiers)
            {
                ClickCount = m_clickCount,
                Pointer = pointer,
                PointerId = id,
            });
        }

        // A right release asks for a context menu where it was, from the node there up.
        if ((button == MouseButton.Right) && (hit != null) && hit.IsTreeEnabled
            && NavigationDetail.IsInside(hit, m_root))
        {
            used = hit.RouteEvent(new MouseEvent(EventType.ContextMenu, hit, position, button,
                modifiers)
            {
                Pointer = pointer,
            }) || used;
        }

        // A click goes to the common ancestor. See the file comment.
        if ((button == MouseButton.Left) && (m_downNode != null) && (hit != null)
            && !m_clickSuppressed)
        {
            Node? clicked = CommonAncestor(m_downNode, hit);
            if ((clicked != null) && clicked.IsTreeEnabled)
            {
                used = clicked.RouteEvent(new MouseEvent(EventType.MouseClick, clicked, position,
                    button, modifiers)
                {
                    ClickCount = m_clickCount,
                    Pointer = pointer,
                    PointerId = id,
                }) || used;
            }
        }

        m_downNode = null;
        ClearPressPath();
        if (m_captureNode != null)
        {
            // A capture ends with the press, as the DOM's does.
            ReleasePointer(m_captureNode);
        }

        return used || IsPointerTaken(hit);
    }

    /// The node a pointer move or release goes to. See the file comment.
    private Node? PointerTarget(Node? hit) =>
        (m_captureNode != null) ? m_captureNode : ((m_downNode != null) ? m_downNode : hit);

    /// The hover path diffed against the new one. See the file comment.
    private void UpdateHoverPath(Node? hit, Float2 position)
    {
        List<Node> path = [];
        for (Node? n = hit; n != null; n = n.Parent)
        {
            // Root first.
            path.Insert(0, n);
        }

        int common = 0;
        while ((common < m_hoverPath.Count) && (common < path.Count)
            && (m_hoverPath[common] == path[common]))
        {
            common++;
        }

        if ((common == m_hoverPath.Count) && (common == path.Count))
        {
            return;
        }

        // Gathered before any handler runs: an enter or a leave may change the tree.
        List<Node> leaving = [];
        for (int i = m_hoverPath.Count - 1; i >= common; i--)
        {
            leaving.Add(m_hoverPath[i]);
        }

        List<Node> joining = [];
        for (int i = common; i < path.Count; i++)
        {
            joining.Add(path[i]);
        }

        m_hoverPath.Clear();
        m_hoverPath.AddRange(path);
        m_overNode = hit;

        foreach (Node node in leaving)
        {
            node.Hovered = false;
            node.DeliverRouted(new MouseEvent(EventType.MouseLeave, node, position));
        }

        foreach (Node node in joining)
        {
            node.Hovered = true;
            node.DeliverRouted(new MouseEvent(EventType.MouseEnter, node, position));
        }
    }

    /// The pressed node and the nodes holding it read as pressed until the release.
    private void SetPressPath(Node? hit)
    {
        ClearPressPath();
        if ((hit == null) || !hit.IsTreeEnabled)
        {
            return;
        }

        for (Node? n = hit; n != null; n = n.Parent)
        {
            n.Pressed = true;
            m_pressPath.Add(n);
        }
    }

    private void ClosePopupsOfKind(PopupKind kind, PopupCloseReason reason)
    {
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if ((i < m_popups.Count) && (m_popups[i].Options.Kind == kind))
            {
                ClosePopupAt(i, reason);
            }
        }
    }

    /// Closes the auto popups a press at `hit` fell outside of; true when the press is spent on
    /// the closing. See the file comment.
    private bool DismissOutside(Node? hit)
    {
        int inside = -1;
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            Node? popup = m_popups[i].Popup;

            // A popup entry with no node is in none of them, as the Beef's null-ancestor check
            // was: IsInside takes a non-null ancestor here, so the test is made explicit.
            if ((popup != null) && NavigationDetail.IsInside(hit, popup))
            {
                inside = i;
                break;
            }
        }

        bool closed = false;
        for (int i = m_popups.Count - 1; (i >= 0) && (i > inside); i--)
        {
            if (i >= m_popups.Count)
            {
                // Closed with the one holding it.
                continue;
            }

            PopupOptions o = m_popups[i].Options;

            // A modal that is not auto stops the walk: what is under it is inert.
            if (o.Modal && (o.Kind != PopupKind.Auto))
            {
                break;
            }

            if (o.Kind != PopupKind.Auto)
            {
                continue;
            }

            ClosePopupAt(i, PopupCloseReason.OutsidePress);
            closed = true;
        }

        return closed && (inside < 0);
    }
}
