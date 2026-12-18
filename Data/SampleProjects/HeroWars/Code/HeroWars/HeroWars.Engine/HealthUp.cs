using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;

/// HealthUp: the falling pill (the original's HealthUpScript, with the pickup the player's
/// collision script found). It drifts down at m_speed; the player touching it gains m_health hit
/// points ("Heal", with the pickup's sound) and it is gone. Gone below m_bottomY too.
public sealed class HealthUp : EntityBehavior
{
    [BehaviorProperty]
    private float m_speed = 0.5f;

    [BehaviorProperty]
    private int m_health = 1;

    [BehaviorProperty]
    private float m_bottomY = -2.4f;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 at = scene.GetLocalTransform(Entity).Position;
        at = new Float3(at.X, at.Y - (m_speed * deltaTime), at.Z);
        if (at.Y <= m_bottomY)
        {
            scene.DestroyEntity(Entity);
            return;
        }

        scene.SetLocalPosition(Entity, at);
        EntityHandle player = Arena.TouchesPlayer(scene, at, Arena.HealthUpHalf);
        if (player.IsAssigned)
        {
            Send(player, "Heal", BehaviorValue.FromInt(m_health));
            scene.DestroyEntity(Entity);
        }
    }
}
