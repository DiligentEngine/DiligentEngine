using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Bobber: bobs its entity up and down about where it stood when it started, a whole bob `period`
/// seconds long, `height` metres from the middle to either end.
public sealed class Bobber : EntityBehavior
{
    [BehaviorProperty]
    [Description("Metres from the middle of the bob to either end.")]
    private float m_height = 0.25f;

    [BehaviorProperty]
    [Description("Seconds for one whole bob.")]
    private float m_period = 2.0f;

    private Float3 m_base;

    private float m_time;

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene != null)
        {
            m_base = scene.GetLocalTransform(Entity).Position;
        }

        m_time = 0.0f;
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || (m_period <= 0.0f))
        {
            return;
        }

        m_time += deltaTime;
        float rise = m_height * Sin(TwoPi * m_time / m_period);
        Transform local = scene.GetLocalTransform(Entity);
        local.Position = new Float3(m_base.X, m_base.Y + rise, m_base.Z);
        scene.SetLocalTransform(Entity, local);
    }
}
