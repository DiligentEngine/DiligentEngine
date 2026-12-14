using Diligent.Behavior;
using Diligent.Scenes;

/// Expire: removes its entity once it has lived `life` seconds. On a one shot effect's prefab
/// (Prefabs/GemSparkle, gems.py), so a spawned burst does not stay in the scene after it is spent.
public sealed class Expire : EntityBehavior
{
    private float m_life = 1.5f;

    private float m_age;

    public Expire() =>
        Properties.Bind("life", () => m_life, v => m_life = v);

    public override void OnUpdate(float deltaTime)
    {
        m_age += deltaTime;
        if (m_age >= m_life)
        {
            Scene?.DestroyEntity(Entity);
        }
    }
}
