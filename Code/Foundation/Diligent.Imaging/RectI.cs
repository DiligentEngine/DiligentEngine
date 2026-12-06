using Diligent.Core;

namespace Diligent.Imaging;

/// An integer rectangle, for a region in pixel space.
[NoAlloc]
public struct RectI
{
    public int X;
    public int Y;
    public int Width;
    public int Height;

    public RectI(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }
}
