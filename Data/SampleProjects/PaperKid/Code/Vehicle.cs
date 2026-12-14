using Diligent.Core;
using Diligent.Behavior;
using Diligent.Scenes;
using Navigation;
using static Diligent.Core.Math;

/// Vehicle: drives laps of the ring road on the navmesh, corner to corner, in its lane. The lane
/// is the ring it is placed on (its distance from the middle along the nearer axis), so one prefab
/// drives any block's ring. Inner lanes lap clockwise, outer ones anticlockwise (`direction`). The
/// Level sets the speed ("TrafficSpeed").
public sealed class Vehicle : EntityBehavior
{
    private int m_direction = 1;

    private float m_speed = 6.0f;

    private int m_corner;

    private float m_lane = 22.0f;

    public Vehicle()
    {
        Properties.Bind("direction", () => m_direction, v => m_direction = v);
        Properties.Bind("speed", () => m_speed, v => m_speed = v);
        Messages.Subscribe("TrafficSpeed", value =>
        {
            m_speed = value.AsFloat();
            SetMaxSpeed(m_speed);
        });
    }

    public override void OnStart()
    {
        SetMaxSpeed(m_speed);

        // Head for the corner ahead of where the car stands.
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(Entity);
        m_lane = (Abs(at.X) > Abs(at.Z)) ? Abs(at.X) : Abs(at.Z);
        m_corner = NearestCorner(at);
        Advance();
    }

    public override void OnUpdate(float deltaTime)
    {
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents == null) || !agents.Has(Entity))
        {
            return;
        }

        ref NavAgentComponent agent = ref agents.Get(Entity);
        if (agent.Finished)
        {
            Advance();
        }

        // Face the way it drives.
        Float3 velocity = agent.DesiredVelocity;
        if (((velocity.X * velocity.X) + (velocity.Z * velocity.Z)) > 0.25f)
        {
            Scene?.SetLocalRotation(Entity,
                FromYawPitchRoll(Atan2(velocity.X, velocity.Z), 0.0f, 0.0f));
        }
    }

    /// A component is reached through its manager each time rather than held: the Beef kept a
    /// NavAgentComponent pointer across updates, and a C# component moves when its pool grows.
    private void SetMaxSpeed(float speed)
    {
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).MaxSpeed = speed;
        }
    }

    private void Advance()
    {
        m_corner = (m_corner + m_direction + 4) % 4;
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).Navigate(Corner(m_corner));
        }
    }

    /// The ring's corners, clockwise seen from above (+Y): north west, north east, south east,
    /// south west, on this car's lane.
    private Float3 Corner(int index) => index switch
    {
        0 => new Float3(-m_lane, 0.0f, -m_lane),
        1 => new Float3(m_lane, 0.0f, -m_lane),
        2 => new Float3(m_lane, 0.0f, m_lane),
        _ => new Float3(-m_lane, 0.0f, m_lane),
    };

    private int NearestCorner(Float3 at)
    {
        int best = 0;
        float bestDistance = 1.0e9f;
        for (int i = 0; i < 4; i++)
        {
            Float3 corner = Corner(i);
            float dx = corner.X - at.X;
            float dz = corner.Z - at.Z;
            float distance = (dx * dx) + (dz * dz);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }
}
