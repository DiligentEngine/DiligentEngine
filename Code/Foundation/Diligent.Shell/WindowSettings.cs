namespace Diligent.Shell;

/// What to create a window as.
///
/// The Beef's field initialisers ran for `WindowSettings()` and not for `default`, and C# is the
/// same, so Create() is the way to the defaults the Beef wrote: a defaulted struct here is a
/// zero sized, non resizable window, which nothing wants.
public struct WindowSettings
{
    public string Title;
    public uint Width;
    public uint Height;

    /// When false the backend places the window itself, centred, which is what a single window
    /// application wants. A floating or dockable window sets a position.
    public bool Positioned;
    public int X;
    public int Y;

    public bool Resizable;
    public bool Borderless;

    /// Windowed, exclusive or desktop fullscreen. A backend without fullscreen ignores it.
    public WindowFullscreen Fullscreen;

    /// Created hidden, shown by IWindow.Show: an application that is not ready to draw (the
    /// editor while it starts, a splash on screen) keeps its window out of sight until it is.
    public bool Hidden;

    /// A window drawn on the CPU (IWindow.PresentPixels) rather than by the GPU: a splash shown
    /// before there is a graphics device. Not for a window a swapchain presents to.
    public bool SoftwareSurface;

    /// The application draws an IME's composition text itself (TextEditing events), in place in
    /// its text field, rather than the platform's own box. Read when the shell starts, from the
    /// first window's settings; a backend without IMEs ignores it.
    public bool DrawsTextComposition;

    /// The Beef's defaults: a resizable 1280 by 720 window titled Shell.
    public static WindowSettings Create() => new WindowSettings
    {
        Title = "Shell",
        Width = 1280,
        Height = 720,
        Resizable = true,
    };
}
