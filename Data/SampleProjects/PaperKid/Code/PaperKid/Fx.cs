using Diligent.Behavior;
using Diligent.Scenes;

/// Fx: a one shot particle burst (an Fx* prefab: its effect bursts once when it is spawned), gone
/// once the burst has played out. The behaviours spawn these where things happen: confetti over a
/// cleared block, a sparkle on a delivery, dust off a crash, a puff where a paper lands.
public sealed class Fx : EntityBehavior
{
    private float m_lifetime = 4.0f;

    private float m_age;

    public Fx() =>
        Properties.Bind("lifetime", () => m_lifetime, v => m_lifetime = v);

    public override void OnUpdate(float deltaTime)
    {
        m_age += deltaTime;
        if (m_age < m_lifetime)
        {
            return;
        }

        Scene?.DestroyEntity(Entity);
    }
}
