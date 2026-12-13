using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Terrain;

/// The SHARED chunk mesh every chunk is drawn with, and the per level index buffers over it.
///
/// One 65 by 65 vertex grid is uploaded once and drawn for EVERY chunk: per chunk instance
/// data places it in the world and the vertex shader fetches its height from the terrain
/// texture. Each level reuses the SAME vertices through a strided index buffer, which is
/// what chunked geo mipmapping is. Nothing here touches a device; the renderer only uploads
/// what these produce.
public static class TerrainMesh
{
    /// Quads along a chunk's side, so 65 vertices with the edges shared between neighbours.
    public const int ChunkQuads = 64;
    public const int ChunkVerts = ChunkQuads + 1;

    /// A stride of 2^6 is 64, which is a single quad: the coarsest a chunk can get.
    public const uint MaxChunkLod = 6;

    /// Where the skirt copy begins in the shared vertex buffer.
    public const uint SurfaceVertexCount = (uint)ChunkVerts * (uint)ChunkVerts;

    /// Builds the shared grid's vertices: the 65 by 65 SURFACE grid, then a 65 by 65 SKIRT
    /// copy of it.
    ///
    /// Each vertex is (u, v, skirtFlag) with u and v spanning zero to one row major, which
    /// the renderer maps to world XZ and to the height sample coordinate per chunk. The skirt
    /// copy SHARES the border coordinates so a skirt vertex sits directly under its surface
    /// twin, and the vertex shader drops it below the surface to plug the cracks a level of
    /// detail seam opens. Its interior vertices are never indexed; only the border ring is.
    public static void BuildChunkGridVertices(List<Float3> outVertices)
    {
        ArgumentNullException.ThrowIfNull(outVertices);

        outVertices.Clear();
        outVertices.Capacity = ChunkVerts * ChunkVerts * 2;

        const float Span = ChunkQuads;
        for (int pass = 0; pass < 2; pass++)
        {
            float flag = pass;
            for (int z = 0; z < ChunkVerts; z++)
            {
                for (int x = 0; x < ChunkVerts; x++)
                {
                    outVertices.Add(new Float3(x / Span, z / Span, flag));
                }
            }
        }
    }

    /// Quads along a chunk's side at a level, which is the stride 2^lod, and none past the
    /// coarsest.
    public static uint ChunkLodQuadsPerSide(uint lod) =>
        (lod > MaxChunkLod) ? 0 : ((uint)ChunkQuads >> (int)lod);

    /// The SURFACE index count at a level, which is the prefix of the buffer before the skirt
    /// walls: what a pass that wants no skirts draws.
    public static uint ChunkLodSurfaceIndexCount(uint lod)
    {
        uint quads = ChunkLodQuadsPerSide(lod);
        return quads * quads * 6;
    }

    /// The triangle indices at a level: the surface, wound counter clockwise seen from above,
    /// FOLLOWED BY a skirt wall around the four edges.
    ///
    /// Each border segment becomes a quad joining the surface's border vertices to their
    /// dropped skirt twins, so a coarser neighbour's lower edge cannot open a see through
    /// crack. A level past the coarsest produces nothing.
    public static void BuildChunkGridIndices(uint lod, List<uint> outIndices)
    {
        ArgumentNullException.ThrowIfNull(outIndices);

        outIndices.Clear();
        if (lod > MaxChunkLod)
        {
            return;
        }

        int stride = 1 << (int)lod;
        int quads = ChunkQuads / stride;
        outIndices.Capacity = (quads * quads * 6) + (quads * 4 * 6);

        for (int qz = 0; qz < quads; qz++)
        {
            for (int qx = 0; qx < quads; qx++)
            {
                int x0 = qx * stride;
                int z0 = qz * stride;
                int x1 = x0 + stride;
                int z1 = z0 + stride;
                uint v00 = Surface(x0, z0);
                uint v10 = Surface(x1, z0);
                uint v01 = Surface(x0, z1);
                uint v11 = Surface(x1, z1);

                outIndices.Add(v00);
                outIndices.Add(v01);
                outIndices.Add(v11);
                outIndices.Add(v00);
                outIndices.Add(v11);
                outIndices.Add(v10);
            }
        }

        // The skirt walls: one quad per border segment, its top the surface's border vertex
        // and its bottom that vertex's skirt twin. Emitted in BOTH windings, so the wall
        // plugs the seam whichever side it is seen from.
        for (int i = 0; i < ChunkQuads; i += stride)
        {
            int j = i + stride;
            Wall(outIndices, Surface(i, 0), Surface(j, 0), Skirt(i, 0), Skirt(j, 0));
            Wall(outIndices, Surface(i, ChunkQuads), Surface(j, ChunkQuads),
                Skirt(i, ChunkQuads), Skirt(j, ChunkQuads));
            Wall(outIndices, Surface(0, i), Surface(0, j), Skirt(0, i), Skirt(0, j));
            Wall(outIndices, Surface(ChunkQuads, i), Surface(ChunkQuads, j),
                Skirt(ChunkQuads, i), Skirt(ChunkQuads, j));
        }
    }

    /// The indices of ONE HOLED chunk at a level: the same walk as the shared grid's, with
    /// quads dropped by their sample block, the stride square they span with its interior,
    /// and every skirt segment dropped whose border quad was, so no wall hangs under a cut
    /// rim.
    ///
    /// TWO rules. `dropWhenAnyCut` drops a quad holding ANY cut sample, which is what every
    /// consumer off the GPU applies: a hole never SHRINKS with distance. Otherwise a quad
    /// goes only when EVERY sample in its block is cut, which is the DRAW rule: the pixel
    /// shaders' bilinear mask then shapes the rim inside the quads that survive, at every
    /// level. Neighbours share the edge samples, so both sides make the same call about a rim.
    ///
    /// The surface prefix count, which is the depth and pick draw range, comes back too.
    public static void BuildHoledChunkIndices(Diligent.Heightfield.Heightfield field,
        int gridX0, int gridZ0, uint lod, List<uint> outIndices, out uint outSurfaceIndexCount,
        bool dropWhenAnyCut = true)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(outIndices);

        outIndices.Clear();
        outSurfaceIndexCount = 0;
        if (lod > MaxChunkLod)
        {
            return;
        }

        int stride = 1 << (int)lod;
        int quads = ChunkQuads / stride;

        bool QuadKept(int qx, int qz)
        {
            int x0 = gridX0 + (qx * stride);
            int z0 = gridZ0 + (qz * stride);
            if (dropWhenAnyCut)
            {
                return !field.BlockHasHole(x0, z0, x0 + stride, z0 + stride);
            }

            // Kept while one sample is still solid.
            for (int gz = z0; gz <= (z0 + stride); gz++)
            {
                for (int gx = x0; gx <= (x0 + stride); gx++)
                {
                    if (!field.IsHole(gx, gz))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        outIndices.Capacity = (quads * quads * 6) + (quads * 4 * 6);
        for (int qz = 0; qz < quads; qz++)
        {
            for (int qx = 0; qx < quads; qx++)
            {
                if (!QuadKept(qx, qz))
                {
                    continue;
                }

                int x0 = qx * stride;
                int z0 = qz * stride;
                int x1 = x0 + stride;
                int z1 = z0 + stride;
                outIndices.Add(Surface(x0, z0));
                outIndices.Add(Surface(x0, z1));
                outIndices.Add(Surface(x1, z1));
                outIndices.Add(Surface(x0, z0));
                outIndices.Add(Surface(x1, z1));
                outIndices.Add(Surface(x1, z0));
            }
        }

        outSurfaceIndexCount = (uint)outIndices.Count;

        // A skirt segment rides on its border quad: dropped with it, so no wall is left
        // hanging under a rim that was cut away.
        for (int q = 0; q < quads; q++)
        {
            int i = q * stride;
            int j = i + stride;

            // The z nought edge, under the first row's quads.
            if (QuadKept(q, 0))
            {
                Wall(outIndices, Surface(i, 0), Surface(j, 0), Skirt(i, 0), Skirt(j, 0));
            }

            // And the z maximum edge.
            if (QuadKept(q, quads - 1))
            {
                Wall(outIndices, Surface(i, ChunkQuads), Surface(j, ChunkQuads),
                    Skirt(i, ChunkQuads), Skirt(j, ChunkQuads));
            }

            // The x nought edge.
            if (QuadKept(0, q))
            {
                Wall(outIndices, Surface(0, i), Surface(0, j), Skirt(0, i), Skirt(0, j));
            }

            // And the x maximum edge.
            if (QuadKept(quads - 1, q))
            {
                Wall(outIndices, Surface(ChunkQuads, i), Surface(ChunkQuads, j),
                    Skirt(ChunkQuads, i), Skirt(ChunkQuads, j));
            }
        }
    }

    private static uint Surface(int x, int z) => (uint)((z * ChunkVerts) + x);

    private static uint Skirt(int x, int z) => Surface(x, z) + SurfaceVertexCount;

    /// One wall segment, both windings.
    private static void Wall(List<uint> outIndices, uint t0, uint t1, uint b0, uint b1)
    {
        outIndices.Add(t0);
        outIndices.Add(b0);
        outIndices.Add(b1);
        outIndices.Add(t0);
        outIndices.Add(b1);
        outIndices.Add(t1);
        outIndices.Add(t0);
        outIndices.Add(b1);
        outIndices.Add(b0);
        outIndices.Add(t0);
        outIndices.Add(t1);
        outIndices.Add(b1);
    }
}
