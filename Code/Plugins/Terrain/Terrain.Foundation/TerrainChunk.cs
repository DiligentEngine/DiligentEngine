using Diligent.Core;

namespace Terrain;

/// One terrain chunk: where it sits in the chunk grid, which block of samples it covers, and
/// its LOCAL space bounds. The renderer and the physics apply the entity's transform.
public struct TerrainChunk
{
    public int ChunkX;
    public int ChunkZ;

    /// The sample grid origin: the chunk covers 64 quads from here in both directions.
    public int GridX0;
    public int GridZ0;
    public AABB Bounds = AABB.Empty();

    /// A cut sample somewhere in this chunk's block, its edges shared with the neighbours:
    /// the chunk then draws its OWN index buffers rather than the shared grid's.
    public bool HasHoles;

    /// EVERY sample cut, so the chunk has no surface at all and is not drawn.
    public bool AllCut;

    public TerrainChunk()
    {
    }
}
