using Diligent.Core;
using Diligent.Behavior;
using Diligent.Scenes;

/// Obstacle: something the bike crashes into, a car, a pedestrian, the street junk. When the bike
/// comes within reach it is told it crashed ("Crashed"), and this obstacle waits a moment before
/// it can be hit again, so one bump is one crash.
public sealed class Obstacle : EntityBehavior
{
    private float m_radius = 1.0f;

    private float m_cooldown = 2.0f;

    private EntityHandle m_bike = EntityHandle.Invalid;

    private float m_wait;

    public Obstacle()
    {
        Properties.Bind("radius", () => m_radius, v => m_radius = v);
        Properties.Bind("cooldown", () => m_cooldown, v => m_cooldown = v);
    }

    public override void OnStart() =>
        m_bike = Scene?.FindEntityByName("Bike") ?? EntityHandle.Invalid;

    public override void OnUpdate(float deltaTime)
    {
        if (m_wait > 0.0f)
        {
            m_wait -= deltaTime;
            return;
        }

        Scene? scene = Scene;
        if ((scene == null) || !m_bike.IsAssigned)
        {
            return;
        }

        // FLAT DISTANCE, as the ride is: the bike and the obstacle both stand on the street, and
        // a height difference between their origins is not a miss.
        Float3 at = scene.GetWorldPosition(Entity);
        Float3 bike = scene.GetWorldPosition(m_bike);
        float dx = bike.X - at.X;
        float dz = bike.Z - at.Z;
        if ((dx * dx) + (dz * dz) >= (m_radius * m_radius))
        {
            return;
        }

        m_wait = m_cooldown;
        Send(m_bike, "Crashed");
    }
}
