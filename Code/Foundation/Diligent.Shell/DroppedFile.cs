namespace Diligent.Shell;

/// One file dropped onto a window: which window, where in it, and the absolute path.
public sealed class DroppedFile
{
    public uint Window;
    public float X;
    public float Y;
    public string Path = string.Empty;
}
