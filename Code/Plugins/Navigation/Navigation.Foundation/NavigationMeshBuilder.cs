using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using RecastNavigation;
using static RecastNavigation.Detour;
using static RecastNavigation.Recast;

namespace Navigation;

/// The bake.
///
/// A triangle soup and an agent profile go in; a serialized tiled navmesh blob comes out.
/// PURE and DETERMINISTIC: the same input and parameters produce byte identical output, since
/// nothing in this path threads or randomises.
public static unsafe class NavigationMeshBuilder
{
    /// The flag every walkable polygon is baked with. NON ZERO, so the default query filter,
    /// which includes everything, accepts it.
    private const ushort PolyFlagWalk = 0x01;

    /// The most stage samples one TILE keeps, and how many cells are skipped between them. A
    /// diagnostic overlay rather than an export: a large zone would otherwise produce millions.
    private const int MaxStageSamples = 60000;
    private const int StageStride = 2;

    /// And the most kept ACROSS a whole bake, applied as the tiles are concatenated.
    ///
    /// A bound on the total as well as on each tile: bounding each tile alone lets a grid of
    /// many tiles hand a debug overlay millions of points. The per tile bound stays as well,
    /// because it is what makes each tile's capture independent of every other and so
    /// identical whether the tiles baked in parallel or one after another.
    private const int MaxBakeSamples = 240000;

    /// Recast's own simplification limits and region sizes, which the Beef also held here
    /// rather than in the parameters: a caller tunes the agent and the cells, not these.
    private const float MaxSimplificationError = 1.3f;
    private const int MinRegionArea = 8 * 8;
    private const int MergeRegionArea = 20 * 20;

    /// In cells, a setting that is a whole number of them counting as exactly that many:
    /// 0.25 / 0.05 is 4.9999999 in floats, and a bare floor made a 0.25 m climb 0.2 m.
    private const float Whole = 1e-4f;

    /// Bakes into a blob. The status says what happened:
    ///
    /// Ok, and the blob is filled; InvalidArgument for empty or malformed input; Internal when
    /// a stage of the bake failed; NotFound when the bake produced no walkable polygon at all,
    /// which is degenerate geometry or an agent that fits nowhere, and leaves the blob empty.
    public static Result Build(ReadOnlySpan<Float3> vertices, ReadOnlySpan<uint> indices,
        NavigationBakeParams parameters, List<byte> outData) =>
        BuildTiled(vertices, indices, parameters, outData, null);

    /// The tiled bake: the geometry's bounds split into tiles, each baked independently and
    /// assembled ROW MAJOR into one blob. An empty tile is simply absent.
    ///
    /// The tiles may bake across workers, since each is its own Recast pipeline over its own
    /// buffers. The ASSEMBLY is always row major, so the blob is byte identical either way and
    /// the flag trades latency only.
    public static Result BuildTiled(ReadOnlySpan<Float3> vertices, ReadOnlySpan<uint> indices,
        NavigationBakeParams parameters, List<byte> outData,
        NavigationBakeStages? outStages = null)
    {
        ArgumentNullException.ThrowIfNull(outData);

        outData.Clear();
        if (vertices.IsEmpty || indices.IsEmpty || ((indices.Length % 3) != 0))
        {
            return ErrorCode.InvalidArgument;
        }

        if (!ComputeTileGrid(vertices, parameters, out TileGrid grid))
        {
            return ErrorCode.InvalidArgument;
        }

        int tileTotal = grid.CountX * grid.CountY;

        // A buffer PER TILE, for the result and for the capture alike. Nothing is shared, so a
        // tile's output cannot depend on which other tiles ran, or when.
        List<byte>[] tileData = new List<byte>[tileTotal];
        Result[] tileStatus = new Result[tileTotal];
        NavigationBakeStages?[] tileStages = new NavigationBakeStages?[tileTotal];
        for (int i = 0; i < tileTotal; i++)
        {
            tileData[i] = [];
            tileStatus[i] = ErrorCode.NotFound;
            if (outStages != null)
            {
                tileStages[i] = new NavigationBakeStages();
            }
        }

        // THE SPANS CANNOT CROSS A LAMBDA, which is the one shape this port had to change: a
        // `ref struct` is not capturable, so the geometry is pinned once and the workers take
        // pointers to it. The data is read only to every tile, so one pinning serves them all.
        fixed (Float3* vertexData = vertices)
        fixed (uint* indexData = indices)
        {
            Float3* pinnedVertices = vertexData;
            uint* pinnedIndices = indexData;
            int vertexCount = vertices.Length;
            int indexCount = indices.Length;

            void BakeOne(int index)
            {
                int tileX = index % grid.CountX;
                int tileY = index / grid.CountX;
                tileStatus[index] = BuildOneTile(
                    new ReadOnlySpan<Float3>(pinnedVertices, vertexCount),
                    new ReadOnlySpan<uint>(pinnedIndices, indexCount), parameters, grid, tileX,
                    tileY, tileData[index], tileStages[index]);
            }

            if (parameters.ParallelBake && (tileTotal > 1))
            {
                // A pool for this bake only, and a grain of one: a tile is a substantial unit
                // of work, so there is nothing to gain by batching them.
                using JobSystem jobs = new JobSystem();
                jobs.ParallelFor(tileTotal, BakeOne, 1);
            }
            else
            {
                for (int i = 0; i < tileTotal; i++)
                {
                    BakeOne(i);
                }
            }
        }

        List<NavigationBlob.TileRecord> records = [];
        int payloadBytes = 0;

        // ROW MAJOR, which is what makes the blob deterministic however the tiles were baked.
        for (int index = 0; index < tileTotal; index++)
        {
            // The capture concatenates for an empty tile too: a tile still rasterised spans
            // before it turned out to hold nothing, and that emptiness is exactly what the
            // overlay is for debugging.
            if ((outStages != null) && (tileStages[index] != null))
            {
                AppendStages(outStages, tileStages[index]!);
            }

            if (tileStatus[index].IsError)
            {
                // An empty tile is NORMAL: most of a grid sits off the geometry.
                if (tileStatus[index].Error != ErrorCode.NotFound)
                {
                    return tileStatus[index].Error;
                }

                continue;
            }

            records.Add(new NavigationBlob.TileRecord
            {
                TileX = index % grid.CountX,
                TileY = index / grid.CountX,
                DataSize = (uint)tileData[index].Count,
            });

            payloadBytes += NavigationBlob.TileRecordSize + tileData[index].Count;
        }

        if (records.Count == 0)
        {
            return ErrorCode.NotFound;
        }

        NavigationBlob.TiledInfo info = default;
        info.Origin[0] = grid.BMin[0];
        info.Origin[1] = grid.BMin[1];
        info.Origin[2] = grid.BMin[2];
        info.TileWorldSize = grid.TileWorldSize;
        info.TileCountX = grid.CountX;
        info.TileCountY = grid.CountY;
        info.TileCount = (uint)records.Count;

        NavigationBlob.Header header = new NavigationBlob.Header
        {
            Magic = NavigationBlob.Magic,
            Version = NavigationBlob.VersionTiled,
            AgentRadius = parameters.AgentRadius,
            AgentHeight = parameters.AgentHeight,
            NavDataSize = (uint)(NavigationBlob.TiledInfoSize + payloadBytes),
        };

        NavigationBlob.Append(outData, header);
        NavigationBlob.Append(outData, info);
        foreach (NavigationBlob.TileRecord record in records)
        {
            int index = (record.TileY * grid.CountX) + record.TileX;
            NavigationBlob.Append(outData, record);
            NavigationBlob.Append(outData, CollectionsMarshal.AsSpan(tileData[index]));
        }

        return Result.Ok;
    }

    /// Bakes ONE tile of the grid the full bake would derive from these bounds, to raw tile
    /// data. The tiled bake is exactly this in a loop, so a regenerated tile is byte identical
    /// to the one the full bake produced.
    public static Result BuildTileAt(ReadOnlySpan<Float3> vertices, ReadOnlySpan<uint> indices,
        NavigationBakeParams parameters, int tileX, int tileY, List<byte> outTileData)
    {
        ArgumentNullException.ThrowIfNull(outTileData);

        outTileData.Clear();
        if (vertices.IsEmpty || indices.IsEmpty || ((indices.Length % 3) != 0))
        {
            return ErrorCode.InvalidArgument;
        }

        if (!ComputeTileGrid(vertices, parameters, out TileGrid grid))
        {
            return ErrorCode.InvalidArgument;
        }

        return BuildOneTile(vertices, indices, parameters, grid, tileX, tileY, outTileData, null);
    }

    /// Rebuilds one tile against an EXPLICIT grid, which is the one a previous bake recorded.
    ///
    /// Edited geometry may shift the bounds, and a patched tile has to stay on the original
    /// grid or it lands somewhere else entirely. The horizontal anchoring comes from the
    /// recorded grid; the VERTICAL range from the geometry as it is now, since a rebake may
    /// add taller or lower content without invalidating the grid.
    public static Result BuildTileInGrid(ReadOnlySpan<Float3> vertices,
        ReadOnlySpan<uint> indices, NavigationBakeParams parameters,
        NavigationTileGridDesc gridDesc, int tileX, int tileY, List<byte> outTileData)
    {
        ArgumentNullException.ThrowIfNull(outTileData);

        outTileData.Clear();
        if (vertices.IsEmpty || indices.IsEmpty || ((indices.Length % 3) != 0)
            || (gridDesc.TileWorldSize <= 0.0f) || (gridDesc.CountX <= 0)
            || (gridDesc.CountY <= 0) || !parameters.AreUsable)
        {
            return ErrorCode.InvalidArgument;
        }

        TileGrid grid = default;
        grid.BMin[0] = gridDesc.Origin.X;
        grid.BMin[2] = gridDesc.Origin.Z;
        grid.TileWorldSize = gridDesc.TileWorldSize;
        grid.CountX = gridDesc.CountX;
        grid.CountY = gridDesc.CountY;

        grid.BMin[1] = vertices[0].Y;
        grid.BMax[1] = vertices[0].Y;
        for (int i = 1; i < vertices.Length; i++)
        {
            grid.BMin[1] = MathF.Min(grid.BMin[1], vertices[i].Y);
            grid.BMax[1] = MathF.Max(grid.BMax[1], vertices[i].Y);
        }

        grid.BMax[0] = grid.BMin[0] + (grid.CountX * grid.TileWorldSize);
        grid.BMax[2] = grid.BMin[2] + (grid.CountY * grid.TileWorldSize);

        return BuildOneTile(vertices, indices, parameters, grid, tileX, tileY, outTileData, null);
    }

    /// Folds one tile's capture into the bake's, up to the bake wide bound.
    private static void AppendStages(NavigationBakeStages outStages, NavigationBakeStages tile)
    {
        outStages.ContourLines.AddRange(tile.ContourLines);

        int room = MaxBakeSamples - outStages.WalkableSamples.Count;
        if (room <= 0)
        {
            return;
        }

        if (tile.WalkableSamples.Count <= room)
        {
            outStages.WalkableSamples.AddRange(tile.WalkableSamples);
        }
        else
        {
            outStages.WalkableSamples.AddRange(
                CollectionsMarshal.AsSpan(tile.WalkableSamples)[..room]);
        }
    }

    private static bool ComputeTileGrid(ReadOnlySpan<Float3> vertices,
        NavigationBakeParams parameters, out TileGrid outGrid)
    {
        outGrid = default;
        if (vertices.IsEmpty || !parameters.AreUsable)
        {
            return false;
        }

        for (int c = 0; c < 3; c++)
        {
            outGrid.BMin[c] = vertices[0][c];
            outGrid.BMax[c] = vertices[0][c];
        }

        for (int i = 1; i < vertices.Length; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                outGrid.BMin[c] = MathF.Min(outGrid.BMin[c], vertices[i][c]);
                outGrid.BMax[c] = MathF.Max(outGrid.BMax[c], vertices[i][c]);
            }
        }

        // Clipped to the region baked: geometry reaching past it does not widen the grid, and
        // geometry wholly outside it is nothing to bake.
        if (parameters.Bounds.IsValid())
        {
            for (int c = 0; c < 3; c++)
            {
                outGrid.BMin[c] = MathF.Max(outGrid.BMin[c], parameters.Bounds.Min[c]);
                outGrid.BMax[c] = MathF.Min(outGrid.BMax[c], parameters.Bounds.Max[c]);
                if (outGrid.BMin[c] > outGrid.BMax[c])
                {
                    return false;
                }
            }
        }

        outGrid.TileWorldSize = parameters.TileCells * parameters.CellSize;
        outGrid.CountX = (int)MathF.Ceiling((outGrid.BMax[0] - outGrid.BMin[0])
            / outGrid.TileWorldSize);
        outGrid.CountY = (int)MathF.Ceiling((outGrid.BMax[2] - outGrid.BMin[2])
            / outGrid.TileWorldSize);

        // Geometry thinner than one tile still gets one.
        outGrid.CountX = System.Math.Max(outGrid.CountX, 1);
        outGrid.CountY = System.Math.Max(outGrid.CountY, 1);
        return true;
    }

    /// The Recast pipeline for ONE tile.
    ///
    /// The tile's bounds are expanded by a BORDER so neighbours overlap and their edge
    /// polygons stitch; the border region itself never emits a polygon. NotFound, with empty
    /// data, is a tile with no walkable surface, which is the normal answer for most of a grid.
    private static Result BuildOneTile(ReadOnlySpan<Float3> vertices, ReadOnlySpan<uint> indices,
        NavigationBakeParams parameters, TileGrid grid, int tileX, int tileY,
        List<byte> outNavData, NavigationBakeStages? outStages)
    {
        outNavData.Clear();
        if ((tileX < 0) || (tileY < 0) || (tileX >= grid.CountX) || (tileY >= grid.CountY))
        {
            return ErrorCode.InvalidArgument;
        }

        int vertexCount = vertices.Length;
        int triangleCount = indices.Length / 3;

        // Recast takes signed indices, and an index past the end would read off the vertices.
        int[] tris = new int[indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            if (indices[i] >= (uint)vertices.Length)
            {
                return ErrorCode.InvalidArgument;
            }

            tris[i] = (int)indices[i];
        }

        float cellSize = parameters.CellSize;
        float cellHeight = parameters.CellHeight;
        int walkableHeight = (int)MathF.Ceiling((parameters.AgentHeight / cellHeight) - Whole);
        int walkableClimb = (int)MathF.Floor((parameters.AgentMaxClimb / cellHeight) + Whole);
        int walkableRadius = (int)MathF.Ceiling((parameters.AgentRadius / cellSize) - Whole);
        int maxEdgeLen = (int)(12.0f / cellSize);
        float detailSampleDist = cellSize * 6.0f;
        float detailSampleMaxError = cellHeight * 1.0f;
        int tileSize = (int)parameters.TileCells;

        // Recast's own tile sample expansion.
        int borderSize = walkableRadius + 3;
        int width = tileSize + (borderSize * 2);
        int height = tileSize + (borderSize * 2);

        float* bmin = stackalloc float[3]
        {
            grid.BMin[0] + (tileX * grid.TileWorldSize),
            grid.BMin[1],
            grid.BMin[2] + (tileY * grid.TileWorldSize),
        };

        float* bmax = stackalloc float[3]
        {
            bmin[0] + grid.TileWorldSize,
            grid.BMax[1],
            bmin[2] + grid.TileWorldSize,
        };

        bmin[0] -= borderSize * cellSize;
        bmin[2] -= borderSize * cellSize;
        bmax[0] += borderSize * cellSize;
        bmax[2] += borderSize * cellSize;

        rcContextOpaque* ctx = rcCreateContext(0, 0);
        if (ctx == null)
        {
            return ErrorCode.Internal;
        }

        rcHeightfieldOpaque* solid = rcAllocHeightfield();
        rcCompactHeightfieldOpaque* chf = rcAllocCompactHeightfield();
        rcContourSetOpaque* cset = rcAllocContourSet();
        rcPolyMeshOpaque* pmesh = rcAllocPolyMesh();
        rcPolyMeshDetailOpaque* dmesh = rcAllocPolyMeshDetail();

        try
        {
            if ((solid == null) || (chf == null) || (cset == null) || (pmesh == null)
                || (dmesh == null))
            {
                return ErrorCode.Internal;
            }

            fixed (Float3* vertexData = vertices)
            fixed (int* triangleData = tris)
            {
                float* verts = (float*)vertexData;

                if (rcCreateHeightfield(ctx, solid, width, height, bmin, bmax, cellSize,
                    cellHeight) == 0)
                {
                    return ErrorCode.Internal;
                }

                byte[] triAreas = new byte[System.Math.Max(triangleCount, 1)];
                fixed (byte* areaData = triAreas)
                {
                    rcMarkWalkableTriangles(ctx, parameters.AgentMaxSlopeDegrees, verts,
                        vertexCount, triangleData, triangleCount, areaData);
                    if (rcRasterizeTriangles(ctx, verts, vertexCount, triangleData, areaData,
                        triangleCount, solid, walkableClimb) == 0)
                    {
                        return ErrorCode.Internal;
                    }
                }
            }

            rcFilterLowHangingWalkableObstacles(ctx, walkableClimb, solid);
            rcFilterLedgeSpans(ctx, walkableHeight, walkableClimb, solid);
            rcFilterWalkableLowHeightSpans(ctx, walkableHeight, solid);

            // The spans are captured BEFORE the erosion, since where geometry rasterised and
            // where it survived are different questions and the first is the one being
            // debugged.
            if (outStages != null)
            {
                CaptureSpans(solid, bmin, cellSize, cellHeight, outStages);
            }

            if (rcBuildCompactHeightfield(ctx, walkableHeight, walkableClimb, solid, chf) == 0)
            {
                return ErrorCode.Internal;
            }

            if (rcErodeWalkableArea(ctx, walkableRadius, chf) == 0)
            {
                return ErrorCode.Internal;
            }

            if ((rcBuildDistanceField(ctx, chf) == 0)
                || (rcBuildRegions(ctx, chf, borderSize, MinRegionArea, MergeRegionArea) == 0))
            {
                return ErrorCode.Internal;
            }

            if (rcBuildContours(ctx, chf, MaxSimplificationError, maxEdgeLen, cset,
                (int)rcBuildContoursFlags.RC_CONTOUR_TESS_WALL_EDGES) == 0)
            {
                return ErrorCode.Internal;
            }

            if (outStages != null)
            {
                CaptureContours(cset, outStages);
            }

            if (rcBuildPolyMesh(ctx, cset, DT_VERTS_PER_POLYGON, pmesh) == 0)
            {
                return ErrorCode.Internal;
            }

            if (rcBuildPolyMeshDetail(ctx, pmesh, chf, detailSampleDist, detailSampleMaxError,
                dmesh) == 0)
            {
                return ErrorCode.Internal;
            }

            int polyCount = rcPolyMeshGetNPolys(pmesh);
            if (polyCount == 0)
            {
                return ErrorCode.NotFound;
            }

            // Every walkable polygon gets the one flag we bake, so the default query filter
            // accepts it.
            byte* areas = rcPolyMeshGetAreas(pmesh);
            ushort* flags = rcPolyMeshGetFlags(pmesh);
            for (int i = 0; i < polyCount; i++)
            {
                if (areas[i] == RC_WALKABLE_AREA)
                {
                    flags[i] = PolyFlagWalk;
                }
            }

            return CreateTileData(pmesh, dmesh, parameters, tileX, tileY, cellSize, cellHeight,
                outNavData);
        }
        finally
        {
            // Freed in reverse, whatever happens: every stage after a failure is skipped, and
            // the ones already built still have to go.
            rcFreePolyMeshDetail(dmesh);
            rcFreePolyMesh(pmesh);
            rcFreeContourSet(cset);
            rcFreeCompactHeightfield(chf);
            rcFreeHeightField(solid);
            rcDestroyContext(ctx);
        }
    }

    private static Result CreateTileData(rcPolyMeshOpaque* pmesh, rcPolyMeshDetailOpaque* dmesh,
        NavigationBakeParams parameters, int tileX, int tileY, float cellSize, float cellHeight,
        List<byte> outNavData)
    {
        float* pmeshMin = stackalloc float[3];
        float* pmeshMax = stackalloc float[3];
        rcPolyMeshGetBMin(pmesh, pmeshMin);
        rcPolyMeshGetBMax(pmesh, pmeshMax);

        dtNavMeshCreateParams np = default;
        np.verts = rcPolyMeshGetVerts(pmesh);
        np.vertCount = rcPolyMeshGetNVerts(pmesh);
        np.polys = rcPolyMeshGetPolys(pmesh);
        np.polyAreas = rcPolyMeshGetAreas(pmesh);
        np.polyFlags = rcPolyMeshGetFlags(pmesh);
        np.polyCount = rcPolyMeshGetNPolys(pmesh);
        np.nvp = rcPolyMeshGetNvp(pmesh);
        np.detailMeshes = rcPolyMeshDetailGetMeshes(dmesh);
        np.detailVerts = rcPolyMeshDetailGetVerts(dmesh);
        np.detailVertsCount = rcPolyMeshDetailGetNVerts(dmesh);
        np.detailTris = rcPolyMeshDetailGetTris(dmesh);
        np.detailTriCount = rcPolyMeshDetailGetNTris(dmesh);
        np.walkableHeight = parameters.AgentHeight;
        np.walkableRadius = parameters.AgentRadius;
        np.walkableClimb = parameters.AgentMaxClimb;
        np.tileX = tileX;
        np.tileY = tileY;
        np.tileLayer = 0;
        for (int c = 0; c < 3; c++)
        {
            np.bmin[c] = pmeshMin[c];
            np.bmax[c] = pmeshMax[c];
        }

        np.cs = cellSize;
        np.ch = cellHeight;
        np.buildBvTree = 1;

        byte* navData = null;
        int navDataSize = 0;
        if ((dtCreateNavMeshData(&np, &navData, &navDataSize) == 0) || (navData == null)
            || (navDataSize <= 0))
        {
            return ErrorCode.Internal;
        }

        // Copied out, because the blob outlives the allocation the backend made.
        NavigationBlob.Append(outNavData, new ReadOnlySpan<byte>(navData, navDataSize));
        dtFree(navData);
        return Result.Ok;
    }

    /// The walkable span tops, strided and capped.
    private static void CaptureSpans(rcHeightfieldOpaque* solid, float* bmin, float cellSize,
        float cellHeight, NavigationBakeStages outStages)
    {
        int width = rcHeightfieldGetWidth(solid);
        int height = rcHeightfieldGetHeight(solid);
        rcSpan** spans = rcHeightfieldGetSpans(solid);
        if (spans == null)
        {
            return;
        }

        for (int y = 0; y < height; y += StageStride)
        {
            for (int x = 0; x < width; x += StageStride)
            {
                if (outStages.WalkableSamples.Count >= MaxStageSamples)
                {
                    return;
                }

                rcSpan* span = spans[x + (y * width)];
                while (span != null)
                {
                    if (span->area != RC_NULL_AREA)
                    {
                        outStages.WalkableSamples.Add(new Float3(
                            bmin[0] + ((x + 0.5f) * cellSize),
                            bmin[1] + (span->smax * cellHeight),
                            bmin[2] + ((y + 0.5f) * cellSize)));
                    }

                    span = span->next;
                }
            }
        }
    }

    /// The simplified contours as segment pairs: the region outlines the polygons come from.
    private static void CaptureContours(rcContourSetOpaque* cset,
        NavigationBakeStages outStages)
    {
        int count = rcContourSetGetNConts(cset);
        rcContour* contours = rcContourSetGetConts(cset);
        if ((count <= 0) || (contours == null))
        {
            return;
        }

        float* bmin = stackalloc float[3];
        rcContourSetGetBMin(cset, bmin);
        float cs = rcContourSetGetCs(cset);
        float ch = rcContourSetGetCh(cset);

        for (int c = 0; c < count; c++)
        {
            rcContour contour = contours[c];
            for (int v = 0; v < contour.nverts; v++)
            {
                // A contour is a CLOSED loop, so the last vertex pairs with the first.
                int* a = &contour.verts[v * 4];
                int* b = &contour.verts[((v + 1) % contour.nverts) * 4];
                outStages.ContourLines.Add(new Float3(bmin[0] + (a[0] * cs),
                    bmin[1] + (a[1] * ch), bmin[2] + (a[2] * cs)));
                outStages.ContourLines.Add(new Float3(bmin[0] + (b[0] * cs),
                    bmin[1] + (b[1] * ch), bmin[2] + (b[2] * cs)));
            }
        }
    }

    /// The grid the tiles sit on, derived from the geometry's own bounds, clipped to the bake's
    /// Bounds when it has them.
    private struct TileGrid
    {
        public NavigationBlob.OriginTriple BMin;
        public NavigationBlob.OriginTriple BMax;
        public float TileWorldSize;
        public int CountX;
        public int CountY;
    }
}
