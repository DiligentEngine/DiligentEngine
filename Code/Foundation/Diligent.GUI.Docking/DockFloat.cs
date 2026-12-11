using System;
using Diligent.Core;

namespace Diligent.GUI;

/// Floats as windows of their own: what a DockArea asks of the host that opens them (a GuiHost's,
/// DockHostWindows). Bounds are in screen units. The host tells the area what the user does to a
/// window: DockArea.NoteWindowBounds, DockArea.CloseFloat.
public interface IDockWindows
{
    /// Opens a window for `surface` showing `content` over all of it, at `bounds` where windows
    /// hold the places given them (else of its size, where the system puts it); false when it
    /// opened none.
    bool Open(DockSurfaceId surface, Node content, Rectangle bounds, string title);

    void Close(DockSurfaceId surface);

    /// Moves and sizes its window (a layout adopted, not the user's move).
    void Place(DockSurfaceId surface, Rectangle bounds);

    void SetTitle(DockSurfaceId surface, string title);

    void Raise(DockSurfaceId surface);

    /// Where `local` (in `node`'s space) is on the screen; false where that is not known
    /// (Wayland).
    bool ToScreen(Node node, Float2 local, out Float2 screen);
}

/// A floating surface's window (`window.dock-float`): its title its panels', its content a
/// DockSpace showing the surface; closing it closes its panels as their policies say.
[GuiReflect]
public partial class DockFloat : Window
{
    // The area that made it (which holds it).
    private readonly DockArea m_area;
    private readonly DockSurfaceId m_surface;
    private readonly DockSpace m_space;

    private bool m_dragging;

    // Where on it the press took it.
    private Float2 m_grab;

    // Where it was (Escape puts it back).
    private Float2 m_dragFrom;

    public DockFloat(DockArea area, DockSurfaceId surface)
    {
        ArgumentNullException.ThrowIfNull(area);

        m_area = area;
        m_surface = surface;

        // Its title bar's press is a dock drag of the whole surface.
        DragHandle bar = TitleBar;
        bar.DragsItself = false;
        bar.SetDragSource(StartTitleDrag);

        // When the drag ends the window may be gone (docked away): its title bar, which the drag
        // holds, says whether it is still in one.
        bar.SetOnDragEnd(result =>
        {
            if (bar.Parent is DockFloat window)
            {
                window.EndTitleDrag(result);
            }
        });

        m_space = new DockSpace();
        m_space.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Percent(100.0f);
            s.Height = LayoutLength.Percent(100.0f);
        });

        Content.AddChild(m_space);
        SetMinSize(new Float2(160.0f, 100.0f));
    }

    public DockSurfaceId Surface => m_surface;

    public DockSpace Space => m_space;

    public DockArea Area => m_area;

    /// Being dragged by its title bar: it follows the pointer, out of hit tests with all it holds
    /// so the targets under it answer (`.dock-dragging`).
    public bool IsBeingDragged => m_dragging;

    /// Its close button's: its panels closed as their policies say.
    public override void RequestClose() => m_area.CloseFloat(m_surface);

    /// While it is dragged, nothing of it is under the pointer: the drop is asked of what is
    /// below.
    public override Node? OverFind(Float2 worldPoint) =>
        m_dragging ? null : base.OverFind(worldPoint);

    // Its title bar's drag: the whole surface, the window following the pointer.
    private bool StartTitleDrag(DragRequest request)
    {
        if (request.FromKeyboard)
        {
            return false;
        }

        request.Payload.Type = Docking.DockSurfaceDragType;
        request.Payload.Value = (ulong)m_surface;
        request.Payload.Label = Title;
        request.Payload.Allowed = Events.DropEffectsMove;

        // The title bar is at the window's top left: the same place.
        m_grab = request.Press;
        m_dragFrom = Position;
        request.Follow = FollowTo;
        return true;
    }

    private void FollowTo(Float2 rootAt)
    {
        if (!m_dragging)
        {
            m_dragging = true;
            AddClass("dock-dragging");
            ToFront();
        }

        Float2 at = m_area.ConvertToNodeSpace(rootAt);
        Position = new Float2(at.X - m_grab.X, at.Y - m_grab.Y);
        m_area.RequestLayout();
    }

    private void EndTitleDrag(DragResult result)
    {
        m_dragging = false;
        RemoveClass("dock-dragging");
        if (result.Cancelled)
        {
            // Escape: put back as it was.
            Position = m_dragFrom;
            m_area.RequestLayout();
        }
        else if (result.Target == null)
        {
            // Let go over nothing (off the area): left there, in reach.
            m_area.NoteArrangedInternal(this);
        }
    }
}
