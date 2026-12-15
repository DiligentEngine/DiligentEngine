using Diligent.Behavior;
using Diligent.Scenes;

/// TimedLife: removes its entity a while after it appears, which is what a one shot effect's
/// prefab carries so whoever spawns it can forget it.
public sealed class TimedLife : EntityBehavior
{
    private float m_seconds = 3.0f;

    private float m_age;

    public TimedLife() =>
        Properties.Bind("seconds", () => m_seconds, v => m_seconds = v);

    public override void OnUpdate(float deltaTime)
    {
        m_age += deltaTime;
        if (m_age < m_seconds)
        {
            return;
        }

        Scene?.DestroyEntity(Entity);
    }
}
