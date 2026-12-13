using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Heightfield;
using Diligent.Lod;
using static Diligent.Core.Math;

namespace Terrain;

/// The chunk grid over a heightfield, and the per chunk level of detail selection.
///
/// A heightfield of side 64k + 1 tiles into k by k chunks of 64 quads that share their edges.
/// Everything here is pure: a view and a projection are plain matrices, so all of it is
/// testable without a device.
public static class TerrainChunks
{
    /// Chunks along one side of a heightfield of a given size.
    public static int ChunksPerSide(int heightfieldSize) =>
        (heightfieldSize > 1) ? ((heightfieldSize - 1) / TerrainMesh.ChunkQuads) : 0;

    /// Builds the chunk grid: each chunk's XZ footprint from the world mapping, and its Y
    /// range from the heightfield's own block bounds.
    ///
    /// ROW MAJOR with the chunk row outermost, so the chunk at (cx, cz) is at index
    /// cz * ChunksPerSide + cx.
    public static void BuildChunks(Diligent.Heightfield.Heightfield field, List<TerrainChunk> outChunks)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(outChunks);

        outChunks.Clear();

        int side = ChunksPerSide(field.Size);
        for (int cz = 0; cz < side; cz++)
        {
            for (int cx = 0; cx < side; cx++)
            {
                int gx0 = cx * TerrainMesh.ChunkQuads;
                int gz0 = cz * TerrainMesh.ChunkQuads;
                field.CellBounds(gx0, gz0, gx0 + TerrainMesh.ChunkQuads,
                    gz0 + TerrainMesh.ChunkQuads, out float minY, out float maxY);

                Float2 w0 = field.GridToWorld(gx0, gz0);
                Float2 w1 = field.GridToWorld(gx0 + TerrainMesh.ChunkQuads,
                    gz0 + TerrainMesh.ChunkQuads);

                TerrainChunk chunk = new TerrainChunk
                {
                    ChunkX = cx,
                    ChunkZ = cz,
                    GridX0 = gx0,
                    GridZ0 = gz0,
                    Bounds = new AABB(new Float3(w0.X, minY, w0.Y), new Float3(w1.X, maxY, w1.Y)),
                    HasHoles = field.BlockHasHole(gx0, gz0, gx0 + TerrainMesh.ChunkQuads,
                        gz0 + TerrainMesh.ChunkQuads),
                };

                if (chunk.HasHoles)
                {
                    bool all = true;
                    for (int gz = gz0; (gz <= (gz0 + TerrainMesh.ChunkQuads)) && all; gz++)
                    {
                        for (int gx = gx0; gx <= (gx0 + TerrainMesh.ChunkQuads); gx++)
                        {
                            if (!field.IsHole(gx, gz))
                            {
                                all = false;
                                break;
                            }
                        }
                    }

                    chunk.AllCut = all;
                }

                outChunks.Add(chunk);
            }
        }
    }

    /// A chunk's LOCAL space bounding sphere, which is the bridge to the shared coverage
    /// metric.
    public static BoundingSphere ChunkBoundingSphere(TerrainChunk chunk) =>
        new BoundingSphere(chunk.Bounds.Center(), Length(chunk.Bounds.Extents()));

    /// A chunk's level of detail through the SHARED coverage metric, which is one formula for
    /// meshes and terrain alike.
    ///
    /// The chunk's local sphere is placed in the world by `chunkToWorld`, which the terrain
    /// instance model keeps to a translation and a rotation about Y so the radius survives,
    /// projected to a screen coverage, and walked against the DESCENDING thresholds.
    public static uint SelectChunkLod(TerrainChunk chunk, in Float4x4 chunkToWorld,
        in Float4x4 view, in Float4x4 projection, ReadOnlySpan<float> coverageThresholds,
        float bias = 0.0f)
    {
        BoundingSphere sphere = ChunkBoundingSphere(chunk);
        Float3 worldCenter = TransformPoint(sphere.Center, chunkToWorld);
        float coverage = LodMath.ProjectedSphereCoverage(view, projection, worldCenter,
            sphere.Radius, bias);
        return LodMath.SelectLevelByCoverage(coverageThresholds, coverage);
    }

    /// Every chunk's level for one view, which is what the renderer feeds the draw.
    public static void SelectChunkLods(ReadOnlySpan<TerrainChunk> chunks,
        in Float4x4 chunkToWorld, in Float4x4 view, in Float4x4 projection,
        ReadOnlySpan<float> coverageThresholds, float bias, List<uint> outLods)
    {
        ArgumentNullException.ThrowIfNull(outLods);

        outLods.Clear();
        outLods.Capacity = System.Math.Max(outLods.Capacity, chunks.Length);

        foreach (TerrainChunk chunk in chunks)
        {
            outLods.Add(SelectChunkLod(chunk, chunkToWorld, view, projection, coverageThresholds,
                bias));
        }
    }

    /// The renderer's per frame extract: cull the chunk quadtree, then pick a level for each
    /// chunk that survived. The draw list the GPU renderer consumes.
    public static void ExtractVisibleChunkDraws(ReadOnlySpan<TerrainQuadtreeNode> nodes,
        ReadOnlySpan<TerrainChunk> chunks, in Float4x4 chunkToWorld, in Float4x4 view,
        in Float4x4 projection, in BoundingFrustum frustum,
        ReadOnlySpan<float> coverageThresholds, float bias, List<ChunkDraw> outDraws)
    {
        ArgumentNullException.ThrowIfNull(outDraws);

        outDraws.Clear();

        List<int> visible = [];
        TerrainQuadtree.CullNodes(nodes, frustum, visible);
        outDraws.Capacity = System.Math.Max(outDraws.Capacity, visible.Count);

        foreach (int chunkIndex in visible)
        {
            uint lod = SelectChunkLod(chunks[chunkIndex], chunkToWorld, view, projection,
                coverageThresholds, bias);
            outDraws.Add(new ChunkDraw(chunkIndex, lod));
        }
    }

    /// Over a live tree, for a caller that owns one.
    public static void ExtractVisibleChunkDraws(TerrainQuadtree tree,
        ReadOnlySpan<TerrainChunk> chunks, in Float4x4 chunkToWorld, in Float4x4 view,
        in Float4x4 projection, in BoundingFrustum frustum,
        ReadOnlySpan<float> coverageThresholds, float bias, List<ChunkDraw> outDraws)
    {
        ArgumentNullException.ThrowIfNull(tree);

        ExtractVisibleChunkDraws(tree.Nodes, chunks, chunkToWorld, view, projection, frustum,
            coverageThresholds, bias, outDraws);
    }
}
