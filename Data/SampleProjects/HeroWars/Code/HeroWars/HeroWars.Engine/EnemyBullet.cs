using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;

/// EnemyBullet: an enemy's shot (the original's EnemyBulletScript, with the hit the player's
/// collision script found). It falls at m_speed; touching the player takes a hit point ("Damage")
/// and spends it. Gone below m_bottomY.
///
/// The original removed it at y -2.25, the screen's bottom edge, with half of it still showing;
/// this lets it leave the screen first.
public sealed class EnemyBullet : EntityBehavior
{
    [BehaviorProperty]
    private float m_speed = 5.0f;

    [BehaviorProperty]
    private float m_bottomY = -2.6f;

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
        EntityHandle player = Arena.TouchesPlayer(scene, at, Arena.EnemyBulletHalf);
        if (player.IsAssigned)
        {
            Send(player, "Damage");
            scene.DestroyEntity(Entity);
        }
    }
}
