using System.Collections.Generic;
using Diligent.Core;
using Diligent.Heightfield;
using Xunit;

namespace Terrain.Tests;

/// The holed chunk's own index buffers: a quad whose sample block holds a cut sample goes, and
/// so does the skirt segment riding on it.
public class TerrainHoleIndexTests
{
    [Fact]
    public void ASolidChunkBuildsExactlyTheSharedGrid()
    {
        Heightfield field = MakeGrid();

        List<uint> shared = [];
        TerrainMesh.BuildChunkGridIndices(0, shared);

        List<uint> holed = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, holed, out uint surface);

        Assert.Equal(shared.Count, holed.Count);
        Assert.Equal(TerrainMesh.ChunkLodSurfaceIndexCount(0), surface);
        for (int i = 0; i < shared.Count; i++)
        {
            Assert.Equal(shared[i], holed[i]);
        }
    }

    [Fact]
    public void OneCutSampleDropsTheQuadsAroundItAtEveryLevel()
    {
        Heightfield field = MakeGrid();

        // A sample in the chunk's interior: the four quads that share it go.
        field.SetHole(10, 10, true);

        List<uint> indices = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, indices, out uint surface);
        Assert.Equal(TerrainMesh.ChunkLodSurfaceIndexCount(0) - (4 * 6), surface);

        // At a coarser level the quad is bigger, so ONE quad covers the cut sample and goes:
        // a hole never shrinks with distance.
        List<uint> coarse = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 2, coarse, out uint coarseSurface);
        Assert.True(coarseSurface < TerrainMesh.ChunkLodSurfaceIndexCount(2));
        Assert.True(coarseSurface > 0, "the rest of the chunk still draws");
    }

    [Fact]
    public void AnEdgeCutTakesItsSkirtSegmentWithIt()
    {
        Heightfield field = MakeGrid();

        List<uint> solid = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, solid, out uint solidSurface);
        uint solidSkirt = (uint)solid.Count - solidSurface;
        Assert.True(solidSkirt > 0);

        // A sample on the z nought edge: its quads go, and so does the skirt wall beneath
        // them, since a wall hanging under a cut rim is exactly what a player sees through.
        field.SetHole(4, 0, true);
        List<uint> cut = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, cut, out uint cutSurface);
        uint cutSkirt = (uint)cut.Count - cutSurface;
        Assert.True(cutSurface < solidSurface);
        Assert.True(cutSkirt < solidSkirt, "the skirt segment rode on the quad that went");
    }

    [Fact]
    public void AChunkCutEverywhereBuildsNothingAndTheChunkSaysSo()
    {
        Heightfield field = MakeGrid();
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                field.SetHole(x, z, true);
            }
        }

        List<uint> indices = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, indices, out uint surface);
        Assert.Empty(indices);
        Assert.Equal(0u, surface);

        // And the chunk itself carries both flags, so the renderer skips it without looking.
        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);
        Assert.Single(chunks);
        Assert.True(chunks[0].HasHoles);
        Assert.True(chunks[0].AllCut);
    }

    [Fact]
    public void AChunkWithNoCutSampleCarriesNeitherFlag()
    {
        Heightfield field = MakeGrid();

        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(field, chunks);
        Assert.False(chunks[0].HasHoles);
        Assert.False(chunks[0].AllCut);

        field.SetHole(32, 32, true);
        TerrainChunks.BuildChunks(field, chunks);
        Assert.True(chunks[0].HasHoles);
        Assert.False(chunks[0].AllCut, "one cut sample is not a cut chunk");
    }

    [Fact]
    public void TheRenderRuleKeepsAQuadWhileOneSampleIsSolid()
    {
        Heightfield field = MakeGrid();

        // One cut sample touches four quads at the finest level. The strict rule drops all
        // four; the draw rule drops none, no quad being cut at every corner, and the mask
        // shapes the rim inside them.
        field.SetHole(10, 10, true);
        List<uint> strict = [];
        List<uint> render = [];
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, strict, out uint strictSurface, true);
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, render, out uint renderSurface, false);
        Assert.Equal((uint)((64 * 64) - 4) * 6, strictSurface);
        Assert.Equal(64u * 64u * 6u, renderSurface);
        Assert.Equal(strict.Count + (4 * 6), render.Count);

        // A whole three by three block cut: now four quads ARE cut at every corner, and the
        // draw rule drops exactly those.
        for (int z = 20; z <= 22; z++)
        {
            for (int x = 20; x <= 22; x++)
            {
                field.SetHole(x, z, true);
            }
        }

        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, 0, render, out uint blockSurface, false);
        Assert.Equal((uint)((64 * 64) - 4) * 6, blockSurface);

        // At the coarsest level the single quad spans every sample: the draw rule keeps it,
        // most of it being solid, and the strict rule drops it for the one cut.
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, TerrainMesh.MaxChunkLod, render,
            out uint coarseRender, false);
        Assert.Equal(6u, coarseRender);
        TerrainMesh.BuildHoledChunkIndices(field, 0, 0, TerrainMesh.MaxChunkLod, strict,
            out uint coarseStrict, true);
        Assert.Equal(0u, coarseStrict);
    }

    private static Heightfield MakeGrid() =>
        new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
}
