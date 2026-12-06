namespace Diligent.Shell;

public enum WindowEventType : byte
{
    Resized,

    /// By the user or the system: X, Y the new top left in screen coordinates.
    Moved,

    FocusGained,
    FocusLost,
    CloseRequested,

    /// The window system wants a frame drawn (SDL's exposed): an app that skips idle frames draws
    /// one anyway. On Wayland a window's new state (focus, size, tiling) takes effect only when
    /// the app commits a frame; left idle, the decorations' resize edges cover the content and the
    /// pointer never reaches it.
    Exposed,
}
