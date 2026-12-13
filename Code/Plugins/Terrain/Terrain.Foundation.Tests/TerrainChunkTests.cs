using System.Collections.Generic;
using Diligent.Core;
using Diligent.Heightfield;
using Xunit;
using static Diligent.Core.Math;

namespace Terrain.Tests;

/// The chunk grid over a heightfield, and the level of detail chosen per chunk.
public class TerrainChunkTests
{
    [Fact]
    public void ChunksPerSideFollowsTheSizeContract()
    {
        Assert.Equal(1, TerrainChunks.ChunksPerSide(65));
        Assert.Equal(2, TerrainChunks.ChunksPerSide(129));
        Assert.Equal(4, TerrainChunks.ChunksPerSide(257));
        Assert.Equal(3, TerrainChunks.ChunksPerSide(193));
        Assert.Equal(16, TerrainChunks.ChunksPerSide(1025));
    }

    /// An empty grid tiles into nothing, which is what a failed heightfield build leaves.
    [Fact]
    public void AnEmptyGridHasNoChunks()
    {
        Assert.Equal(0, TerrainChunks.ChunksPerSide(0));
        Assert.Equal(0, TerrainChunks.ChunksPerSide(1));

        Heightfield field = new Heightfield();
        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);
        Assert.Empty(chunks);
    }

    [Fact]
    public void ChunksTileTheFootprintAndTakeTheirOwnYRange()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);
        Assert.Equal(4, chunks.Count);

        // Row major: (cx, cz) sits at cz * 2 + cx.
        TerrainChunk west = chunks[0];
        TerrainChunk east = chunks[1];
        Assert.Equal(0, west.ChunkX);
        Assert.Equal(0, west.ChunkZ);
        Assert.Equal(1, east.ChunkX);
        Assert.Equal(64, east.GridX0);
        Assert.Equal(0, east.GridZ0);

        Assert.Equal(-64.0f, west.Bounds.Min.X, 0.01f);
        Assert.Equal(0.0f, west.Bounds.Max.X, 0.01f);
        Assert.Equal(0.0f, east.Bounds.Min.X, 0.01f);
        Assert.Equal(64.0f, east.Bounds.Max.X, 0.01f);

        // The ramp rises along +X, so the west chunk sits below the east one.
        Assert.Equal(0.0f, west.Bounds.Min.Y, 0.01f);
        Assert.True(west.Bounds.Max.Y < east.Bounds.Max.Y);
        Assert.Equal(10.0f, east.Bounds.Max.Y, 0.01f);
    }

    /// Neighbouring chunks SHARE their edge, which is what keeps the surface continuous.
    [Fact]
    public void NeighbouringChunksShareTheirEdge()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);

        Assert.Equal(chunks[0].Bounds.Max.X, chunks[1].Bounds.Min.X, 0.01f);
        Assert.Equal(chunks[0].Bounds.Max.Z, chunks[2].Bounds.Min.Z, 0.01f);
    }

    [Fact]
    public void CloserIsNeverCoarser()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);

        // Descending, with the first at one by convention: level zero is the fallback.
        float[] thresholds = [1.0f, 0.2f, 0.05f];
        Float4x4 identity = Float4x4.Identity();

        uint near = TerrainChunks.SelectChunkLod(chunks[0], identity, LookingDownFrom(50.0f),
            Projection(), thresholds);
        uint far = TerrainChunks.SelectChunkLod(chunks[0], identity, LookingDownFrom(3000.0f),
            Projection(), thresholds);

        Assert.True(near <= far);
        Assert.Equal(0u, near);
        Assert.True(far > 0, "and far covers little");
    }

    [Fact]
    public void TheBatchMatchesThePerChunkCall()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);

        float[] thresholds = [1.0f, 0.2f, 0.05f];
        Float4x4 identity = Float4x4.Identity();
        Float4x4 view = LookingDownFrom(50.0f);

        List<uint> lods = [];
        TerrainChunks.SelectChunkLods(System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(chunks), identity, view, Projection(), thresholds, 0.0f, lods);

        Assert.Equal(chunks.Count, lods.Count);
        for (int i = 0; i < chunks.Count; i++)
        {
            Assert.Equal(TerrainChunks.SelectChunkLod(chunks[i], identity, view, Projection(),
                thresholds), lods[i]);
        }
    }

    /// The bridge to the coverage metric ENCLOSES the chunk's box, or the level chosen would
    /// be for something smaller than the chunk.
    [Fact]
    public void TheBoundingSphereEnclosesTheChunk()
    {
        Heightfield field = MakeRampX();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);

        BoundingSphere sphere = TerrainChunks.ChunkBoundingSphere(chunks[0]);
        Assert.Equal(chunks[0].Bounds.Center().X, sphere.Center.X, 0.01f);
        Assert.True(sphere.Radius >= Length(chunks[0].Bounds.Extents()) - 0.001f);
    }

    /// A 129 grid, which is two chunks a side, over a 128 by 128 world, rising along +X.
    private static Heightfield MakeRampX()
    {
        Heightfield field = new Heightfield(129, new Float2(128.0f, 128.0f), 0.0f, 10.0f);
        for (int z = 0; z < 129; z++)
        {
            for (int x = 0; x < 129; x++)
            {
                field.SetSample(x, z, (ushort)(x / 128.0f * 65535.0f));
            }
        }

        return field;
    }

    private static Float4x4 Projection() =>
        Float4x4.PerspectiveFovRH(1.0f, 1.0f, 1.0f, 5000.0f);

    private static Float4x4 LookingDownFrom(float height) =>
        Float4x4.LookAtRH(new Float3(0.0f, height, 0.1f), new Float3(0.0f, 0.0f, 0.0f),
            new Float3(0.0f, 0.0f, 1.0f));
}
