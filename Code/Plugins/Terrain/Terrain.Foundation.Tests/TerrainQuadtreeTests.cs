using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Heightfield;
using Xunit;

namespace Terrain.Tests;

/// The quadtree over the chunk grid, and the draw list the renderer extracts from it.
public class TerrainQuadtreeTests
{
    [Fact]
    public void TheTreeCoversTheChunkGrid()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        Assert.False(tree.IsEmpty);
        Assert.Equal(5, tree.NodeCount);
    }

    /// A single chunk grid is a tree of ONE node, which is itself a leaf.
    [Fact]
    public void ASingleChunkGridIsOneLeaf()
    {
        Heightfield field = MakeRampX(65);

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        Assert.Equal(1, tree.NodeCount);
        Assert.True(tree.Nodes[0].IsLeaf);
        Assert.Equal(0, tree.Nodes[0].ChunkIndex);
    }

    /// An ODD side splits unevenly rather than refusing to build, so a heightfield of 193
    /// tiles as happily as one of 257.
    [Fact]
    public void AnOddSidedGridStillBuilds()
    {
        Heightfield field = MakeRampX(193);

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);
        Assert.Equal(9, chunks.Count);
        Assert.False(tree.IsEmpty);

        // Every chunk is still reachable, which is what an uneven split has to preserve.
        List<int> visible = [];
        tree.Cull(Everything(), visible);
        Assert.Equal(9, visible.Count);
    }

    /// An empty grid builds an empty tree rather than a root over nothing.
    [Fact]
    public void AnEmptyGridBuildsNoTree()
    {
        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        tree.Build(CollectionsMarshal.AsSpan(chunks), 0);

        Assert.True(tree.IsEmpty);
        Assert.Equal(0, tree.NodeCount);

        List<int> visible = [];
        tree.Cull(Everything(), visible);
        Assert.Empty(visible);
    }

    [Fact]
    public void CullingKeepsWhatTheFrustumSeesAndDropsTheRest()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        List<int> visible = [];
        tree.Cull(new BoundingFrustum(LookingDown() * Projection()), visible);
        Assert.Equal(4, visible.Count);

        tree.Cull(new BoundingFrustum(LookingAway() * Projection()), visible);
        Assert.Empty(visible);
    }

    /// The nodes cull identically through a COPY, which is what lets the renderer snapshot
    /// them into its frame arena instead of dereferencing a tree whose owner may have moved
    /// on mid frame.
    [Fact]
    public void ACopyOfTheNodesCullsIdentically()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        TerrainQuadtreeNode[] snapshot = tree.Nodes.ToArray();

        BoundingFrustum frustum = new BoundingFrustum(LookingDown() * Projection());
        List<int> fromTree = [];
        tree.Cull(frustum, fromTree);

        List<int> fromCopy = [];
        TerrainQuadtree.CullNodes(snapshot, frustum, fromCopy);

        Assert.Equal(fromTree.Count, fromCopy.Count);
        for (int i = 0; i < fromTree.Count; i++)
        {
            Assert.Equal(fromTree[i], fromCopy[i]);
        }
    }

    [Fact]
    public void ExtractingGivesACulledAndLevelledDrawList()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        float[] thresholds = [1.0f, 0.2f, 0.05f];
        Float4x4 identity = Float4x4.Identity();
        List<ChunkDraw> draws = [];

        Float4x4 view = LookingDown();
        TerrainChunks.ExtractVisibleChunkDraws(tree, CollectionsMarshal.AsSpan(chunks), identity,
            view, Projection(), new BoundingFrustum(view * Projection()), thresholds, 0.0f,
            draws);

        Assert.Equal(4, draws.Count);
        foreach (ChunkDraw draw in draws)
        {
            Assert.True((draw.ChunkIndex >= 0) && (draw.ChunkIndex < 4));
            Assert.True(draw.Lod <= 3, "within the thresholds it was given");
            Assert.Equal(TerrainChunks.SelectChunkLod(chunks[draw.ChunkIndex], identity, view,
                Projection(), thresholds), draw.Lod);
        }
    }

    [Fact]
    public void ExtractingSomethingOffScreenDrawsNothing()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        float[] thresholds = [1.0f, 0.2f, 0.05f];
        Float4x4 view = LookingAway();
        List<ChunkDraw> draws = [];

        TerrainChunks.ExtractVisibleChunkDraws(tree, CollectionsMarshal.AsSpan(chunks),
            Float4x4.Identity(), view, Projection(),
            new BoundingFrustum(view * Projection()), thresholds, 0.0f, draws);
        Assert.Empty(draws);
    }

    /// Extraction over a bare node span is the same as over the tree, which is the form the
    /// renderer actually calls.
    [Fact]
    public void ExtractingOverASnapshotMatchesTheTree()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainQuadtree tree = new TerrainQuadtree();
        BuildOver(field, chunks, tree);

        TerrainQuadtreeNode[] snapshot = tree.Nodes.ToArray();

        float[] thresholds = [1.0f, 0.2f, 0.05f];
        Float4x4 identity = Float4x4.Identity();
        Float4x4 view = LookingDown();
        BoundingFrustum frustum = new BoundingFrustum(view * Projection());

        List<ChunkDraw> fromTree = [];
        TerrainChunks.ExtractVisibleChunkDraws(tree, CollectionsMarshal.AsSpan(chunks), identity,
            view, Projection(), frustum, thresholds, 0.0f, fromTree);

        List<ChunkDraw> fromSnapshot = [];
        TerrainChunks.ExtractVisibleChunkDraws(snapshot, CollectionsMarshal.AsSpan(chunks),
            identity, view, Projection(), frustum, thresholds, 0.0f, fromSnapshot);

        Assert.Equal(fromTree.Count, fromSnapshot.Count);
        for (int i = 0; i < fromTree.Count; i++)
        {
            Assert.Equal(fromTree[i].ChunkIndex, fromSnapshot[i].ChunkIndex);
            Assert.Equal(fromTree[i].Lod, fromSnapshot[i].Lod);
        }
    }

    [Fact]
    public void ASplatLayerTilesOnceByDefault()
    {
        SplatLayer layer = new SplatLayer();
        Assert.Equal(1.0f, layer.TileScale);
    }

    /// A 129 grid, two chunks a side, over a 128 by 128 world, rising along +X.
    private static Heightfield MakeRampX(int size = 129)
    {
        Heightfield field = new Heightfield(size, new Float2(size - 1, size - 1), 0.0f, 10.0f);
        for (int z = 0; z < size; z++)
        {
            for (int x = 0; x < size; x++)
            {
                field.SetSample(x, z, (ushort)((float)x / (size - 1) * 65535.0f));
            }
        }

        return field;
    }

    private static Float4x4 Projection() =>
        Float4x4.PerspectiveFovRH(1.2f, 1.0f, 1.0f, 5000.0f);

    /// Directly above the terrain, looking down at it.
    private static Float4x4 LookingDown() =>
        Float4x4.LookAtRH(new Float3(0.0f, 300.0f, 0.1f), new Float3(0.0f, 0.0f, 0.0f),
            new Float3(0.0f, 0.0f, 1.0f));

    /// Far off to one side, looking further away from the terrain.
    private static Float4x4 LookingAway() =>
        Float4x4.LookAtRH(new Float3(5000.0f, 100.0f, 0.0f), new Float3(6000.0f, 100.0f, 0.0f),
            new Float3(0.0f, 1.0f, 0.0f));

    /// A frustum that contains the whole world, so culling drops nothing.
    private static BoundingFrustum Everything() =>
        new BoundingFrustum(
            Float4x4.LookAtRH(new Float3(0.0f, 5000.0f, 0.1f), new Float3(0.0f, 0.0f, 0.0f),
                new Float3(0.0f, 0.0f, 1.0f))
            * Float4x4.PerspectiveFovRH(2.0f, 1.0f, 1.0f, 20000.0f));

    private static void BuildOver(Heightfield field, List<TerrainChunk> outChunks,
        TerrainQuadtree tree)
    {
        TerrainChunks.BuildChunks(field, outChunks);
        tree.Build(CollectionsMarshal.AsSpan(outChunks),
            TerrainChunks.ChunksPerSide(field.Size));
    }
}
