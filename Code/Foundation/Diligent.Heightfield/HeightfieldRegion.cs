namespace Diligent.Heightfield;

/// The INCLUSIVE grid rectangle a brush touched.
///
/// What a stroke's undo snapshots and what the renderer's re-upload can be bounded to. Empty when
/// nothing was in range, which is how a brush off the side of the grid reports that it did
/// nothing.
public struct HeightfieldRegion
{
    public int MinX = int.MaxValue;
    public int MinZ = int.MaxValue;
    public int MaxX = -1;
    public int MaxZ = -1;

    public HeightfieldRegion()
    {
    }

    public bool IsEmpty => (MaxX < MinX) || (MaxZ < MinZ);

    public int Width => IsEmpty ? 0 : (MaxX - MinX + 1);

    public int Height => IsEmpty ? 0 : (MaxZ - MinZ + 1);

    public void Add(int gx, int gz)
    {
        MinX = (gx < MinX) ? gx : MinX;
        MinZ = (gz < MinZ) ? gz : MinZ;
        MaxX = (gx > MaxX) ? gx : MaxX;
        MaxZ = (gz > MaxZ) ? gz : MaxZ;
    }
}
