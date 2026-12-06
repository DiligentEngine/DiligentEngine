namespace Diligent.Shell.SDL3;

/// A readable name for a window system.
///
/// For the startup log line. The graphics backend logs which windowing system it made its
/// surface against, and the shell logs which one it created the window on; when a surface
/// fails on a machine nobody can reach, those two lines side by side are what says whether
/// they disagreed.
public static class WindowSystems
{
    public static string Name(WindowSystem system) => system switch
    {
        WindowSystem.Win32 => "Win32",
        WindowSystem.X11 => "X11",
        WindowSystem.Wayland => "Wayland",
        WindowSystem.Cocoa => "Cocoa",
        WindowSystem.Web => "Web",
        WindowSystem.Android => "Android",
        _ => "Unknown",
    };
}
