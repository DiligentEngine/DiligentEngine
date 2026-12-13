using System.Collections.Generic;
using Diligent.Core;

namespace Terrain;

/// The chunk model built for one heightfield: the grid, the tree over it, and the bounds that
/// contain the lot.
public sealed class TerrainChunkCache
{
    public List<TerrainChunk> Chunks { get; } = [];

    public TerrainQuadtree Quadtree { get; } = new TerrainQuadtree();

    public AABB LocalBounds = AABB.Empty();
    public ulong Version;
}
