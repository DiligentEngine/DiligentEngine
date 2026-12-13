using Diligent.Core;

namespace Terrain;

/// One quadtree node over the chunk grid.
///
/// Deliberately a PLAIN VALUE with no references out. The render extraction snapshots the
/// node array into its frame arena, because a pointer to the tree is only as stable as its
/// owner and owners do mutate mid frame; a node that referred back to anything would make
/// that snapshot a lie. Its four child slots are an inline buffer, which is what keeps the
/// node a value: a C# array field would put them on the heap and share them between copies.
public struct TerrainQuadtreeNode
{
    public AABB Bounds = AABB.Empty();

    /// At or above zero for a leaf, which is one chunk.
    public int ChunkIndex = -1;
    public int ChildCount;
    public Buffer4<int> Children;

    public TerrainQuadtreeNode()
    {
        Children[0] = -1;
        Children[1] = -1;
        Children[2] = -1;
        Children[3] = -1;
    }

    public bool IsLeaf => ChunkIndex >= 0;
}
