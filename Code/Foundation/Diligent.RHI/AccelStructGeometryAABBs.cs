namespace Diligent.RHI;

/// Bounding box geometry for a procedural bottom level build, where an intersection shader
/// decides what is actually inside each box.
public struct AccelStructGeometryAABBs
{
    public BufferHandle AabbBuffer = BufferHandle.Invalid;
    public ulong Offset = 0;
    public uint Count = 0;

    /// Twenty four bytes, being six floats: the minimum and maximum corners.
    public uint Stride = 24;

    public GeometryFlags Flags = GeometryFlags.Opaque;

    public AccelStructGeometryAABBs()
    {
    }
}
