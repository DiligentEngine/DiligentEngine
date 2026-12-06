namespace Diligent.Shell;

/// How a window takes the screen.
public enum WindowFullscreen : byte
{
    /// A window of its own size.
    None,

    /// Exclusive fullscreen, the display switched to the closest mode to the window's size.
    Exclusive,

    /// A borderless window over the whole display at the display's own mode.
    Desktop,
}
