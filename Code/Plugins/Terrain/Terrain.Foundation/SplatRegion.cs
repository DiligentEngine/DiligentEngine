namespace Terrain;

/// The INCLUSIVE texel rectangle a paint touched.
///
/// What a stroke's undo snapshots, and what the GPU re-upload can be bounded to. Empty when
/// nothing was in range.
public struct SplatRegion
{
    public int MinX = int.MaxValue;
    public int MinY = int.MaxValue;
    public int MaxX = -1;
    public int MaxY = -1;

    public SplatRegion()
    {
    }

    public bool IsEmpty => (MaxX < MinX) || (MaxY < MinY);

    public int Width => IsEmpty ? 0 : (MaxX - MinX + 1);

    public int Height => IsEmpty ? 0 : (MaxY - MinY + 1);

    public void Add(int x, int y)
    {
        MinX = (x < MinX) ? x : MinX;
        MinY = (y < MinY) ? y : MinY;
        MaxX = (x > MaxX) ? x : MaxX;
        MaxY = (y > MaxY) ? y : MaxY;
    }
}
