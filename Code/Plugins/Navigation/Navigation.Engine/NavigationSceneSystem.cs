using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Navigation;

/// The per scene navigation runtime.
///
/// When the scene starts it loads every zone's cooked navmesh into a live zone, one crowd and
/// one query each, and registers every agent with the zone whose box contains it. Each update
/// it applies the pending destinations and halts, steps every crowd, and writes the steered
/// position back for the agents that move their entity.
///
/// Zones bake in ZONE LOCAL space, so positions and targets transform through the zone
/// entity's frame on the way in and out.
///
/// SIMULATION ONLY: it does nothing in an editor's edit mode.
public sealed class NavigationSceneSystem : SceneSystem
{
    private readonly List<NavigationRuntimeZone> m_zones = [];
    private readonly NavigationSceneSettings m_settings = new NavigationSceneSettings();
    private readonly NavigationBakeStageCache m_bakeStages = new NavigationBakeStageCache();

    /// Reused by the update, so a frame allocates nothing for the agents that went.
    private readonly List<NavAgentComponentManager.ReleasedAgent> m_released = [];

    public override bool IsSimulationOnly => true;

    /// The gameplay phase: the crowds step BEFORE animation and extraction read transforms.
    public override int UpdateOrder => -100;

    public override Type SettingsType => typeof(NavigationSceneSettings);

    public override object Settings => m_settings;

    public override string SettingsId => "navigation";

    public NavigationSceneSettings NavigationSettings => m_settings;

    /// The last bake's capture, which the overlay draws when its flag is on. TRANSIENT.
    public NavigationBakeStageCache BakeStages => m_bakeStages;

    public override void SerializeSettings(ISerializer ar) => m_settings.Serialize(ar);

    public override void OnSceneStarted()
    {
        if (Scene == null)
        {
            return;
        }

        // The zone load and the crowd construction, which happen once.
        using (ProfileScope("Navigation.Build"))
        {
            BuildZones();
            RegisterAgents();
        }
    }

    public override void OnSceneStopped()
    {
        foreach (NavigationRuntimeZone zone in m_zones)
        {
            zone.Dispose();
        }

        m_zones.Clear();

        if (Scene == null)
        {
            return;
        }

        NavAgentComponentManager? agents = Scene.GetSystem<NavAgentComponentManager>();
        if (agents != null)
        {
            // Their crowds are gone with the zones.
            m_released.Clear();
            agents.TakeReleased(m_released);
            m_released.Clear();
            agents.ForEachEdit((ref NavAgentComponent agent, EntityHandle entity) =>
            {
                agent.AgentId = NavigationAgentId.Invalid;
                agent.ZoneIndex = -1;
                agent.Registered = false;
                agent.HasTarget = false;
                agent.Finished = true;
            });
        }

        NavMeshZoneComponentManager? zones = Scene.GetSystem<NavMeshZoneComponentManager>();
        zones?.ForEachEdit((ref NavMeshZoneComponent zone, EntityHandle entity) =>
        {
            zone.RuntimeIndex = -1;
        });
    }

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.Update) || (Scene == null) || (m_zones.Count == 0))
        {
            return;
        }

        NavAgentComponentManager? agents = Scene.GetSystem<NavAgentComponentManager>();
        if (agents == null)
        {
            return;
        }

        using (ProfileScope("Navigation.Update"))
        {
            // A destroyed agent leaves its crowd, else it stands there for ever, an obstacle no
            // one can see, holding a slot. Before any rebuild below: the slot is the crowd's it
            // was taken in, and in a rebuilt crowd the same number names another agent.
            m_released.Clear();
            agents.TakeReleased(m_released);
            foreach (NavAgentComponentManager.ReleasedAgent gone in m_released)
            {
                if ((gone.ZoneIndex >= 0) && (gone.ZoneIndex < m_zones.Count))
                {
                    m_zones[gone.ZoneIndex].Crowd?.RemoveAgent(gone.AgentId);
                }
            }

            // Nought: a zone whose navmesh was re-baked and reloaded since its crowd was built
            // gets a crowd over the new one, before anything steps the old.
            RebuildReloadedZones(agents);

            // One: apply the pending warps and requests. The crowd works in ZONE LOCAL space.
            agents.ForEachEdit((ref NavAgentComponent agent, EntityHandle entity) =>
            {
                // Added since the start: a spawned prefab's, a network spawn's.
                if (!agent.Registered)
                {
                    Register(ref agent, entity);
                }

                if (agent.WarpRequested)
                {
                    Warp(ref agent, entity);
                }

                ApplyRequests(ref agent);
            });

            // Two: step every crowd.
            using (ProfileScope("Navigation.Crowd"))
            {
                foreach (NavigationRuntimeZone zone in m_zones)
                {
                    zone.Crowd?.Update(deltaTime);
                }
            }

            // Three: read back the world position and velocity, write the transform, and
            // settle the status.
            agents.ForEachEdit((ref NavAgentComponent agent, EntityHandle entity) =>
            {
                ReadBack(ref agent, entity);
            });
        }
    }

    private void ApplyRequests(ref NavAgentComponent agent)
    {
        if ((agent.ZoneIndex < 0) || !agent.AgentId.IsValid)
        {
            return;
        }

        NavigationRuntimeZone zone = m_zones[agent.ZoneIndex];
        if (zone.Crowd == null)
        {
            return;
        }

        // A live steering change, from a script or an inspector, pushes into the crowd. VALUE
        // COMPARED, so an unchanged agent costs two float compares.
        if ((agent.MaxSpeed != agent.AppliedSpeed)
            || (agent.MaxAcceleration != agent.AppliedAcceleration)
            || (agent.AvoidOthers != agent.AppliedAvoidOthers))
        {
            NavigationAgentParams parameters = new NavigationAgentParams
            {
                Radius = agent.Radius,
                Height = agent.Height,
                MaxSpeed = agent.MaxSpeed,
                MaxAcceleration = agent.MaxAcceleration,
                AvoidOthers = agent.AvoidOthers,
            };
            zone.Crowd.SetAgentParams(agent.AgentId, parameters);
            agent.AppliedSpeed = agent.MaxSpeed;
            agent.AppliedAcceleration = agent.MaxAcceleration;
            agent.AppliedAvoidOthers = agent.AvoidOthers;
        }

        if (agent.TargetDirty)
        {
            agent.TargetDirty = false;
            if (!zone.Crowd.SetTarget(agent.AgentId,
                TransformPoint(agent.Target, zone.InverseWorld)))
            {
                // No navmesh near the target: it cannot be walked.
                Fail(ref agent);
            }
        }

        if (agent.StopRequested)
        {
            zone.Crowd.ClearTarget(agent.AgentId);
            agent.StopRequested = false;
        }

        if (agent.VelocityDirty)
        {
            zone.Crowd.SetVelocity(agent.AgentId,
                TransformDirection(agent.SteerVelocity, zone.InverseWorld));
            agent.VelocityDirty = false;
        }
    }

    /// A warp: the agent out of its crowd and into the crowd of the zone holding the point (its
    /// own or another), at the navmesh nearest it, and the entity moved there too (the same
    /// unparented agent assumption as the read back). Outside every zone it stays out of every
    /// crowd, said, as an agent placed there at the start is.
    private void Warp(ref NavAgentComponent agent, EntityHandle entity)
    {
        agent.WarpRequested = false;
        if ((agent.ZoneIndex >= 0) && agent.AgentId.IsValid)
        {
            m_zones[agent.ZoneIndex].Crowd?.RemoveAgent(agent.AgentId);
        }

        agent.AgentId = NavigationAgentId.Invalid;
        agent.ZoneIndex = FindZoneContaining(agent.WarpTo);
        Transform transform = Scene!.GetLocalTransform(entity);
        transform.Position = agent.WarpTo;
        Scene.SetLocalTransform(entity, transform);
        if (agent.ZoneIndex < 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Navigation: agent '{Scene.GetEntityName(entity)}' warped to ({agent.WarpTo.X}, {agent.WarpTo.Y}, {agent.WarpTo.Z}), in no navigation zone; it will not move");
            return;
        }

        NavigationRuntimeZone zone = m_zones[agent.ZoneIndex];
        if (zone.Crowd == null)
        {
            return;
        }

        agent.AgentId = AddToCrowd(zone, ref agent, agent.WarpTo);
        if (agent.AgentId.IsValid)
        {
            // Where the crowd placed it: the navmesh under the point, not the point itself.
            transform.Position = TransformPoint(zone.Crowd.AgentPosition(agent.AgentId),
                zone.World);
            Scene.SetLocalTransform(entity, transform);
        }
    }

    /// A Navigate that cannot be walked: the agent stops where it is, finished and failed.
    private static void Fail(ref NavAgentComponent agent)
    {
        agent.HasTarget = false;
        agent.Finished = true;
        agent.Failed = true;
    }

    private void ReadBack(ref NavAgentComponent agent, EntityHandle entity)
    {
        if ((agent.ZoneIndex < 0) || !agent.AgentId.IsValid)
        {
            return;
        }

        NavigationRuntimeZone zone = m_zones[agent.ZoneIndex];
        if (zone.Crowd == null)
        {
            return;
        }

        Float3 localPosition = zone.Crowd.AgentPosition(agent.AgentId);
        Float3 localVelocity = zone.Crowd.AgentVelocity(agent.AgentId);
        Float3 worldPosition = TransformPoint(localPosition, zone.World);
        agent.DesiredVelocity = TransformDirection(localVelocity, zone.World);

        // The introspection cache: the crowd's own view, which is what answers "why is this
        // agent not moving" without opening anything.
        NavigationAgentState state = zone.Crowd.AgentState(agent.AgentId);
        agent.CrowdState = state.State;
        agent.CrowdTargetState = state.TargetState;
        if (agent.HasTarget && (state.TargetState == NavAgentTargetState.Failed))
        {
            // The path search found no way there.
            Fail(ref agent);
            zone.Crowd.ClearTarget(agent.AgentId);
        }

        agent.CrowdDesiredSpeed = state.DesiredSpeed;
        agent.PathCorners = state.CornerCount;

        if (agent.MoveEntity && (agent.HasTarget || agent.Steering))
        {
            // Assumes an UNPARENTED agent, where the local transform is the world one. A
            // parented one would need the world to parent conversion.
            Transform transform = Scene!.GetLocalTransform(entity);
            transform.Position = worldPosition;
            Scene.SetLocalTransform(entity, transform);
        }

        if (!agent.HasTarget)
        {
            return;
        }

        float dx = worldPosition.X - agent.Target.X;
        float dz = worldPosition.Z - agent.Target.Z;
        agent.RemainingDistance = MathF.Sqrt((dx * dx) + (dz * dz));

        bool wasFinished = agent.Finished;
        agent.Finished = agent.RemainingDistance < (agent.Radius + 0.1f + agent.StopDistance);

        // On reaching the arrival ring, STOP steering: the crowd would otherwise keep pushing
        // the agent onto the exact point the radius existed to keep it away from. Navigating
        // again re-arms it.
        if (!wasFinished && agent.Finished && (agent.StopDistance > 0.0f))
        {
            zone.Crowd.ClearTarget(agent.AgentId);
        }
    }

    private void BuildZones()
    {
        NavMeshZoneComponentManager? zones = Scene!.GetSystem<NavMeshZoneComponentManager>();
        if (zones == null)
        {
            return;
        }

        zones.ForEachEdit((ref NavMeshZoneComponent zone, EntityHandle entity) =>
        {
            NavigationZoneResource? product = zone.Zone.Get;
            if ((product == null) || !product.IsValid)
            {
                zone.RuntimeIndex = -1;

                // Said, not silent: every agent in it would only report standing in no zone.
                GlobalLogger.Log(LogLevel.Warning,
                    $"Navigation: navigation zone '{Scene.GetEntityName(entity)}' has no usable navmesh (no asset, not baked, or it did not load); agents in it will not move");
                return;
            }

            NavigationRuntimeZone runtime = new NavigationRuntimeZone
            {
                // RIGID, with the scale dropped, which is the frame the bake used.
                World = RigidPart(Scene.GetWorldMatrix(entity)),
                Center = Scene.GetWorldPosition(entity),
                Extents = zone.Extents,
                Entity = entity,
                MaxAgents = System.Math.Max(zone.MaxAgents, 1),
            };
            runtime.InverseWorld = Inverse(runtime.World);
            BuildCrowd(runtime, product);

            zone.RuntimeIndex = m_zones.Count;
            m_zones.Add(runtime);
        });
    }

    private void RegisterAgents()
    {
        NavAgentComponentManager? agents = Scene!.GetSystem<NavAgentComponentManager>();
        agents?.ForEachEdit((ref NavAgentComponent agent, EntityHandle entity) =>
        {
            Register(ref agent, entity);
        });
    }

    /// One agent into the crowd of the zone it stands in: every agent at the start, and one
    /// added later (a spawned prefab's) on the first update that sees it. Once, whatever the
    /// outcome, so an agent outside every zone is said once rather than every frame.
    private void Register(ref NavAgentComponent agent, EntityHandle entity)
    {
        agent.Registered = true;
        Float3 worldPosition = Scene!.GetWorldPosition(entity);
        agent.ZoneIndex = FindZoneContaining(worldPosition);
        agent.AgentId = NavigationAgentId.Invalid;
        if (agent.ZoneIndex < 0)
        {
            // Said, not silent: an agent that never moves is otherwise a mystery.
            GlobalLogger.Log(LogLevel.Warning,
                $"Navigation: agent '{Scene.GetEntityName(entity)}' at ({worldPosition.X}, {worldPosition.Y}, {worldPosition.Z}) is in no navigation zone; it will not move");
            return;
        }

        NavigationRuntimeZone zone = m_zones[agent.ZoneIndex];
        agent.AgentId = AddToCrowd(zone, ref agent, worldPosition);
        if (!agent.AgentId.IsValid)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Navigation: agent '{Scene.GetEntityName(entity)}' at ({worldPosition.X}, {worldPosition.Y}, {worldPosition.Z}): the zone's crowd is full; it will not move");
        }
        else if (zone.Crowd!.AgentState(agent.AgentId).State == NavAgentCrowdState.Invalid)
        {
            // The crowd still adds an agent it could not place, in a state that never moves,
            // so the slot alone says nothing.
            GlobalLogger.Log(LogLevel.Warning,
                $"Navigation: agent '{Scene.GetEntityName(entity)}' at ({worldPosition.X}, {worldPosition.Y}, {worldPosition.Z}) found no navmesh where it stands; it will not move (is it on baked ground, and was the zone baked?)");
        }
    }

    /// The crowd and the query over `product`'s navmesh, which the zone then remembers.
    private static void BuildCrowd(NavigationRuntimeZone zone, NavigationZoneResource product)
    {
        zone.BuiltFrom = product;
        float radius = (product.Mesh.BakedAgentRadius > 0.0f)
            ? product.Mesh.BakedAgentRadius
            : 0.6f;
        zone.Crowd = new NavigationCrowd(product.Mesh, zone.MaxAgents, radius);
        zone.Query = new NavigationMeshQuery(product.Mesh);
    }

    /// An agent into a zone's crowd at `worldPosition` with its own steering profile: its id,
    /// invalid when the crowd took none.
    private static NavigationAgentId AddToCrowd(NavigationRuntimeZone zone,
        ref NavAgentComponent agent, Float3 worldPosition)
    {
        NavigationAgentParams parameters = new NavigationAgentParams
        {
            Radius = agent.Radius,
            Height = agent.Height,
            MaxSpeed = agent.MaxSpeed,
            MaxAcceleration = agent.MaxAcceleration,
            AvoidOthers = agent.AvoidOthers,
        };

        // The live change compare starts in step.
        agent.AppliedSpeed = agent.MaxSpeed;
        agent.AppliedAcceleration = agent.MaxAcceleration;
        agent.AppliedAvoidOthers = agent.AvoidOthers;
        return zone.Crowd!.AddAgent(TransformPoint(worldPosition, zone.InverseWorld),
            parameters);
    }

    /// Each zone whose reference now resolves to a different product than its crowd was built
    /// over: a re-bake reloaded while the scene runs. The crowd and the query borrow the
    /// navmesh, and the old product is freed a few frames after the swap, so they go now. A
    /// usable new navmesh gets a new crowd and query, the zone's agents added back where they
    /// stand and their destinations sent again; an unusable one (a failed reload) leaves the
    /// zone without a crowd, its agents still, until a usable one lands.
    private void RebuildReloadedZones(NavAgentComponentManager agents)
    {
        NavMeshZoneComponentManager? zones = Scene!.GetSystem<NavMeshZoneComponentManager>();
        if (zones == null)
        {
            return;
        }

        for (int i = 0; i < m_zones.Count; ++i)
        {
            NavigationRuntimeZone runtime = m_zones[i];
            ref readonly NavMeshZoneComponent component = ref zones.Get(runtime.Entity);
            bool present = !Unsafe.IsNullRef(in component);
            NavigationZoneResource? now = present ? component.Zone.Get : null;
            if (ReferenceEquals(now, runtime.BuiltFrom))
            {
                continue;
            }

            // The old crowd and query go before the product they read.
            runtime.Query?.Dispose();
            runtime.Query = null;
            runtime.Crowd?.Dispose();
            runtime.Crowd = null;
            runtime.BuiltFrom = null;
            bool usable = (now != null) && now.IsValid;
            if (usable)
            {
                runtime.MaxAgents = System.Math.Max(component.MaxAgents, 1);
                BuildCrowd(runtime, now!);
            }

            int zoneIndex = i;
            agents.ForEachEdit((ref NavAgentComponent agent, EntityHandle entity) =>
            {
                if (agent.ZoneIndex != zoneIndex)
                {
                    return;
                }

                agent.AgentId = usable
                    ? AddToCrowd(runtime, ref agent, Scene.GetWorldPosition(entity))
                    : NavigationAgentId.Invalid;

                // On its way again.
                agent.TargetDirty = agent.HasTarget && !agent.Finished;

                // Or moving as it was.
                agent.VelocityDirty = agent.Steering;
            });
        }
    }

    /// The FIRST zone whose world space box contains the point, or minus one.
    private int FindZoneContaining(Float3 worldPosition)
    {
        for (int i = 0; i < m_zones.Count; ++i)
        {
            NavigationRuntimeZone zone = m_zones[i];
            if ((System.Math.Abs(worldPosition.X - zone.Center.X) <= zone.Extents.X)
                && (System.Math.Abs(worldPosition.Y - zone.Center.Y) <= zone.Extents.Y)
                && (System.Math.Abs(worldPosition.Z - zone.Center.Z) <= zone.Extents.Z))
            {
                return i;
            }
        }

        return -1;
    }
}
