using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Terrain.Tests;

/// The shared chunk mesh, and the strided index buffers over it.
public class TerrainMeshTests
{
    [Fact]
    public void TheGridCarriesASurfaceAndASkirtCopy()
    {
        List<Float3> vertices = [];
        TerrainMesh.BuildChunkGridVertices(vertices);

        Assert.Equal(TerrainMesh.ChunkVerts * TerrainMesh.ChunkVerts * 2, vertices.Count);
        Assert.Equal(0.0f, vertices[0].X, 0.01f);
        Assert.Equal(0.0f, vertices[0].Y, 0.01f);
        Assert.Equal(0.0f, vertices[0].Z, 0.01f);
        Assert.Equal(1.0f, vertices[(int)TerrainMesh.SurfaceVertexCount].Z, 0.01f);

        Float3 last = vertices[^1];
        Assert.Equal(1.0f, last.X, 0.01f);
        Assert.Equal(1.0f, last.Y, 0.01f);
        Assert.Equal(1.0f, last.Z, 0.01f);
    }

    /// A skirt vertex sits directly UNDER its surface twin, which is the whole point: the
    /// vertex shader drops it, and a wall between the two plugs the seam.
    [Fact]
    public void EverySkirtVertexShadowsItsSurfaceTwin()
    {
        List<Float3> vertices = [];
        TerrainMesh.BuildChunkGridVertices(vertices);

        for (int i = 0; i < (int)TerrainMesh.SurfaceVertexCount; i++)
        {
            Float3 surface = vertices[i];
            Float3 skirt = vertices[i + (int)TerrainMesh.SurfaceVertexCount];
            Assert.Equal(surface.X, skirt.X, 0.01f);
            Assert.Equal(surface.Y, skirt.Y, 0.01f);
            Assert.Equal(0.0f, surface.Z);
            Assert.Equal(1.0f, skirt.Z);
        }
    }

    [Fact]
    public void EachLevelHalvesTheQuadsPerSide()
    {
        Assert.Equal(64u, TerrainMesh.ChunkLodQuadsPerSide(0));
        Assert.Equal(32u, TerrainMesh.ChunkLodQuadsPerSide(1));
        Assert.Equal(1u, TerrainMesh.ChunkLodQuadsPerSide(TerrainMesh.MaxChunkLod));
        Assert.Equal(0u, TerrainMesh.ChunkLodQuadsPerSide(TerrainMesh.MaxChunkLod + 1));
    }

    /// The surface count is the PREFIX of the buffer: a pass drawing without skirts draws
    /// exactly that many indices and stops.
    [Fact]
    public void TheSurfaceCountIsTheSkirtlessPrefix()
    {
        Assert.Equal(64u * 64u * 6u, TerrainMesh.ChunkLodSurfaceIndexCount(0));
        Assert.Equal(32u * 32u * 6u, TerrainMesh.ChunkLodSurfaceIndexCount(1));
        Assert.Equal(6u, TerrainMesh.ChunkLodSurfaceIndexCount(TerrainMesh.MaxChunkLod));
        Assert.Equal(0u, TerrainMesh.ChunkLodSurfaceIndexCount(TerrainMesh.MaxChunkLod + 1));

        List<uint> indices = [];
        TerrainMesh.BuildChunkGridIndices(0, indices);
        Assert.True(TerrainMesh.ChunkLodSurfaceIndexCount(0) < (uint)indices.Count,
            "the skirt walls follow it");
    }

    /// Each level is its surface plus a wall around all four edges: forty eight indices per
    /// border segment, being four double sided triangles.
    [Fact]
    public void EachLevelBuildsItsSurfaceAndItsSkirt()
    {
        List<uint> lod0 = [];
        TerrainMesh.BuildChunkGridIndices(0, lod0);
        Assert.Equal((64 * 64 * 6) + (64 * 48), lod0.Count);

        List<uint> lod1 = [];
        TerrainMesh.BuildChunkGridIndices(1, lod1);
        Assert.Equal((32 * 32 * 6) + (32 * 48), lod1.Count);

        List<uint> coarsest = [];
        TerrainMesh.BuildChunkGridIndices(TerrainMesh.MaxChunkLod, coarsest);
        Assert.Equal(6 + 48, coarsest.Count);

        List<uint> tooCoarse = [];
        TerrainMesh.BuildChunkGridIndices(TerrainMesh.MaxChunkLod + 1, tooCoarse);
        Assert.Empty(tooCoarse);
    }

    [Fact]
    public void EveryIndexReferencesARealVertex()
    {
        List<Float3> vertices = [];
        TerrainMesh.BuildChunkGridVertices(vertices);

        List<uint> indices = [];
        TerrainMesh.BuildChunkGridIndices(0, indices);

        bool referencesSkirt = false;
        foreach (uint index in indices)
        {
            Assert.True(index < (uint)vertices.Count);
            if (index >= TerrainMesh.SurfaceVertexCount)
            {
                referencesSkirt = true;
            }
        }

        Assert.True(referencesSkirt, "and the mesh does use the skirt copy");
    }

    /// Every level reuses the SAME vertices, which is what makes one upload serve them all:
    /// a coarser level indexes a subset, never anything new.
    [Fact]
    public void ACoarserLevelIndexesASubsetOfTheSameVertices()
    {
        List<uint> fine = [];
        TerrainMesh.BuildChunkGridIndices(0, fine);
        List<uint> coarse = [];
        TerrainMesh.BuildChunkGridIndices(2, coarse);

        HashSet<uint> used = [.. fine];
        foreach (uint index in coarse)
        {
            Assert.Contains(index, used);
        }
    }

    /// The surface is wound counter clockwise seen from above, so a chunk is not backfacing.
    [Fact]
    public void TheSurfaceIsWoundConsistently()
    {
        List<Float3> vertices = [];
        TerrainMesh.BuildChunkGridVertices(vertices);
        List<uint> indices = [];
        TerrainMesh.BuildChunkGridIndices(0, indices);

        // Only the surface prefix: a skirt wall is deliberately double sided.
        int surfaceCount = (int)TerrainMesh.ChunkLodSurfaceIndexCount(0);
        for (int i = 0; i < surfaceCount; i += 3)
        {
            // The coordinates lie in the XZ plane with u across and v along +Z, so a triangle
            // wound counter clockwise seen from +Y has a NEGATIVE cross product here: the
            // handedness flips going from a (u, v) plane to XZ under a +Y up convention.
            Float3 a = vertices[(int)indices[i]];
            Float3 b = vertices[(int)indices[i + 1]];
            Float3 c = vertices[(int)indices[i + 2]];
            float cross = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
            Assert.True(cross < 0.0f, $"triangle {i / 3} is wound the other way");
        }
    }
}
