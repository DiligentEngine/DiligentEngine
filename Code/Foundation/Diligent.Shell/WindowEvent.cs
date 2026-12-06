namespace Diligent.Shell;

/// Something that happened to a window during the last event pump.
///
/// Delivered as a per frame QUEUE rather than a callback, matching the pull based model everywhere
/// else in the shell: the consumer drains it each frame and reacts, which keeps the lifetime of
/// the reacting code out of the backend's hands.
public struct WindowEvent
{
    /// Resized is 0, so a defaulted event is the Beef's defaulted event.
    public WindowEventType Type;

    public uint WindowId;

    /// For Resized.
    public uint Width;
    public uint Height;

    /// For Moved.
    public int X;
    public int Y;
}
