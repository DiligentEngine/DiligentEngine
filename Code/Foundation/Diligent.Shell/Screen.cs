namespace Diligent.Shell;

/// A screen (a display), in the global frame windows are placed in (IWindow.X/Y, SetPosition).
public struct Screen
{
    /// The platform's, stable while it is connected. 0 is never one.
    public uint Id;

    /// Reported by the window manager that read the screens.
    public string Name;

    /// Its bounds: top left and size.
    public int X;
    public int Y;
    public uint Width;
    public uint Height;

    /// The room windows get: the bounds less the taskbar and panels.
    public int UsableX;
    public int UsableY;
    public uint UsableWidth;
    public uint UsableHeight;

    /// Content scale (logical to physical, 1.0 at 100 percent). The Beef's constructor defaulted
    /// it to 1; `default` here leaves it 0, so a backend sets it with the rest of the screen.
    public float Scale;

    public bool Primary;
}
