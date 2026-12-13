using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RecastNavigation;

/*
 * DetourCrowd - many agents steering over one navigation mesh: path corridors, local avoidance
 * and the move requests that drive them.
 *
 * Source: https://github.com/recastnavigation/recastnavigation
 * License: zlib (recastnavigation/License.txt)
 *
 * Through the C wrapper (`recastnavigation-c/DetourCrowd-c`), as the rest is.
 *
 * AN AGENT IS AN INDEX, not a pointer. dtCrowdAgent is a C++ type with a dtPathCorridor and a
 * dtLocalBoundary in it, neither of which crosses an ABI, so the wrapper exposes an agent
 * through accessors taking the crowd and the index. That is why there is no dtCrowdAgent struct
 * below and why reading a position is a call rather than a field.
 */

/// Whether an agent is on the mesh, crossing an off mesh connection, or not in play.
public enum dtCrowdAgentState
{
    DT_CROWDAGENT_STATE_INVALID,
    DT_CROWDAGENT_STATE_WALKING,
    DT_CROWDAGENT_STATE_OFFMESH,
}

/// How far an agent's move request has got, which is what tells a caller whether it is walking
/// towards the target or still waiting for a path.
public enum dtMoveRequestState
{
    DT_CROWDAGENT_TARGET_NONE = 0,
    DT_CROWDAGENT_TARGET_FAILED,
    DT_CROWDAGENT_TARGET_VALID,
    DT_CROWDAGENT_TARGET_REQUESTING,
    DT_CROWDAGENT_TARGET_WAITING_FOR_QUEUE,
    DT_CROWDAGENT_TARGET_WAITING_FOR_PATH,
    DT_CROWDAGENT_TARGET_VELOCITY,
}

/// Which parts of the steering an agent takes part in.
[Flags]
public enum dtCrowdUpdateFlags
{
    DT_CROWD_ANTICIPATE_TURNS = 1,
    DT_CROWD_OBSTACLE_AVOIDANCE = 2,
    DT_CROWD_SEPARATION = 4,
    DT_CROWD_OPTIMIZE_VIS = 8,
    DT_CROWD_OPTIMIZE_TOPO = 16,
}

/// One neighbour an agent is steering around, and how far off it is.
[StructLayout(LayoutKind.Sequential)]
public struct dtCrowdNeighbour
{
    public int idx;
    public float dist;
}

/// How hard local avoidance works and what it weighs, one of eight sets a crowd holds.
[StructLayout(LayoutKind.Sequential)]
public struct dtObstacleAvoidanceParams
{
    public float velBias;
    public float weightDesVel;
    public float weightCurVel;
    public float weightSide;
    public float weightToi;
    public float horizTime;
    public byte gridSize;
    public byte adaptiveDivs;
    public byte adaptiveRings;
    public byte adaptiveDepth;
}

/// What one agent is: its size, how fast it moves, how far it looks, and which of the crowd's
/// avoidance and filter sets it uses.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct dtCrowdAgentParams
{
    public float radius;
    public float height;
    public float maxAcceleration;
    public float maxSpeed;
    public float collisionQueryRange;
    public float pathOptimizationRange;
    public float separationWeight;

    /// dtCrowdUpdateFlags, as the one byte the C structure holds.
    public byte updateFlags;

    public byte obstacleAvoidanceType;
    public byte queryFilterType;

    /// The caller's, carried and never touched.
    public void* userData;
}

/// What a debug draw of one agent's steering needs, and where the avoidance samples go.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct dtCrowdAgentDebugInfo
{
    public int idx;
    public dtFloat3 optStart;
    public dtFloat3 optEnd;

    /// The sample sink, or null to collect none.
    public dtObstacleAvoidanceDebugDataOpaque* vod;
}

/// A crowd. Opaque: the wrapper owns it.
public struct dtCrowdOpaque
{
}

/// Where local avoidance records the velocities it sampled. Opaque.
public struct dtObstacleAvoidanceDebugDataOpaque
{
}

/// DetourCrowd's flat C surface, as `recastnavigation-c` exports it.
public static unsafe partial class DetourCrowd
{
    public const string LibraryName = Recast.LibraryName;

    public const int DT_CROWDAGENT_MAX_NEIGHBOURS = 6;
    public const int DT_CROWDAGENT_MAX_CORNERS = 4;
    public const int DT_CROWD_MAX_OBSTAVOIDANCE_PARAMS = 8;
    public const int DT_CROWD_MAX_QUERY_FILTER_TYPE = 16;

    // ---- The crowd -------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocCrowd")]
    public static partial dtCrowdOpaque* dtAllocCrowd();

    [LibraryImport(LibraryName, EntryPoint = "C_dtFreeCrowd")]
    public static partial void dtFreeCrowd(dtCrowdOpaque* crowd);

    /// The mesh must outlive the crowd: the crowd keeps its own query over it.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdInit")]
    public static partial int dtCrowdInit(dtCrowdOpaque* crowd, int maxAgents,
        float maxAgentRadius, dtNavMeshOpaque* nav);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdSetObstacleAvoidanceParams")]
    public static partial void dtCrowdSetObstacleAvoidanceParams(dtCrowdOpaque* crowd, int idx,
        dtObstacleAvoidanceParams* parameters);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetObstacleAvoidanceParams")]
    public static partial dtObstacleAvoidanceParams* dtCrowdGetObstacleAvoidanceParams(
        dtCrowdOpaque* crowd, int idx);

    // ---- Agents ----------------------------------------------------------------------------

    /// The agent's index, or -1 when the crowd is full.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAddAgent")]
    public static partial int dtCrowdAddAgent(dtCrowdOpaque* crowd, float* pos,
        dtCrowdAgentParams* parameters);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdUpdateAgentParameters")]
    public static partial void dtCrowdUpdateAgentParameters(dtCrowdOpaque* crowd, int idx,
        dtCrowdAgentParams* parameters);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdRemoveAgent")]
    public static partial void dtCrowdRemoveAgent(dtCrowdOpaque* crowd, int idx);

    /// The agent CAPACITY, not the number active: an index below it may hold no agent.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetAgentCount")]
    public static partial int dtCrowdGetAgentCount(dtCrowdOpaque* crowd);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentIsActive")]
    public static partial int dtCrowdAgentIsActive(dtCrowdOpaque* crowd, int idx);

    /// A dtCrowdAgentState.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetState")]
    public static partial byte dtCrowdAgentGetState(dtCrowdOpaque* crowd, int idx);

    /// Nonzero when the agent is following a PARTIAL path: it is walking as close as it can get.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentIsPartial")]
    public static partial int dtCrowdAgentIsPartial(dtCrowdOpaque* crowd, int idx);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetPosition")]
    public static partial void dtCrowdAgentGetPosition(dtCrowdOpaque* crowd, int idx,
        float* pos);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetDesiredVelocity")]
    public static partial void dtCrowdAgentGetDesiredVelocity(dtCrowdOpaque* crowd, int idx,
        float* dvel);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetVelocity")]
    public static partial void dtCrowdAgentGetVelocity(dtCrowdOpaque* crowd, int idx,
        float* vel);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetParams")]
    public static partial void dtCrowdAgentGetParams(dtCrowdOpaque* crowd, int idx,
        dtCrowdAgentParams* parameters);

    /// The crowd's current speed INTENT for the agent, which is not the length of either
    /// velocity: it is recorded before obstacle avoidance rewrites the desired one.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetDesiredSpeed")]
    public static partial float dtCrowdAgentGetDesiredSpeed(dtCrowdOpaque* crowd, int idx);

    /// The crowd's OWN query, so a caller snaps a target with exactly the query the crowd will
    /// steer against.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetNavMeshQuery")]
    public static partial dtNavMeshQueryOpaque* dtCrowdGetNavMeshQuery(dtCrowdOpaque* crowd);

    // ---- The corners an agent is steering through ------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetCornerCount")]
    public static partial int dtCrowdAgentGetCornerCount(dtCrowdOpaque* crowd, int idx);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetCornerVerts")]
    public static partial void dtCrowdAgentGetCornerVerts(dtCrowdOpaque* crowd, int idx,
        float* verts, int maxVerts);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetCornerFlags")]
    public static partial void dtCrowdAgentGetCornerFlags(dtCrowdOpaque* crowd, int idx,
        byte* flags, int maxFlags);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetCornerPolys")]
    public static partial void dtCrowdAgentGetCornerPolys(dtCrowdOpaque* crowd, int idx,
        uint* polys, int maxPolys);

    // ---- The target ------------------------------------------------------------------------

    /// A dtMoveRequestState.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetTargetState")]
    public static partial byte dtCrowdAgentGetTargetState(dtCrowdOpaque* crowd, int idx);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetTargetRef")]
    public static partial uint dtCrowdAgentGetTargetRef(dtCrowdOpaque* crowd, int idx);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdAgentGetTargetPos")]
    public static partial void dtCrowdAgentGetTargetPos(dtCrowdOpaque* crowd, int idx,
        float* pos);

    /// The target has to be a polygon the crowd's own query found: see dtCrowdGetNavMeshQuery.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdRequestMoveTarget")]
    public static partial int dtCrowdRequestMoveTarget(dtCrowdOpaque* crowd, int idx,
        uint polyRef, float* pos);

    /// Steer by velocity instead of towards a point, which is what a player driven agent wants.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdRequestMoveVelocity")]
    public static partial int dtCrowdRequestMoveVelocity(dtCrowdOpaque* crowd, int idx,
        float* vel);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdResetMoveTarget")]
    public static partial int dtCrowdResetMoveTarget(dtCrowdOpaque* crowd, int idx);

    // ---- Running it ------------------------------------------------------------------------

    /// The indices that hold an agent, up to maxAgents; returns how many it wrote.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetActiveAgents")]
    public static partial int dtCrowdGetActiveAgents(dtCrowdOpaque* crowd, int* agents,
        int maxAgents);

    /// One step for every active agent. `debug` may be null, and collects one agent's steering.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdUpdate")]
    public static partial void dtCrowdUpdate(dtCrowdOpaque* crowd, float dt,
        dtCrowdAgentDebugInfo* debug);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetFilter")]
    public static partial dtQueryFilterOpaque* dtCrowdGetFilter(dtCrowdOpaque* crowd, int i);

    /// The same filter, to change: the crowd steers against it from the next update.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetEditableFilter")]
    public static partial dtQueryFilterOpaque* dtCrowdGetEditableFilter(dtCrowdOpaque* crowd,
        int i);

    /// The extents the crowd snaps a position with, which a caller wants when it snaps a target
    /// itself.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetQueryHalfExtents")]
    public static partial void dtCrowdGetQueryHalfExtents(dtCrowdOpaque* crowd,
        float* halfExtents);

    [LibraryImport(LibraryName, EntryPoint = "C_dtCrowdGetVelocitySampleCount")]
    public static partial int dtCrowdGetVelocitySampleCount(dtCrowdOpaque* crowd);

    // ---- Avoidance debug data --------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocObstacleAvoidanceDebugData")]
    public static partial dtObstacleAvoidanceDebugDataOpaque*
        dtAllocObstacleAvoidanceDebugData();

    [LibraryImport(LibraryName, EntryPoint = "C_dtFreeObstacleAvoidanceDebugData")]
    public static partial void dtFreeObstacleAvoidanceDebugData(
        dtObstacleAvoidanceDebugDataOpaque* ptr);

    [LibraryImport(LibraryName, EntryPoint = "C_dtObstacleAvoidanceDebugDataInit")]
    public static partial int dtObstacleAvoidanceDebugDataInit(
        dtObstacleAvoidanceDebugDataOpaque* data, int maxSamples);

    [LibraryImport(LibraryName, EntryPoint = "C_dtObstacleAvoidanceDebugDataReset")]
    public static partial void dtObstacleAvoidanceDebugDataReset(
        dtObstacleAvoidanceDebugDataOpaque* data);

    [LibraryImport(LibraryName, EntryPoint = "C_dtObstacleAvoidanceDebugDataGetSampleCount")]
    public static partial int dtObstacleAvoidanceDebugDataGetSampleCount(
        dtObstacleAvoidanceDebugDataOpaque* data);

    [LibraryImport(LibraryName, EntryPoint = "C_dtObstacleAvoidanceDebugDataGetSampleVelocity")]
    public static partial void dtObstacleAvoidanceDebugDataGetSampleVelocity(
        dtObstacleAvoidanceDebugDataOpaque* data, int i, float* vel);

    [LibraryImport(LibraryName, EntryPoint = "C_dtObstacleAvoidanceDebugDataGetSampleSize")]
    public static partial float dtObstacleAvoidanceDebugDataGetSampleSize(
        dtObstacleAvoidanceDebugDataOpaque* data, int i);

    [LibraryImport(LibraryName, EntryPoint = "C_dtObstacleAvoidanceDebugDataGetSamplePenalty")]
    public static partial float dtObstacleAvoidanceDebugDataGetSamplePenalty(
        dtObstacleAvoidanceDebugDataOpaque* data, int i);
}
