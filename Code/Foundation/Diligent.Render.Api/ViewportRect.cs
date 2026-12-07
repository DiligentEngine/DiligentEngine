namespace Diligent.Render;

/// A sub rectangle of a render target, in pixels. A width of zero means the whole target.
public struct ViewportRect
{
    public int X;
    public int Y;
    public uint Width;
    public uint Height;

    public ViewportRect()
    {
    }

    public ViewportRect(int x, int y, uint width, uint height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public readonly bool IsFullTarget => Width == 0;
}
