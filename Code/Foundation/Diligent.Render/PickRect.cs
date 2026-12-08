namespace Diligent.Render;

/// A rect in VIEW pixels: viewport relative, y down, row nought the top, like the pointer.
public struct PickRect
{
    public int X = 0;
    public int Y = 0;
    public uint Width = 1;
    public uint Height = 1;

    public PickRect()
    {
    }

    public PickRect(int x, int y, uint width, uint height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }
}
