namespace Diligent.GUI;

/// How a popup closes (after the web's popover kinds): `Auto` on a press outside it and on `back`
/// (Escape, the pad's East), and when another auto popup that it does not hold opens; `Manual` only
/// from code (a dialog); `Hint` (a tooltip) on any press or key, never closing the others, never
/// taking focus or the pointer.
public enum PopupKind : byte
{
    Auto,
    Manual,
    Hint,
}

/// How a popup opens. A class: it owns what it is told when it closes.
public partial class PopupOptions
{
}

/// A drag's layer in the top layer: the root's size, passing the pointer through, its children
/// (the preview, the hint) each at the point the dispatcher gives it, at its own size.
public partial class DragLayer
{
    private partial struct Placed
    {
    }
}

/// Where a GUI's roots are on the screen, told by a host that places its windows: a drag goes on
/// over another root of the GUI, and one let go over no root ends outside, at a screen point.
/// Points are each root's pointer units (as input arrives).
public interface IRootPlaces
{
}

/// Resolves a sheet over a subtree on demand, supplied by the host that owns the styles. A popup
/// is measured as it opens, so one whose markup was built this frame would otherwise be measured
/// before any style pass had reached it: at the markup's own sizes and with no font, then again
/// once the frame's style pass arrives, opening small in a corner and then resizing in view.
public interface IStylePass
{
}

public partial class EventDispatcher
{
    /// A finger down: its id, where it went down and where it is now (device pixels).
    public partial struct Finger
    {
    }

    private partial class PopupEntry
    {
    }

    // A closed popup playing its exit (LeavesOnClose).
    private partial class LeavingPopup
    {
    }

    // CaptureNextKey's wait.
    private partial class KeyCapture
    {
    }

    private partial struct PanSample
    {
    }
}

/// What EventDispatcher.bf keeps out of the public surface.
internal static partial class EventDispatcherDetail
{
}
