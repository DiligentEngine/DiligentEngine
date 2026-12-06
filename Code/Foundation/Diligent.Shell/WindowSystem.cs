namespace Diligent.Shell;

/// Which windowing system a native handle belongs to, which is what says how to read it.
public enum WindowSystem : byte
{
    Unknown,
    Win32,
    X11,
    Wayland,
    Cocoa,
    Web,

    /// An Android app's ANativeWindow (no display handle).
    Android,
}
