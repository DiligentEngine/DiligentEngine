using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Terrain;

/// A quadtree over the chunk grid, for hierarchical frustum culling.
///
/// Leaves are single chunks and internal nodes carry the union of their children's bounds,
/// so a node the frustum misses prunes its whole subtree. Works for ANY grid side, splitting
/// unevenly when a side is odd.
public sealed class TerrainQuadtree
{
    private readonly List<TerrainQuadtreeNode> m_nodes = [];

    /// BORROWED for the build only: nothing here holds it afterwards. A span cannot live in a
    /// field, so the build passes the chunks down instead.
    private int m_side;

    public bool IsEmpty => m_nodes.Count == 0;

    public int NodeCount => m_nodes.Count;

    /// The flat node storage, the root being index zero.
    ///
    /// SNAPSHOT FRIENDLY: a copy of this span culls identically through CullNodes, with no
    /// reference back to this object or to the chunks it was built from.
    public ReadOnlySpan<TerrainQuadtreeNode> Nodes => CollectionsMarshal.AsSpan(m_nodes);

    /// Culling over a BARE node span, which is the form the renderer uses against its frame
    /// arena copy: no live tree is dereferenced at draw time.
    public static void CullNodes(ReadOnlySpan<TerrainQuadtreeNode> nodes,
        in BoundingFrustum frustum, List<int> outVisible)
    {
        ArgumentNullException.ThrowIfNull(outVisible);

        outVisible.Clear();
        if (!nodes.IsEmpty)
        {
            CullNodeIn(nodes, 0, frustum, outVisible);
        }
    }

    public void Build(ReadOnlySpan<TerrainChunk> chunks, int chunksPerSide)
    {
        m_nodes.Clear();
        m_side = chunksPerSide;

        if ((chunksPerSide > 0) && (chunks.Length >= chunksPerSide * chunksPerSide))
        {
            _ = BuildNode(chunks, 0, chunksPerSide, 0, chunksPerSide);
        }
    }

    /// The indices of the chunks whose bounds the frustum does not miss.
    public void Cull(in BoundingFrustum frustum, List<int> outVisible) =>
        CullNodes(Nodes, frustum, outVisible);

    private static void CullNodeIn(ReadOnlySpan<TerrainQuadtreeNode> nodes, int nodeIndex,
        in BoundingFrustum frustum, List<int> outVisible)
    {
        TerrainQuadtreeNode node = nodes[nodeIndex];
        if (Contains(frustum, node.Bounds) == ContainmentType.Disjoint)
        {
            return;
        }

        if (node.IsLeaf)
        {
            outVisible.Add(node.ChunkIndex);
            return;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            CullNodeIn(nodes, node.Children[i], frustum, outVisible);
        }
    }

    /// Builds over the chunk rectangle, upper bounds exclusive, and answers the node's index.
    private int BuildNode(ReadOnlySpan<TerrainChunk> chunks, int x0, int x1, int z0, int z1)
    {
        int nodeIndex = m_nodes.Count;
        m_nodes.Add(new TerrainQuadtreeNode());

        if (((x1 - x0) == 1) && ((z1 - z0) == 1))
        {
            int chunkIndex = (z0 * m_side) + x0;
            TerrainQuadtreeNode leaf = m_nodes[nodeIndex];
            leaf.ChunkIndex = chunkIndex;
            leaf.Bounds = chunks[chunkIndex].Bounds;
            m_nodes[nodeIndex] = leaf;
            return nodeIndex;
        }

        // A side of one does not split, which is what makes an odd grid work.
        int xm = ((x1 - x0) > 1) ? ((x0 + x1) / 2) : x1;
        int zm = ((z1 - z0) > 1) ? ((z0 + z1) / 2) : z1;
        int[] xEdges = [x0, xm, x1];
        int[] zEdges = [z0, zm, z1];
        int xCount = ((x1 - x0) > 1) ? 2 : 1;
        int zCount = ((z1 - z0) > 1) ? 2 : 1;

        AABB bounds = AABB.Empty();
        int childCount = 0;
        for (int zi = 0; zi < zCount; zi++)
        {
            for (int xi = 0; xi < xCount; xi++)
            {
                int child = BuildNode(chunks, xEdges[xi], xEdges[xi + 1], zEdges[zi],
                    zEdges[zi + 1]);

                // Read back after the recursion: a child's build appended to the same list,
                // and this node is a VALUE in it, so the copy taken before would be stale.
                TerrainQuadtreeNode node = m_nodes[nodeIndex];
                node.Children[childCount++] = child;
                m_nodes[nodeIndex] = node;
                bounds = Merge(bounds, m_nodes[child].Bounds);
            }
        }

        TerrainQuadtreeNode built = m_nodes[nodeIndex];
        built.ChildCount = childCount;
        built.Bounds = bounds;
        m_nodes[nodeIndex] = built;
        return nodeIndex;
    }
}
