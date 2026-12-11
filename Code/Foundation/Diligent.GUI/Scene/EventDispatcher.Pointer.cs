using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// Cancelling a press, and the wheel.
//
// A CANCELLED PRESS IS NOT A RELEASE. Three things take a press away without completing it: a
// drag starting from it, a long press that opened a context menu, and the host telling the GUI
// the pointer was taken. In each case the pressed node hears PointerCancel and NO release or
// click follows, which is what lets a button un-press itself without acting.
//
// THE PRESSED NODE IS CLEARED BEFORE IT IS TOLD, so a handler that asks what is pressed during
// PointerCancel sees nothing pressed, which matches what the web does for pointercancel.
//
// A DISABLED CONTROL TAKES NO WHEEL BUT DOES NOT STOP ONE. The wheel starts at the nearest
// ENABLED node up from the hit, so a list of cards with some disabled still scrolls. That is a
// different rule from a press, which a disabled control simply swallows.
//
// HOLD AND LET ARE GONE. The Beef had two one-line helpers whose whole bodies were AddRef and
// ReleaseRef, used to keep a node alive across a route because a handler might remove it and
// IsPointerTaken reads it afterwards. The collector keeps it; the local variable is the hold.

public partial class EventDispatcher
{
    /// Takes the press away without completing it: the pressed node hears PointerCancel, and no
    /// release or click follows.
    public void CancelPointer()
    {
        Node? pressed = m_downNode;
        m_downNode = null;
        ClearPressPath();

        if ((pressed != null) && pressed.IsTreeEnabled)
        {
            MouseEvent e = new MouseEvent(EventType.PointerCancel, pressed, m_mousePos)
            {
                Pointer = m_touchActive ? PointerType.Touch : PointerType.Mouse,
                PointerId = m_touchActive ? m_touchFinger : 0,
            };
            pressed.RouteEvent(e);
        }

        if (m_captureNode != null)
        {
            ReleasePointer(m_captureNode);
        }
    }

    public bool InjectMouseWheel(Float2 position, Float2 delta, uint modifiers = 0)
    {
        Node? hit = HitTest(position);

        // Up from the node under the pointer: a scroller takes it, and one at its end leaves it
        // to the one around it. See the file comment on disabled controls.
        while ((hit != null) && !hit.IsTreeEnabled)
        {
            hit = hit.Parent;
        }

        bool used = false;
        if (hit != null)
        {
            WheelEvent e = new WheelEvent(hit, position, delta, modifiers);
            used = hit.RouteEvent(e);
        }

        return used || IsPointerTaken(hit);
    }

    /// Clears the press state from every node of the press path and empties it.
    ///
    /// THE PATH IS COPIED FIRST and emptied before the nodes are told, because clearing Pressed
    /// marks a node for restyle, which may run a handler that reads the path.
    private void ClearPressPath()
    {
        List<Node> path = [.. m_pressPath];
        m_pressPath.Clear();
        foreach (Node n in path)
        {
            n.Pressed = false;
        }
    }
}
