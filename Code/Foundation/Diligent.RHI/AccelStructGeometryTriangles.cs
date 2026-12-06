namespace Diligent.RHI;

/// Triangle geometry for a bottom level build.
public struct AccelStructGeometryTriangles
{
    public BufferHandle VertexBuffer = BufferHandle.Invalid;
    public ulong VertexOffset = 0;
    public uint VertexCount = 0;
    public uint VertexStride = 0;
    public VertexFormat VertexFormat = VertexFormat.Float32x3;

    /// Optional. Without it the vertices are taken as an unindexed triangle list.
    public BufferHandle IndexBuffer = BufferHandle.Invalid;

    public ulong IndexOffset = 0;
    public uint IndexCount = 0;
    public IndexFormat IndexFormat = IndexFormat.UInt32;

    /// An optional transform applied at build time, which bakes an instance's placement into the
    /// structure rather than carrying it on a top level instance.
    public BufferHandle TransformBuffer = BufferHandle.Invalid;

    public ulong TransformOffset = 0;
    public GeometryFlags Flags = GeometryFlags.Opaque;

    public AccelStructGeometryTriangles()
    {
    }
}
