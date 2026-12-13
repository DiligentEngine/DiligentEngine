using System;
using Diligent.Core;
using RecastNavigation;
using static RecastNavigation.Detour;
using static RecastNavigation.DetourCrowd;

namespace Navigation;

/// A crowd bound to ONE mesh: agents steer toward their own targets and avoid one another.
///
/// The mesh is BORROWED and must outlive the crowd. One crowd per mesh, because the backend
/// builds its internal query against a single one.
public sealed unsafe class NavigationCrowd : IDisposable
{
    /// How far around itself an agent looks for neighbours, and how far ahead it optimises
    /// its corridor, both as multiples of its own radius.
    private const float CollisionQueryRadii = 12.0f;
    private const float PathOptimizationRadii = 30.0f;

    /// How hard agents push apart, and which of the backend's avoidance presets they use.
    private const float SeparationWeight = 2.0f;
    private const byte ObstacleAvoidanceType = 3;

    /// Each live agent's index in the backend's crowd. The backend gives a removed agent's
    /// index to the next one added, so callers hold these handles, never the index.
    private readonly HandlePool<NavigationAgentTag, int> m_agents =
        new HandlePool<NavigationAgentTag, int>();

    private dtCrowdOpaque* m_crowd;

    public NavigationCrowd(NavigationMesh? mesh, int maxAgents, float maxAgentRadius)
    {
        if ((mesh == null) || !mesh.IsValid || (maxAgents <= 0))
        {
            return;
        }

        dtCrowdOpaque* crowd = dtAllocCrowd();
        if (crowd == null)
        {
            return;
        }

        float radius = (maxAgentRadius > 0.0f) ? maxAgentRadius : 0.6f;
        if (dtCrowdInit(crowd, maxAgents, radius, mesh.NativeHandle) == 0)
        {
            dtFreeCrowd(crowd);
            return;
        }

        m_crowd = crowd;
    }

    public bool IsValid => m_crowd != null;

    /// Adds an agent, SNAPPED to the nearest polygon. Invalid when the crowd is full, the spawn
    /// is off the mesh, or the crowd itself never came up.
    public NavigationAgentId AddAgent(Float3 position, NavigationAgentParams parameters)
    {
        if (m_crowd == null)
        {
            return NavigationAgentId.Invalid;
        }

        dtCrowdAgentParams ap = default;
        FillParams(ref ap, parameters);
        ap.separationWeight = SeparationWeight;
        ap.obstacleAvoidanceType = ObstacleAvoidanceType;

        float* pos = stackalloc float[3] { position.X, position.Y, position.Z };
        int index = dtCrowdAddAgent(m_crowd, pos, &ap);
        return (index >= 0) ? m_agents.Allocate(index) : NavigationAgentId.Invalid;
    }

    public void RemoveAgent(NavigationAgentId id)
    {
        int agentId = Find(id);
        if ((m_crowd != null) && (agentId >= 0))
        {
            dtCrowdRemoveAgent(m_crowd, agentId);
            _ = m_agents.Free(id);
        }
    }

    /// Updates a LIVE agent's steering profile without removing and re-adding it, which is how
    /// a speed changes mid stride.
    ///
    /// The avoidance preset the add configured is KEPT: only what the profile names is written,
    /// the behaviour flags included.
    public void SetAgentParams(NavigationAgentId id, NavigationAgentParams parameters)
    {
        int agentId = Find(id);
        if (!IsAgentValid(id))
        {
            return;
        }

        dtCrowdAgentParams ap = default;
        dtCrowdAgentGetParams(m_crowd, agentId, &ap);
        FillParams(ref ap, parameters);
        dtCrowdUpdateAgentParameters(m_crowd, agentId, &ap);
    }

    /// Steers an agent toward a target, SNAPPED to the nearest polygon. False when the agent
    /// is not live or the target has no polygon within the search box.
    public bool SetTarget(NavigationAgentId id, Float3 target)
    {
        int agentId = Find(id);
        if ((m_crowd == null) || (agentId < 0))
        {
            return false;
        }

        // The CROWD'S OWN query and filter, so the snap lands on exactly the polygon the crowd
        // will then steer against: a separate query could round differently at a tile seam.
        dtNavMeshQueryOpaque* query = dtCrowdGetNavMeshQuery(m_crowd);
        dtQueryFilterOpaque* filter = dtCrowdGetFilter(m_crowd, 0);
        if ((query == null) || (filter == null))
        {
            return false;
        }

        float* halfExtents = stackalloc float[3];
        dtCrowdGetQueryHalfExtents(m_crowd, halfExtents);

        float* pos = stackalloc float[3] { target.X, target.Y, target.Z };
        float* nearest = stackalloc float[3];
        uint reference = 0;
        uint status = dtNavMeshQueryFindNearestPoly(query, pos, halfExtents, filter, &reference,
            nearest);
        if ((dtStatusFailed(status) != 0) || (reference == 0))
        {
            return false;
        }

        return dtCrowdRequestMoveTarget(m_crowd, agentId, reference, nearest) != 0;
    }

    /// Drives the agent at `velocity` (metres a second, the crowd's space) instead of to a
    /// point: no path, the crowd keeps it on the navmesh and, if it avoids others, out of their
    /// way (a player's stick). False when the agent is not live.
    public bool SetVelocity(NavigationAgentId id, Float3 velocity)
    {
        int agentId = Find(id);
        if ((m_crowd == null) || (agentId < 0))
        {
            return false;
        }

        float* v = stackalloc float[3] { velocity.X, velocity.Y, velocity.Z };
        return dtCrowdRequestMoveVelocity(m_crowd, agentId, v) != 0;
    }

    public void ClearTarget(NavigationAgentId id)
    {
        int agentId = Find(id);
        if ((m_crowd != null) && (agentId >= 0))
        {
            _ = dtCrowdResetMoveTarget(m_crowd, agentId);
        }
    }

    /// A step of no time is skipped: the backend divides by it.
    public void Update(float deltaTime)
    {
        if ((m_crowd != null) && (deltaTime > 0.0f))
        {
            dtCrowdUpdate(m_crowd, deltaTime, null);
        }
    }

    public bool IsAgentValid(NavigationAgentId id)
    {
        int agentId = Find(id);
        if ((m_crowd == null) || (agentId < 0))
        {
            return false;
        }

        return dtCrowdAgentIsActive(m_crowd, agentId) != 0;
    }

    public Float3 AgentPosition(NavigationAgentId id)
    {
        int agentId = Find(id);
        if (!IsAgentValid(id))
        {
            return new Float3(0.0f, 0.0f, 0.0f);
        }

        float* pos = stackalloc float[3];
        dtCrowdAgentGetPosition(m_crowd, agentId, pos);
        return new Float3(pos[0], pos[1], pos[2]);
    }

    public Float3 AgentVelocity(NavigationAgentId id)
    {
        int agentId = Find(id);
        if (!IsAgentValid(id))
        {
            return new Float3(0.0f, 0.0f, 0.0f);
        }

        float* vel = stackalloc float[3];
        dtCrowdAgentGetVelocity(m_crowd, agentId, vel);
        return new Float3(vel[0], vel[1], vel[2]);
    }

    /// The agent's internals, remapped onto OUR stable contract: the state machine, how far
    /// its move request has got, what speed the crowd intends, and how much path is left.
    ///
    /// This is the debugging window into why an agent is or is not moving.
    public NavigationAgentState AgentState(NavigationAgentId id)
    {
        int agentId = Find(id);
        NavigationAgentState state = new NavigationAgentState();
        if (!IsAgentValid(id))
        {
            return state;
        }

        state.Valid = true;

        state.State = (dtCrowdAgentState)dtCrowdAgentGetState(m_crowd, agentId) switch
        {
            dtCrowdAgentState.DT_CROWDAGENT_STATE_WALKING => NavAgentCrowdState.Walking,
            dtCrowdAgentState.DT_CROWDAGENT_STATE_OFFMESH => NavAgentCrowdState.OffMesh,
            _ => NavAgentCrowdState.Invalid,
        };

        state.TargetState = (dtMoveRequestState)dtCrowdAgentGetTargetState(m_crowd, agentId)
            switch
            {
                dtMoveRequestState.DT_CROWDAGENT_TARGET_NONE => NavAgentTargetState.None,
                dtMoveRequestState.DT_CROWDAGENT_TARGET_VALID => NavAgentTargetState.Valid,
                dtMoveRequestState.DT_CROWDAGENT_TARGET_VELOCITY => NavAgentTargetState.Velocity,
                dtMoveRequestState.DT_CROWDAGENT_TARGET_FAILED => NavAgentTargetState.Failed,

                // Requesting, waiting for the queue and waiting for the path are all IN
                // FLIGHT: the difference between them is the backend's business rather than a
                // caller's.
                _ => NavAgentTargetState.Requesting,
            };

        state.DesiredSpeed = dtCrowdAgentGetDesiredSpeed(m_crowd, agentId);
        state.CornerCount = dtCrowdAgentGetCornerCount(m_crowd, agentId);
        return state;
    }

    public void Dispose()
    {
        if (m_crowd != null)
        {
            dtFreeCrowd(m_crowd);
            m_crowd = null;
        }

        m_agents.Dispose();
    }

    private static void FillParams(ref dtCrowdAgentParams ap, NavigationAgentParams parameters)
    {
        ap.radius = parameters.Radius;
        ap.height = parameters.Height;
        ap.maxSpeed = parameters.MaxSpeed;
        ap.maxAcceleration = parameters.MaxAcceleration;

        // Both ranges scale with the agent, so a large one looks further ahead than a small
        // one rather than every agent sharing one distance.
        ap.collisionQueryRange = parameters.Radius * CollisionQueryRadii;
        ap.pathOptimizationRange = parameters.Radius * PathOptimizationRadii;
        ap.updateFlags = UpdateFlags(parameters);
    }

    /// The crowd behaviours an agent runs: always the path smoothing, and the avoidance and
    /// separation unless it goes straight where it is sent.
    private static byte UpdateFlags(NavigationAgentParams parameters)
    {
        int flags = (int)dtCrowdUpdateFlags.DT_CROWD_ANTICIPATE_TURNS
            | (int)dtCrowdUpdateFlags.DT_CROWD_OPTIMIZE_VIS
            | (int)dtCrowdUpdateFlags.DT_CROWD_OPTIMIZE_TOPO;
        if (parameters.AvoidOthers)
        {
            flags |= (int)dtCrowdUpdateFlags.DT_CROWD_OBSTACLE_AVOIDANCE
                | (int)dtCrowdUpdateFlags.DT_CROWD_SEPARATION;
        }

        return (byte)flags;
    }

    /// The agent's index in the backend's crowd, or minus one for an id that is not live
    /// (removed, or another crowd's).
    private int Find(NavigationAgentId id) =>
        m_agents.TryGet(id, out int index) ? index : -1;
}
