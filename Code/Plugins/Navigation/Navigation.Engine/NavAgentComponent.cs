using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Navigation;

/// An agent that steers to a destination through its zone's crowd.
///
/// The runtime methods write INTENT into transient fields rather than touching the crowd: the
/// scene system's tick consumes them, which is what keeps a call from a behaviour safe
/// whenever it happens, including before the crowd exists.
///
/// Everything below the authored block is transient and never serialized. Data version 3
/// adds Avoid Others; a version 2 agent reads as one that avoids others, as all did.
///
/// The Beef marked the type, its authored fields, the reported ones and the order methods
/// [Scriptable]; the attribute went with the scripting, and a behaviour calls the methods
/// directly.
[SerializableComponent("navigation.Agent", 3, 2)]
[DisplayName("Nav Agent")]
[Category("Navigation")]
[Description("Steers the entity to targets over the navigation mesh, avoiding other agents.")]
public struct NavAgentComponent : ISerializable
{
    // ---- authored ----

    public float Radius = 0.6f;
    public float Height = 2.0f;
    public float MaxSpeed = 3.5f;
    public float MaxAcceleration = 8.0f;

    /// The ARRIVAL radius: the agent counts as finished, and stops steering, within this
    /// distance of its target. That is what "walk near the door", following at a distance and
    /// surrounding all want. Nought walks onto the point itself.
    public float StopDistance;

    /// Whether the agent writes the entity's transform from the crowd's output. When it does
    /// not, the entity is NOT moved and a script or physics reads the desired velocity.
    public bool MoveEntity = true;

    /// Steer round other agents (on, the default: a guest in a crowd). Off, it goes straight
    /// where it is sent and shoulders past anyone in its way, the crowd pushing them apart (a
    /// player's character: avoiding, a velocity driven agent holds back from anyone ahead).
    [DisplayName("Avoid Others")]
    [Description("Steer round other agents. Off, it goes straight where it is sent and shoulders past anyone in its way (a player's character)")]
    public bool AvoidOthers = true;

    // ---- runtime ----

    /// The agent in its zone's crowd; invalid when unregistered.
    [Hidden]
    public NavigationAgentId AgentId = NavigationAgentId.Invalid;

    /// Tried for a crowd: at the start, or on the first update after it was added.
    [Hidden]
    public bool Registered;

    /// The live zone index, minus one when the agent is outside every zone.
    [Hidden]
    public int ZoneIndex = -1;

    [Hidden]
    public Float3 Target = new Float3(0, 0, 0);

    [Hidden]
    public bool HasTarget;

    /// A destination the tick has not applied yet.
    [Hidden]
    public bool TargetDirty;

    /// A halt the tick has not applied yet.
    [Hidden]
    public bool StopRequested;

    /// Moving by Move (a velocity) rather than to a target.
    [Hidden]
    public bool Steering;

    /// A Move the tick has not applied yet, and its velocity.
    [Hidden]
    public bool VelocityDirty;

    [Hidden]
    public Float3 SteerVelocity = new Float3(0, 0, 0);

    /// A warp the tick has not applied yet, and where to.
    [Hidden]
    public bool WarpRequested;

    [Hidden]
    public Float3 WarpTo = new Float3(0, 0, 0);

    /// Whether the agent has arrived, or has nowhere to go: the tick's to set, a script's to
    /// read.
    [Hidden]
    [ReadOnly]
    public bool Finished = true;

    /// Whether the last Navigate could not be walked: its target is off every navmesh the
    /// agent's zone holds, or no path reaches it. The agent stops, and Finished is true too.
    [Hidden]
    [ReadOnly]
    public bool Failed;

    [Hidden]
    [ReadOnly]
    public float RemainingDistance;

    /// The crowd's steering output in WORLD space, which is what a reporting agent is read
    /// for: a script faces its entity along it.
    [Hidden]
    [ReadOnly]
    public Float3 DesiredVelocity = new Float3(0, 0, 0);

    /// The steering profile last pushed into the crowd. The tick re-applies on ANY change, so
    /// a script's call and an inspector's edit both take effect.
    [Hidden]
    public float AppliedSpeed = -1.0f;

    [Hidden]
    public float AppliedAcceleration = -1.0f;

    [Hidden]
    public bool AppliedAvoidOthers = true;

    // ---- the introspection cache, filled from the crowd each tick ----
    // A script's to read: why an agent is not moving (its request failed, it is off the
    // mesh, it has corners left), which only the debug overlay showed before.

    [Hidden]
    [ReadOnly]
    public NavAgentCrowdState CrowdState = NavAgentCrowdState.Invalid;

    [Hidden]
    [ReadOnly]
    public NavAgentTargetState CrowdTargetState = NavAgentTargetState.None;

    /// The crowd's current speed intent.
    [Hidden]
    [ReadOnly]
    public float CrowdDesiredSpeed;

    /// The corridor corners ahead, which is a hint at the path's progress.
    [Hidden]
    [ReadOnly]
    public int PathCorners;

    public NavAgentComponent()
    {
    }

    /// Steers toward a world space destination.
    public void Navigate(Float3 destination)
    {
        Target = destination;
        Steering = false;
        HasTarget = true;
        TargetDirty = true;
        StopRequested = false;
        Finished = false;
        Failed = false;
    }

    /// Halts where the agent is.
    public void Stop()
    {
        Steering = false;
        HasTarget = false;
        StopRequested = true;
        Finished = true;
        Failed = false;
    }

    /// Puts the agent somewhere else at once (a respawn, a door to another room, a late joiner
    /// placed): the crowd owns an agent's position, so moving its entity is undone next tick.
    /// Applied next tick: out of its crowd and back in at the navmesh nearest the point, in
    /// whichever zone holds it, stopped, with the entity there too.
    public void Warp(Float3 position)
    {
        WarpTo = position;
        WarpRequested = true;
        Steering = false;
        HasTarget = false;
        TargetDirty = false;
        StopRequested = false;
        Finished = true;
        Failed = false;
    }

    /// Moves at a velocity across the ground (metres a second, world X and Z) instead of to a
    /// point: a player's stick, sent each frame. No path is planned, so it is answered at once;
    /// the crowd keeps the agent on the navmesh. Lasts until Navigate, Stop or Warp; a nought
    /// velocity stands still, still in the crowd.
    public void Move(float vx, float vz)
    {
        SteerVelocity = new Float3(vx, 0, vz);
        Steering = true;
        VelocityDirty = true;
        HasTarget = false;
        TargetDirty = false;
        StopRequested = false;
        Finished = (vx == 0.0f) && (vz == 0.0f);
        Failed = false;
    }

    /// A destination, a speed and an arrival radius in one call, which is the common scripted
    /// move order.
    public void NavigateAt(Float3 destination, float moveSpeed, float arriveDistance)
    {
        MaxSpeed = moveSpeed;
        StopDistance = arriveDistance;
        Navigate(destination);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "radius", ref Radius);
        SerializeValue(ar, "height", ref Height);
        SerializeValue(ar, "maxSpeed", ref MaxSpeed);
        SerializeValue(ar, "maxAcceleration", ref MaxAcceleration);
        SerializeValue(ar, "moveEntity", ref MoveEntity);
        SerializeValue(ar, "stopDistance", ref StopDistance);

        // Data version 3: a version 2 agent avoids others, as all did.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 3))
        {
            SerializeValue(ar, "avoidOthers", ref AvoidOthers);
        }
    }
}
