using Diligent.Core;

namespace Diligent.GUI;

// Pointer capture, the clock, and the look the pointer takes.
//
// THE CURSOR IS READ FROM WHICHEVER NODE HAS THE STRONGEST CLAIM, in this order: the captured
// node while one holds the pointer, so a drag keeps its look wherever it goes; else the pressed
// node, so a press that slides off its widget keeps that widget's cursor; else whatever the
// pointer is over. Then the walk goes up from there to the first node that sets one.
//
// A SCROLL BAR IS NOT ITS CONTENT, which is the one special case in that walk: the pointer over a
// scroller's bars reads Default rather than the content's cursor, so a code editor's text cursor
// does not follow onto its scroll bar.

public partial class EventDispatcher
{
    /// Ends what this dispatcher owns, which is the drag layer of a drag still in the air. Its
    /// root calls it; a finished drag has already disposed its own layer.
    public void Dispose()
    {
        Dispose(true);
        System.GC.SuppressFinalize(this);
    }

    /// What a derived dispatcher adds to that. Always call the base.
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        m_dragLayer?.Dispose();
        m_dragLayer = null;
    }

    /// Seconds of its clock, which Tick advances: what click counting and type-ahead read.
    public float Time => m_time;

    public Node? PointerCapture => m_captureNode;

    /// The pointer's look now. The host shows it.
    public Cursor Cursor
    {
        get
        {
            if (m_dragActive)
            {
                // A drag shows what a drop would do.
                return m_dropEffect switch
                {
                    DropEffect.Copy => Cursor.Copy,
                    DropEffect.Link => Cursor.Alias,
                    DropEffect.Move => Cursor.Move,
                    _ => Cursor.NoDrop,
                };
            }

            if (m_inputKind == InputKind.Pad)
            {
                // A pad in use: the pointer is not.
                return Cursor.None;
            }

            Node? from = m_captureNode ?? m_downNode ?? m_overNode;
            for (Node? n = from; n != null; n = n.Parent)
            {
                if (n.IsPointerOnBars)
                {
                    // A scroll bar is not its content, such as a code editor's text.
                    return Cursor.Default;
                }

                Cursor cursor = n.CursorNow;
                if (cursor != Cursor.Auto)
                {
                    return cursor;
                }
            }

            return Cursor.Default;
        }
    }

    /// Sends the pointer's moves and its release to `node` wherever the pointer goes, until
    /// released or the press ends; a press captures the pressed node on its own. A node that
    /// loses the capture, by release, by another taking it, or by leaving the tree, is told.
    public void CapturePointer(Node node)
    {
        if (m_captureNode == node)
        {
            return;
        }

        Node? previous = m_captureNode;
        m_captureNode = node;
        if (previous != null)
        {
            SendCaptureLost(previous);
        }
    }

    public void ReleasePointer(Node node)
    {
        if (m_captureNode != node)
        {
            return;
        }

        m_captureNode = null;
        SendCaptureLost(node);
    }

    /// Whether a pointer at `position`, in device pixels, is over the GUI: over a node that takes
    /// the pointer, not only over a layout container. A game host asks before treating a click as
    /// its own.
    public bool IsPointerOver(Float2 position) => IsPointerTaken(HitTest(position));

    /// What the pointer at `position` reaches, as input finds it: an open popup's first, such as
    /// a menu or a dialog, then the root's. Null under a modal popup, where everything is inert.
    public Node? NodeAt(Float2 position) => HitTest(position);

    private static void SendCaptureLost(Node node)
    {
        Event e = new Event(EventType.PointerCaptureLost, node);
        node.DeliverRouted(e);
    }
}
