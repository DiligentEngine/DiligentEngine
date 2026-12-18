using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;
using Random = Diligent.Core.Random;

/// CameraShake: the camera jolts for m_duration seconds when the player is hit ("PlayerDamaged"
/// on the scene bus), by up to m_strength units, then settles back where it was.
///
/// The original meant this (PlayerScript set a half second shake on a hit) but its ShakeScreen
/// was left empty, and its CameraScript only wobbled the camera by a few ten-thousandths of a unit
/// as a scene began. This is the shake it set out to have.
public sealed class CameraShake : EntityBehavior
{
    private static Random s_random = Random.FromSystemEntropy();

    [BehaviorProperty]
    private float m_duration = 0.5f;

    [BehaviorProperty]
    private float m_strength = 0.06f;

    private Float3 m_home;

    private float m_left;

    public CameraShake()
    {
        Messages.Subscribe("PlayerDamaged", () => m_left = m_duration);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene != null)
        {
            m_home = scene.GetLocalTransform(Entity).Position;
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || (m_left <= 0.0f))
        {
            return;
        }

        m_left -= deltaTime;
        if (m_left <= 0.0f)
        {
            scene.SetLocalPosition(Entity, m_home);
            return;
        }

        // Fading as it ends.
        float strength = m_strength * (m_left / m_duration);
        scene.SetLocalPosition(Entity, new Float3(
            m_home.X + s_random.NextFloat(-strength, strength),
            m_home.Y + s_random.NextFloat(-strength, strength),
            m_home.Z));
    }
}
