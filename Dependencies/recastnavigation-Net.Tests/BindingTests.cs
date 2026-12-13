using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;
using static RecastNavigation.DebugUtils;
using static RecastNavigation.Detour;
using static RecastNavigation.DetourCrowd;
using static RecastNavigation.DetourTileCache;
using static RecastNavigation.Recast;

namespace RecastNavigation.Tests;

/// The Recast and Detour binding against the real library.
///
/// WHAT A BINDING CAN GET WRONG is a size, a stride, an argument's position or a packed field's
/// place, and every one of those shows up as a build that produces nothing: an empty heightfield,
/// a polygon mesh with no polygons, a path of length zero. So these cases do the whole thing,
/// from a floor's two triangles to a path walked across the navigation mesh and a crowd agent
/// steering along it, rather than calling each entry point once to see that it returns.
///
/// The fixture is a 10 by 10 floor, which is the smallest world with a path in it: large enough
/// that erosion leaves walkable space after the agent's radius comes off, flat so every triangle
/// is walkable, and square so the two far corners are a known distance apart.
public unsafe class BindingTests
{
    /// The floor's four corners, as Recast takes vertices: three floats each, Y up.
    private static readonly float[] FloorVerts =
    [
        0.0f, 0.0f, 0.0f,
        10.0f, 0.0f, 0.0f,
        10.0f, 0.0f, 10.0f,
        0.0f, 0.0f, 10.0f,
    ];

    /// Two triangles, counter clockwise seen from above, which is the winding Recast expects for
    /// an upward facing surface.
    private static readonly int[] FloorTris = [0, 2, 1, 0, 3, 2];

    [Fact]
    public void TheBitfieldStructuresPackAsTheCOnesDo()
    {
        // The layouts, which are the thing a C# translation of a bitfield can get wrong. rcSpan
        // is one 32 bit word and a pointer, so 16 bytes with the padding between them.
        Assert.Equal(16, sizeof(rcSpan));
        Assert.Equal(4, sizeof(rcCompactCell));
        Assert.Equal(8, sizeof(rcCompactSpan));

        // And the bounds of each field, read back through the properties.
        rcCompactCell cell = default;
        cell.index = 0xffffff;
        cell.count = 0xff;
        Assert.Equal(0xffffffu, cell.index);
        Assert.Equal(0xffu, cell.count);
        cell.count = 1;
        Assert.Equal(0xffffffu, cell.index);
        Assert.Equal(1u, cell.count);

        rcSpan span = default;
        span.smin = 0x1fff;
        span.smax = 0x1fff;
        span.area = 0x3f;
        Assert.Equal(0x1fffu, span.smin);
        Assert.Equal(0x1fffu, span.smax);
        Assert.Equal(0x3fu, span.area);
        span.smax = 7;
        Assert.Equal(0x1fffu, span.smin);
        Assert.Equal(7u, span.smax);
        Assert.Equal(0x3fu, span.area);
    }

    /// THE PACKING AGREES WITH THE LIBRARY'S, which the case above cannot show on its own: it
    /// only proves the properties agree with each other. rcSetCon is native code writing the con
    /// field, and rcGetCon is native code reading it, so a round trip through both tells whether
    /// C# put the bits where C expects them.
    [Fact]
    public void TheLibraryAndTheBindingAgreeOnWhereTheBitsAre()
    {
        rcCompactSpan span = default;
        span.y = 1234;
        span.reg = 4321;
        span.h = 0x2a;

        rcSetCon(&span, 0, 5);
        rcSetCon(&span, 1, 9);
        rcSetCon(&span, 2, RC_NOT_CONNECTED);
        rcSetCon(&span, 3, 17);

        Assert.Equal(5, rcGetCon(&span, 0));
        Assert.Equal(9, rcGetCon(&span, 1));
        Assert.Equal(RC_NOT_CONNECTED, rcGetCon(&span, 2));
        Assert.Equal(17, rcGetCon(&span, 3));

        // The neighbours native code wrote are in the field this binding calls con, and the
        // fields on either side of it were not touched by any of that.
        Assert.NotEqual(0u, span.con);
        Assert.Equal(1234, span.y);
        Assert.Equal(4321, span.reg);
        Assert.Equal(0x2au, span.h);

        // And the four directions are the four the library knows, each its own offset.
        Assert.Equal(-1, rcGetDirOffsetX(0));
        Assert.Equal(0, rcGetDirOffsetY(0));
        Assert.Equal(0, rcGetDirForOffset(rcGetDirOffsetX(0), rcGetDirOffsetY(0)));
        Assert.Equal(2, rcGetDirForOffset(rcGetDirOffsetX(2), rcGetDirOffsetY(2)));
    }

    [Fact]
    public void TheConfigurationStructureIsTheCOnesSize()
    {
        // 92 bytes: four ints, two floats, two inline float triples, then the agent and
        // simplification fields. An [InlineArray] that was an array instead would make this 8
        // bytes of pointer twice over and every offset after bmin would move.
        Assert.Equal(92, sizeof(rcConfig));
        Assert.Equal(12, sizeof(rcFloat3));
        Assert.Equal(32, sizeof(dtPoly));
        Assert.Equal(16, sizeof(dtBVNode));
        Assert.Equal(36, sizeof(dtOffMeshConnection));
    }

    /// THE WRAPPER'S CONTEXT TIMES NOTHING, and this is the case that says so.
    ///
    /// rcContext's timing and logging are VIRTUAL methods a host overrides (doStartTimer,
    /// doGetAccumulatedTime, doLog), and the wrapper's rcContextC overrides none of them: it
    /// subclasses rcContext to pass the two enable flags and adds nothing. So every timer entry
    /// point below is reachable and inert, and getAccumulatedTime answers -1 whatever is done
    /// to it. The Beef binding has the same surface and never said this; it is the wrapper's
    /// shape rather than either binding's, and a caller wanting Recast's timings has to add an
    /// override on the native side.
    [Fact]
    public void TheContextSTimersAreReachableAndInert()
    {
        rcContextOpaque* ctx = rcCreateContext(1, 1);
        Assert.True(ctx != null);
        try
        {
            Assert.Equal(-1, rcContextGetAccumulatedTime(ctx, rcTimerLabel.RC_TIMER_TEMP));
            rcContextStartTimer(ctx, rcTimerLabel.RC_TIMER_TOTAL);
            rcContextStopTimer(ctx, rcTimerLabel.RC_TIMER_TOTAL);
            Assert.Equal(-1, rcContextGetAccumulatedTime(ctx, rcTimerLabel.RC_TIMER_TOTAL));

            // And the rest of the surface takes what it is given without complaint.
            rcContextResetTimers(ctx);
            rcContextEnableTimer(ctx, 0);
            rcContextEnableLog(ctx, 0);
            rcContextResetLog(ctx);
            Assert.Equal(-1, rcContextGetAccumulatedTime(ctx, rcTimerLabel.RC_TIMER_TOTAL));
        }
        finally
        {
            rcDestroyContext(ctx);
        }
    }

    [Fact]
    public void TheWholeBuildTurnsAFloorIntoAPolygonMesh()
    {
        Build build = default;
        try
        {
            build = BuildFloor();

            // The grid is the floor's size over the cell size, which is the arithmetic every
            // later count depends on: 10 metres at 0.3 is 33 cells plus the border twice.
            Assert.Equal(build.GridWidth, rcHeightfieldGetWidth(build.Heightfield));
            Assert.Equal(build.GridHeight, rcHeightfieldGetHeight(build.Heightfield));

            // A floor of two triangles rasterises to one span per column it covers, which is
            // MOST of the grid and not all of it: 10 metres at 0.3 is 33.33 cells, the grid
            // rounds to 33 by 33, and the outer ring the floor only partly covers takes no
            // span. 961 columns here, which is 31 by 31, measured rather than reasoned out.
            rcContextOpaque* ctx = build.Context;
            int spans = rcGetHeightFieldSpanCount(ctx, build.Heightfield);
            int columns = build.GridWidth * build.GridHeight;
            Assert.True((spans > columns * 8 / 10) && (spans <= columns),
                $"{spans} spans over {columns} columns");
            Assert.Equal(961, spans);

            // The compact heightfield keeps those spans and remembers the agent it was built
            // for.
            Assert.Equal(spans, rcCompactHeightfieldGetSpanCount(build.Compact));
            Assert.Equal(build.WalkableHeight,
                rcCompactHeightfieldGetWalkableHeight(build.Compact));

            // The distance field exists only once it is asked for, and then has a maximum.
            Assert.True(rcCompactHeightfieldGetDist(build.Compact) != null);
            Assert.True(rcCompactHeightfieldGetMaxDistance(build.Compact) > 0);

            // One flat floor is one region, so one contour, and it is a closed ring.
            Assert.Equal(1, rcContourSetGetNConts(build.Contours));
            rcContour* contour = rcContourSetGetConts(build.Contours);
            Assert.True(contour->nverts >= 4, $"{contour->nverts} contour vertices");
            Assert.True(contour->nrverts >= contour->nverts, "raw vertices are not fewer");

            // And the polygon mesh is what Detour will be built from.
            Assert.True(rcPolyMeshGetNPolys(build.PolyMesh) >= 1);
            Assert.True(rcPolyMeshGetNVerts(build.PolyMesh) >= 4);
            Assert.Equal(6, rcPolyMeshGetNvp(build.PolyMesh));
            Assert.True(rcPolyMeshDetailGetNTris(build.Detail) >= 2);

            // The mesh covers the floor, in world units, which is the check that the bounds
            // went in and came back through the right arguments.
            float* bmin = stackalloc float[3];
            float* bmax = stackalloc float[3];
            rcPolyMeshGetBMin(build.PolyMesh, bmin);
            rcPolyMeshGetBMax(build.PolyMesh, bmax);
            Assert.True(bmin[0] <= 0.5f, $"bmin.x {bmin[0]}");
            Assert.True(bmax[0] >= 9.5f, $"bmax.x {bmax[0]}");
            Assert.True(bmax[2] >= 9.5f, $"bmax.z {bmax[2]}");

            // Every polygon is walkable: that is what marking by slope did.
            byte* areas = rcPolyMeshGetAreas(build.PolyMesh);
            for (int i = 0; i < rcPolyMeshGetNPolys(build.PolyMesh); i++)
            {
                Assert.Equal(RC_WALKABLE_AREA, areas[i]);
            }
        }
        finally
        {
            build.Dispose();
        }
    }

    [Fact]
    public void ANavMeshBuiltFromItFindsAPathAcrossTheFloor()
    {
        Build build = default;
        dtNavMeshOpaque* navmesh = null;
        dtNavMeshQueryOpaque* query = null;
        dtQueryFilterOpaque* filter = null;
        try
        {
            build = BuildFloor();
            navmesh = CreateNavMesh(build);
            Assert.True(navmesh != null);

            // One tile, the polygons of the mesh just built.
            Assert.True(dtNavMeshGetMaxTiles(navmesh) >= 1);
            dtMeshTile* tile = dtNavMeshGetTile(navmesh, 0);
            Assert.True(tile != null);
            Assert.True(tile->header != null);
            Assert.Equal(DT_NAVMESH_MAGIC, tile->header->magic);
            Assert.Equal(DT_NAVMESH_VERSION, tile->header->version);
            Assert.Equal(rcPolyMeshGetNPolys(build.PolyMesh), tile->header->polyCount);

            query = dtAllocNavMeshQuery();
            Assert.True(dtStatusSucceed(dtNavMeshQueryInit(query, navmesh, 2048)) != 0);

            filter = dtAllocQueryFilter();
            dtQueryFilterSetIncludeFlags(filter, 0xffff);
            dtQueryFilterSetExcludeFlags(filter, 0);

            // Two opposite corners, a metre in from the edge so erosion has not taken them.
            float* start = stackalloc float[3] { 1.0f, 0.0f, 1.0f };
            float* end = stackalloc float[3] { 9.0f, 0.0f, 9.0f };
            float* extents = stackalloc float[3] { 2.0f, 4.0f, 2.0f };

            uint startRef = 0;
            uint endRef = 0;
            float* startNearest = stackalloc float[3];
            float* endNearest = stackalloc float[3];
            Assert.True(dtStatusSucceed(dtNavMeshQueryFindNearestPoly(query, start, extents,
                filter, &startRef, startNearest)) != 0);
            Assert.True(dtStatusSucceed(dtNavMeshQueryFindNearestPoly(query, end, extents,
                filter, &endRef, endNearest)) != 0);
            Assert.NotEqual(0u, startRef);
            Assert.NotEqual(0u, endRef);
            Assert.True(dtNavMeshIsValidPolyRef(navmesh, startRef) != 0);

            // The corridor, then the points to walk.
            uint* path = stackalloc uint[64];
            int pathCount = 0;
            Assert.True(dtStatusSucceed(dtNavMeshQueryFindPath(query, startRef, endRef, start,
                end, filter, path, &pathCount, 64)) != 0);
            Assert.True(pathCount >= 1, $"{pathCount} polygons in the corridor");
            Assert.Equal(startRef, path[0]);

            float* straight = stackalloc float[64 * 3];
            byte* straightFlags = stackalloc byte[64];
            uint* straightRefs = stackalloc uint[64];
            int straightCount = 0;
            Assert.True(dtStatusSucceed(dtNavMeshQueryFindStraightPath(query, start, end, path,
                pathCount, straight, straightFlags, straightRefs, &straightCount, 64, 0)) != 0);
            Assert.True(straightCount >= 2, $"{straightCount} points");

            // It starts where asked and ends at the target, which is the proof the path is a
            // path and not a buffer of zeroes.
            Assert.Equal(1.0f, straight[0], 0.5f);
            Assert.Equal(1.0f, straight[2], 0.5f);
            Assert.Equal(9.0f, straight[((straightCount - 1) * 3) + 0], 0.5f);
            Assert.Equal(9.0f, straight[((straightCount - 1) * 3) + 2], 0.5f);

            // A flag per point, the last one being the end.
            Assert.True((straightFlags[straightCount - 1]
                & (byte)dtStraightPathFlags.DT_STRAIGHTPATH_END) != 0);

            // And a wall is where the floor ends: from the middle, the nearest edge is about
            // five metres off, less the agent's radius.
            float* middle = stackalloc float[3] { 5.0f, 0.0f, 5.0f };
            float hitDist = 0.0f;
            float* hitPos = stackalloc float[3];
            float* hitNormal = stackalloc float[3];
            uint middleRef = 0;
            float* middleNearest = stackalloc float[3];
            _ = dtNavMeshQueryFindNearestPoly(query, middle, extents, filter, &middleRef,
                middleNearest);
            Assert.True(dtStatusSucceed(dtNavMeshQueryFindDistanceToWall(query, middleRef,
                middle, 20.0f, filter, &hitDist, hitPos, hitNormal)) != 0);
            Assert.True((hitDist > 2.0f) && (hitDist < 5.5f), $"{hitDist} to the wall");
        }
        finally
        {
            if (filter != null)
            {
                dtFreeQueryFilter(filter);
            }

            if (query != null)
            {
                dtFreeNavMeshQuery(query);
            }

            if (navmesh != null)
            {
                dtFreeNavMesh(navmesh);
            }

            build.Dispose();
        }
    }

    [Fact]
    public void ACrowdAgentStepsTowardsItsTarget()
    {
        Build build = default;
        dtNavMeshOpaque* navmesh = null;
        dtCrowdOpaque* crowd = null;
        try
        {
            build = BuildFloor();
            navmesh = CreateNavMesh(build);
            crowd = dtAllocCrowd();
            Assert.True(dtCrowdInit(crowd, 8, 0.6f, navmesh) != 0);

            // The capacity is what was asked for, and the avoidance sets are there to read.
            Assert.Equal(8, dtCrowdGetAgentCount(crowd));
            Assert.True(dtCrowdGetObstacleAvoidanceParams(crowd, 0) != null);

            dtCrowdAgentParams agentParams = default;
            agentParams.radius = 0.6f;
            agentParams.height = 2.0f;
            agentParams.maxAcceleration = 8.0f;
            agentParams.maxSpeed = 3.5f;
            agentParams.collisionQueryRange = 0.6f * 12.0f;
            agentParams.pathOptimizationRange = 0.6f * 30.0f;
            agentParams.updateFlags = (byte)(dtCrowdUpdateFlags.DT_CROWD_ANTICIPATE_TURNS
                | dtCrowdUpdateFlags.DT_CROWD_OBSTACLE_AVOIDANCE
                | dtCrowdUpdateFlags.DT_CROWD_OPTIMIZE_VIS
                | dtCrowdUpdateFlags.DT_CROWD_OPTIMIZE_TOPO);

            float* spawn = stackalloc float[3] { 2.0f, 0.0f, 2.0f };
            int idx = dtCrowdAddAgent(crowd, spawn, &agentParams);
            Assert.True(idx >= 0, "the crowd took the agent");
            Assert.True(dtCrowdAgentIsActive(crowd, idx) != 0);
            Assert.Equal((byte)dtCrowdAgentState.DT_CROWDAGENT_STATE_WALKING,
                dtCrowdAgentGetState(crowd, idx));

            // THE CROWD'S OWN QUERY snaps the target, which is the whole reason that accessor
            // exists: a polygon reference from another query is not one this crowd will steer
            // against.
            dtNavMeshQueryOpaque* crowdQuery = dtCrowdGetNavMeshQuery(crowd);
            Assert.True(crowdQuery != null);
            float* extents = stackalloc float[3];
            dtCrowdGetQueryHalfExtents(crowd, extents);
            Assert.True(extents[0] > 0.0f);

            float* target = stackalloc float[3] { 8.0f, 0.0f, 8.0f };
            uint targetRef = 0;
            float* targetNearest = stackalloc float[3];
            dtQueryFilterOpaque* filter = dtCrowdGetEditableFilter(crowd, 0);
            dtQueryFilterSetIncludeFlags(filter, 0xffff);
            Assert.True(dtStatusSucceed(dtNavMeshQueryFindNearestPoly(crowdQuery, target,
                extents, filter, &targetRef, targetNearest)) != 0);
            Assert.NotEqual(0u, targetRef);
            Assert.True(dtCrowdRequestMoveTarget(crowd, idx, targetRef, targetNearest) != 0);

            float* before = stackalloc float[3];
            dtCrowdAgentGetPosition(crowd, idx, before);
            float startDistance = Distance(before, targetNearest);

            // A second of steering at 60Hz, which is plenty to leave the spawn behind.
            for (int step = 0; step < 60; step++)
            {
                dtCrowdUpdate(crowd, 1.0f / 60.0f, null);
            }

            float* after = stackalloc float[3];
            dtCrowdAgentGetPosition(crowd, idx, after);
            float endDistance = Distance(after, targetNearest);
            Assert.True(endDistance < startDistance - 0.5f,
                $"the agent went from {startDistance} to {endDistance} off the target");

            // It is steering towards the target rather than wandering: the request stands, and
            // the corners it is following lead somewhere.
            Assert.Equal((byte)dtMoveRequestState.DT_CROWDAGENT_TARGET_VALID,
                dtCrowdAgentGetTargetState(crowd, idx));
            Assert.Equal(targetRef, dtCrowdAgentGetTargetRef(crowd, idx));
            Assert.True(dtCrowdAgentGetCornerCount(crowd, idx) >= 1);
            Assert.True(dtCrowdAgentGetDesiredSpeed(crowd, idx) > 0.0f);

            int* active = stackalloc int[8];
            Assert.Equal(1, dtCrowdGetActiveAgents(crowd, active, 8));
            Assert.Equal(idx, active[0]);

            dtCrowdRemoveAgent(crowd, idx);
            Assert.True(dtCrowdAgentIsActive(crowd, idx) == 0);
        }
        finally
        {
            if (crowd != null)
            {
                dtFreeCrowd(crowd);
            }

            if (navmesh != null)
            {
                dtFreeNavMesh(navmesh);
            }

            build.Dispose();
        }
    }

    [Fact]
    public void AQueryFilterKeepsWhatItIsGiven()
    {
        dtQueryFilterOpaque* filter = dtAllocQueryFilter();
        try
        {
            dtQueryFilterSetIncludeFlags(filter, 0x0003);
            dtQueryFilterSetExcludeFlags(filter, 0x0010);
            Assert.Equal((ushort)0x0003, dtQueryFilterGetIncludeFlags(filter));
            Assert.Equal((ushort)0x0010, dtQueryFilterGetExcludeFlags(filter));

            // Every area costs 1 until told otherwise, and the index is an area id.
            Assert.Equal(1.0f, dtQueryFilterGetAreaCost(filter, 0));
            dtQueryFilterSetAreaCost(filter, 3, 4.5f);
            Assert.Equal(4.5f, dtQueryFilterGetAreaCost(filter, 3));
            Assert.Equal(1.0f, dtQueryFilterGetAreaCost(filter, 4));
        }
        finally
        {
            dtFreeQueryFilter(filter);
        }
    }

    /// The tile cache's three collaborators are C++ interfaces, and the wrapper's factories are
    /// the only way a binding can supply them. This is the case that proves the defaults work
    /// and that an obstacle queued through them comes back.
    [Fact]
    public void ATileCacheTakesAnObstacleThroughTheDefaultCollaborators()
    {
        dtTileCacheAllocOpaque* alloc = dtCreateDefaultTileCacheAlloc();
        dtTileCacheCompressorOpaque* comp = dtCreateDefaultTileCacheCompressor();
        dtTileCacheMeshProcessOpaque* proc = dtCreateDefaultTileCacheMeshProcess();
        dtTileCacheOpaque* cache = dtAllocTileCache();
        try
        {
            Assert.True(alloc != null);
            Assert.True(comp != null);
            Assert.True(proc != null);

            dtTileCacheParams parameters = default;
            parameters.orig[0] = 0.0f;
            parameters.orig[1] = 0.0f;
            parameters.orig[2] = 0.0f;
            parameters.cs = 0.3f;
            parameters.ch = 0.2f;
            parameters.width = 48;
            parameters.height = 48;
            parameters.walkableHeight = 2.0f;
            parameters.walkableRadius = 0.6f;
            parameters.walkableClimb = 0.9f;
            parameters.maxSimplificationError = 1.3f;
            parameters.maxTiles = 32;
            parameters.maxObstacles = 16;

            Assert.True(dtStatusSucceed(dtTileCacheInit(cache, &parameters, alloc, comp, proc))
                != 0);

            // The parameters come back as given, which is this structure's layout checking out.
            dtTileCacheParams* stored = dtTileCacheGetParams(cache);
            Assert.True(stored != null);
            Assert.Equal(48, stored->width);
            Assert.Equal(16, stored->maxObstacles);
            Assert.Equal(0.3f, stored->cs);

            // Capacity, not occupancy: no tiles were added.
            Assert.Equal(32, dtTileCacheGetTileCount(cache));
            Assert.Equal(16, dtTileCacheGetObstacleCount(cache));

            float* pos = stackalloc float[3] { 4.0f, 0.0f, 4.0f };
            uint obstacle = 0;
            Assert.True(dtStatusSucceed(dtTileCacheAddObstacle(cache, pos, 1.0f, 2.0f,
                &obstacle)) != 0);
            Assert.NotEqual(0u, obstacle);

            // It is QUEUED: the state says so until an update runs, and with no navigation mesh
            // attached there is nothing for it to touch.
            dtTileCacheObstacleInfo info = default;
            bool found = false;
            for (int i = 0; i < dtTileCacheGetObstacleCount(cache); i++)
            {
                if (dtTileCacheGetObstacleInfo(cache, i, &info) != 0)
                {
                    found = true;
                    Assert.Equal((byte)dtObstacleType.DT_OBSTACLE_CYLINDER, info.type);
                    Assert.Equal(1.0f, info.cylinder.radius);
                    Assert.Equal(2.0f, info.cylinder.height);
                    break;
                }
            }

            Assert.True(found, "the obstacle is in the cache");
            Assert.True(dtStatusSucceed(dtTileCacheRemoveObstacle(cache, obstacle)) != 0);
        }
        finally
        {
            dtFreeTileCache(cache);
            dtDestroyTileCacheMeshProcess(proc);
            dtDestroyTileCacheCompressor(comp);
            dtDestroyTileCacheAlloc(alloc);
        }
    }

    [Fact]
    public void TheColourHelpersAgreeWithEachOther()
    {
        Assert.Equal(duRGBA(255, 255, 255, 255), duRGBAf(1.0f, 1.0f, 1.0f, 1.0f));
        Assert.Equal(duRGBA(0, 0, 0, 0), duRGBAf(0.0f, 0.0f, 0.0f, 0.0f));

        // An alpha change leaves the colour alone, which is also where the alpha byte is.
        uint opaque = duRGBA(10, 20, 30, 255);
        uint half = duTransCol(opaque, 128);
        Assert.Equal(opaque & 0x00ffffff, half & 0x00ffffff);
        Assert.Equal(128u, half >> 24);

        // Darkening keeps the alpha and lowers the rest; a lerp of a colour with itself is it.
        uint dark = duDarkenCol(opaque);
        Assert.Equal(opaque >> 24, dark >> 24);
        Assert.True((dark & 0xff) < (opaque & 0xff));
        Assert.Equal(opaque, duLerpCol(opaque, opaque, 128));

        // Six face colours, the top brighter than the sides, which is what a box draw takes.
        uint* faces = stackalloc uint[6];
        duCalcBoxColors(faces, duRGBA(200, 200, 200, 255), duRGBA(100, 100, 100, 255));
        Assert.NotEqual(faces[0], faces[1]);
    }

    /// duDebugDraw is an abstract class upstream, so the whole of this binding's drawing side is
    /// a sink of function pointers. This is the case that proves one reaches managed code: the
    /// library draws a box, and the counters below move.
    [Fact]
    public void ADebugDrawSinkReceivesWhatTheLibraryDraws()
    {
        s_begins = 0;
        s_vertices = 0;
        s_ends = 0;

        duDebugDrawOpaque* dd = duCreateDebugDraw(null, &OnDepthMask, &OnTexture, &OnBegin,
            &OnVertex, &OnVertexUV, &OnEnd);
        try
        {
            Assert.True(dd != null);
            duDebugDrawBoxWire(dd, 0.0f, 0.0f, 0.0f, 1.0f, 1.0f, 1.0f, duRGBA(255, 0, 0, 255),
                1.0f);

            // A wire box is one batch of lines: 12 edges, two vertices each.
            Assert.Equal(1, s_begins);
            Assert.Equal(1, s_ends);
            Assert.Equal(24, s_vertices);

            // And a grid is a batch of its own, which shows the sink is reused rather than
            // consumed.
            duDebugDrawGridXZ(dd, 0.0f, 0.0f, 0.0f, 4, 4, 1.0f, duRGBA(0, 255, 0, 255), 1.0f);
            Assert.Equal(2, s_begins);
            Assert.True(s_vertices > 24);
        }
        finally
        {
            duDestroyDebugDraw(dd);
        }
    }

    // ---- The draw sink ---------------------------------------------------------------------

    private static int s_begins;
    private static int s_vertices;
    private static int s_ends;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDepthMask(void* userData, int state)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTexture(void* userData, int state)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnBegin(void* userData, duDebugDrawPrimitives prim, float size) =>
        s_begins++;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnVertex(void* userData, float x, float y, float z, uint color) =>
        s_vertices++;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnVertexUV(void* userData, float x, float y, float z, uint color,
        float u, float v) => s_vertices++;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEnd(void* userData) => s_ends++;

    // ---- The fixture ----------------------------------------------------------------------

    /// Everything one build owns, so a case can read any stage and one Dispose frees the lot in
    /// the order Recast wants (the products first, the context last).
    private struct Build : IDisposable
    {
        public rcContextOpaque* Context;
        public rcHeightfieldOpaque* Heightfield;
        public rcCompactHeightfieldOpaque* Compact;
        public rcContourSetOpaque* Contours;
        public rcPolyMeshOpaque* PolyMesh;
        public rcPolyMeshDetailOpaque* Detail;
        public int GridWidth;
        public int GridHeight;
        public int WalkableHeight;
        public float CellSize;
        public float CellHeight;

        public void Dispose()
        {
            if (Detail != null)
            {
                rcFreePolyMeshDetail(Detail);
                Detail = null;
            }

            if (PolyMesh != null)
            {
                rcFreePolyMesh(PolyMesh);
                PolyMesh = null;
            }

            if (Contours != null)
            {
                rcFreeContourSet(Contours);
                Contours = null;
            }

            if (Compact != null)
            {
                rcFreeCompactHeightfield(Compact);
                Compact = null;
            }

            if (Heightfield != null)
            {
                rcFreeHeightField(Heightfield);
                Heightfield = null;
            }

            if (Context != null)
            {
                rcDestroyContext(Context);
                Context = null;
            }
        }
    }

    /// The floor, built the way Recast's own demo builds a level: rasterise, filter, compact,
    /// erode, partition, trace, triangulate, detail. Every step is checked, because a step that
    /// quietly fails leaves the next one with nothing and the failure reads as an empty mesh.
    private static Build BuildFloor()
    {
        Build build = default;
        build.CellSize = 0.3f;
        build.CellHeight = 0.2f;
        build.WalkableHeight = 10;

        float* bmin = stackalloc float[3];
        float* bmax = stackalloc float[3];
        fixed (float* verts = FloorVerts)
        {
            rcCalcBounds(verts, 4, bmin, bmax);

            // A flat floor has no height at all, and a heightfield needs some: Recast's own
            // demo pads the bounds the same way.
            bmax[1] = bmin[1] + 2.0f;

            int gridWidth = 0;
            int gridHeight = 0;
            rcCalcGridSize(bmin, bmax, build.CellSize, &gridWidth, &gridHeight);
            build.GridWidth = gridWidth;
            build.GridHeight = gridHeight;

            build.Context = rcCreateContext(0, 0);
            build.Heightfield = rcAllocHeightfield();
            Assert.True(rcCreateHeightfield(build.Context, build.Heightfield, gridWidth,
                gridHeight, bmin, bmax, build.CellSize, build.CellHeight) != 0,
                "the heightfield was created");

            byte* triAreas = stackalloc byte[2];
            fixed (int* tris = FloorTris)
            {
                rcMarkWalkableTriangles(build.Context, 45.0f, verts, 4, tris, 2, triAreas);
                Assert.Equal(RC_WALKABLE_AREA, triAreas[0]);
                Assert.Equal(RC_WALKABLE_AREA, triAreas[1]);
                Assert.True(rcRasterizeTriangles(build.Context, verts, 4, tris, triAreas, 2,
                    build.Heightfield, 1) != 0, "the triangles were rasterised");
            }

            rcFilterLowHangingWalkableObstacles(build.Context, 1, build.Heightfield);
            rcFilterLedgeSpans(build.Context, build.WalkableHeight, 1, build.Heightfield);
            rcFilterWalkableLowHeightSpans(build.Context, build.WalkableHeight,
                build.Heightfield);

            build.Compact = rcAllocCompactHeightfield();
            Assert.True(rcBuildCompactHeightfield(build.Context, build.WalkableHeight, 1,
                build.Heightfield, build.Compact) != 0, "the compact heightfield was built");
            Assert.True(rcErodeWalkableArea(build.Context, 2, build.Compact) != 0,
                "the walkable area was eroded");
            Assert.True(rcBuildDistanceField(build.Context, build.Compact) != 0,
                "the distance field was built");
            Assert.True(rcBuildRegions(build.Context, build.Compact, 0, 8, 20) != 0,
                "the regions were built");

            build.Contours = rcAllocContourSet();
            Assert.True(rcBuildContours(build.Context, build.Compact, 1.3f, 12, build.Contours,
                (int)rcBuildContoursFlags.RC_CONTOUR_TESS_WALL_EDGES) != 0,
                "the contours were traced");

            build.PolyMesh = rcAllocPolyMesh();
            Assert.True(rcBuildPolyMesh(build.Context, build.Contours, 6, build.PolyMesh) != 0,
                "the polygon mesh was built");

            build.Detail = rcAllocPolyMeshDetail();
            Assert.True(rcBuildPolyMeshDetail(build.Context, build.PolyMesh, build.Compact,
                6.0f * build.CellSize, build.CellSize, build.Detail) != 0,
                "the detail mesh was built");
        }

        return build;
    }

    /// One tile's worth of navigation mesh from a finished build. The DATA IS DETOUR'S after
    /// this: the tile is added with DT_TILE_FREE_DATA, so freeing the mesh frees it.
    private static dtNavMeshOpaque* CreateNavMesh(Build build)
    {
        dtNavMeshCreateParams parameters = default;
        parameters.verts = rcPolyMeshGetVerts(build.PolyMesh);
        parameters.vertCount = rcPolyMeshGetNVerts(build.PolyMesh);
        parameters.polys = rcPolyMeshGetPolys(build.PolyMesh);
        parameters.polyAreas = rcPolyMeshGetAreas(build.PolyMesh);
        parameters.polyFlags = rcPolyMeshGetFlags(build.PolyMesh);
        parameters.polyCount = rcPolyMeshGetNPolys(build.PolyMesh);
        parameters.nvp = rcPolyMeshGetNvp(build.PolyMesh);
        parameters.detailMeshes = rcPolyMeshDetailGetMeshes(build.Detail);
        parameters.detailVerts = rcPolyMeshDetailGetVerts(build.Detail);
        parameters.detailVertsCount = rcPolyMeshDetailGetNVerts(build.Detail);
        parameters.detailTris = rcPolyMeshDetailGetTris(build.Detail);
        parameters.detailTriCount = rcPolyMeshDetailGetNTris(build.Detail);
        parameters.walkableHeight = build.WalkableHeight * build.CellHeight;
        parameters.walkableRadius = 2.0f * build.CellSize;
        parameters.walkableClimb = build.CellHeight;
        parameters.cs = build.CellSize;
        parameters.ch = build.CellHeight;
        parameters.buildBvTree = 1;

        float* bmin = stackalloc float[3];
        float* bmax = stackalloc float[3];
        rcPolyMeshGetBMin(build.PolyMesh, bmin);
        rcPolyMeshGetBMax(build.PolyMesh, bmax);
        for (int i = 0; i < 3; i++)
        {
            parameters.bmin[i] = bmin[i];
            parameters.bmax[i] = bmax[i];
        }

        // EVERY POLYGON GETS A FLAG, because a query filter's include flags are tested against
        // it: a mesh of unflagged polygons answers every query with nothing, which is the
        // easiest way to think a navmesh is broken when it is only invisible to the filter.
        ushort* flags = rcPolyMeshGetFlags(build.PolyMesh);
        for (int i = 0; i < parameters.polyCount; i++)
        {
            flags[i] = 1;
        }

        byte* data = null;
        int dataSize = 0;
        Assert.True(dtCreateNavMeshData(&parameters, &data, &dataSize) != 0,
            "the tile data was built");
        Assert.True(data != null);
        Assert.True(dataSize > 0);

        dtNavMeshOpaque* navmesh = dtAllocNavMesh();
        uint status = dtNavMeshInitSingle(navmesh, data, dataSize,
            (int)dtTileFlags.DT_TILE_FREE_DATA);
        Assert.True(dtStatusSucceed(status) != 0, "the mesh took the tile");
        return navmesh;
    }

    private static float Distance(float* a, float* b)
    {
        float dx = a[0] - b[0];
        float dy = a[1] - b[1];
        float dz = a[2] - b[2];
        return MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }
}
