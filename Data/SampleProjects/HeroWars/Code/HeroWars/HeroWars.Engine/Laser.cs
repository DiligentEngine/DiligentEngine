using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;

/// Laser: the player's shot (the original's LaserScript, with the hit its target's collision
/// script found). It flies up at m_speed; the first enemy it touches is hit ("Hit": the enemy dies
/// and scores) and the laser is spent. Gone above m_topY.
public sealed class Laser : EntityBehavior
{
    [BehaviorProperty]
    private float m_speed = 20.0f;

    [BehaviorProperty]
    private float m_topY = 3.0f;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 at = scene.GetLocalTransform(Entity).Position;
        at = new Float3(at.X, at.Y + (m_speed * deltaTime), at.Z);
        if (at.Y >= m_topY)
        {
            scene.DestroyEntity(Entity);
            return;
        }

        scene.SetLocalPosition(Entity, at);
        EntityHandle enemy = Arena.FindEnemy(scene, at, Arena.LaserHalf);
        if (enemy.IsAssigned)
        {
            Send(enemy, "Hit");
            scene.DestroyEntity(Entity);
        }
    }
}
