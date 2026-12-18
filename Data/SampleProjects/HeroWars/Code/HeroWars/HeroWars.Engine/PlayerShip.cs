using System;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// PlayerShip: the player (the original's PlayerScript and PlayerCollisionScript). The Move action
/// flies it at m_speed inside the screen's borders; Fire held shoots a laser up every m_reloadTime
/// seconds with the laser sound. It starts with m_hitPoints; an enemy bullet or an enemy ship that
/// touches it takes one ("Damage", sent by them), a health pickup gives one back ("Heal").
///
/// It tells the run what happens to it on the scene bus: "PlayerHealth" with the hit points after
/// every change, "PlayerDamaged" (the camera shakes) and, at none left, "PlayerDied" once.
///
/// The original allowed one direction at a time (the last arrow held won); this flies diagonally
/// too, as the Move action's two axes give.
public sealed class PlayerShip : EntityBehavior
{
    /// Prefabs/PlayerBullet: the laser it fires.
    private static readonly Guid LaserPrefab = new Guid("a0cdafc9-3794-4912-8c7b-6acda009995b");

    /// Audio/sfx_laser2 (Kenney, CC0): the shot.
    private static readonly Guid ShotSound = new Guid("15860341-d87c-40fe-ad19-c3258acadf4b");

    /// Audio/sfx_shieldUp (Kenney, CC0): a health pickup.
    private static readonly Guid HealthUpSound = new Guid("11ac1444-833f-47bc-ace3-6579cefb1e6f");

    [BehaviorProperty]
    private float m_speed = 5.0f;

    [BehaviorProperty]
    private float m_reloadTime = 0.17f;

    [BehaviorProperty]
    private int m_hitPoints = 10;

    /// Where the laser leaves the ship, above its centre.
    [BehaviorProperty]
    private float m_muzzle = 0.35f;

    private float m_reload;

    private bool m_dead;

    public PlayerShip()
    {
        Messages.Subscribe("Damage", TakeDamage);
        Messages.Subscribe("Heal", value => AddHealth((int)value.AsInt()));
    }

    public override void OnStart() => Emit("PlayerHealth", m_hitPoints);

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || m_dead)
        {
            return;
        }

        RunInput? input = FindService<RunInput>();
        Float2 move = (input != null) ? input.Value2D("Move") : default;
        Float3 at = scene.GetLocalTransform(Entity).Position;
        float x = at.X + (move.X * m_speed * deltaTime);
        float y = at.Y + (move.Y * m_speed * deltaTime);
        at = new Float3(System.Math.Clamp(x, Arena.PlayerMinX, Arena.PlayerMaxX),
            System.Math.Clamp(y, Arena.PlayerMinY, Arena.PlayerMaxY), at.Z);
        scene.SetLocalPosition(Entity, at);

        // As the original: the reload runs down whether or not Fire is held, and a shot is tried
        // each time it runs out.
        m_reload -= deltaTime;
        if (m_reload > 0.0f)
        {
            return;
        }

        m_reload = m_reloadTime;
        if ((input != null) && input.IsDown("Fire"))
        {
            _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(LaserPrefab,
                new Float3(at.X, at.Y + m_muzzle, at.Z + 0.1f));
            _ = FindService<RunAudio>()?.PlayOneShot(ShotSound, AudioBus.Effects, 0.5f);
        }
    }

    private void TakeDamage()
    {
        if (m_dead)
        {
            return;
        }

        m_hitPoints -= 1;
        Emit("PlayerDamaged", 0);
        if (m_hitPoints <= 0)
        {
            m_hitPoints = 0;
            m_dead = true;
            Emit("PlayerHealth", m_hitPoints);
            Emit("PlayerDied", 0);
            return;
        }

        Emit("PlayerHealth", m_hitPoints);
    }

    private void AddHealth(int health)
    {
        if (m_dead)
        {
            return;
        }

        m_hitPoints += health;
        _ = FindService<RunAudio>()?.PlayOneShot(HealthUpSound, AudioBus.Effects);
        Emit("PlayerHealth", m_hitPoints);
    }

    private void Emit(string name, int value) =>
        Scene?.GetSystem<BehaviorSystem>()?.Emit(name, BehaviorValue.FromInt(value));
}
