namespace Terrain;

/// One chunk to draw this frame: which chunk, and the level of detail whose index buffer to
/// bind for it.
public struct ChunkDraw
{
    public int ChunkIndex;
    public uint Lod;

    public ChunkDraw()
    {
    }

    public ChunkDraw(int chunkIndex, uint lod)
    {
        ChunkIndex = chunkIndex;
        Lod = lod;
    }
}
