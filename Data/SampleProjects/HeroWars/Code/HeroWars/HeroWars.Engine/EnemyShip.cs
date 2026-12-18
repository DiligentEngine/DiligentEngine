using System;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Random = Diligent.Core.Random;

/// EnemyShip: an enemy (the original's EnemyShip and EnemyCollisionScript). It drifts down at
/// m_fallSpeed and sideways at -1, 0 or 1 units a second, chosen as it starts (the original's
/// LevelManager chose it as it spawned the ship); every m_reloadTime seconds it fires a bullet down
/// on a coin toss; it is gone, unscored, once it leaves the screen.
///
/// A player's laser hitting it ("Hit", sent by the laser) or its touching the player (which takes
/// a hit point) kills it: the explosion, its sound at 0.3, and "EnemyKilled" on the scene bus,
/// which scores a point. That a ship rammed into the player scores too is the original's rule:
/// its death broadcast did not ask how it died.
public sealed class EnemyShip : EntityBehavior
{
    /// Prefabs/EnemyBullet: what it fires.
    private static readonly Guid BulletPrefab = new Guid("7005d330-094b-44b6-a0b6-06756a3bc3f7");

    /// Prefabs/EnemyExplosion: where it dies.
    private static readonly Guid ExplosionPrefab = new Guid("b713a5bd-0ff2-4a8c-b4a5-ca7d30785525");

    /// Audio/explosion (from the original project, licence unknown): its death.
    private static readonly Guid ExplosionSound = new Guid("49987d0f-a0fc-4740-8fa6-ed083ea48760");

    private static Random s_random = Random.FromSystemEntropy();

    [BehaviorProperty]
    private float m_fallSpeed = 1.0f;

    [BehaviorProperty]
    private float m_reloadTime = 0.2f;

    /// The chance a reload ends in a shot.
    [BehaviorProperty]
    private float m_fireChance = 0.5f;

    /// Below its centre, where a bullet leaves it.
    [BehaviorProperty]
    private float m_muzzle = 0.35f;

    private float m_driftX;

    private float m_reload;

    private bool m_dead;

    public EnemyShip()
    {
        Messages.Subscribe("Hit", Die);
    }

    public override void OnStart()
    {
        m_driftX = s_random.NextInt(-1, 1);
        Scene? scene = Scene;
        if (scene != null)
        {
            Arena.AddEnemy(scene, Entity);
        }
    }

    public override void OnDestroy()
    {
        Scene? scene = Scene;
        if (scene != null)
        {
            Arena.RemoveEnemy(scene, Entity);
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || m_dead)
        {
            return;
        }

        Float3 at = scene.GetLocalTransform(Entity).Position;
        at = new Float3(at.X + (m_driftX * deltaTime), at.Y - (m_fallSpeed * deltaTime), at.Z);
        scene.SetLocalPosition(Entity, at);

        m_reload -= deltaTime;
        if (m_reload <= 0.0f)
        {
            m_reload = m_reloadTime;
            if (s_random.NextFloat() < m_fireChance)
            {
                _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(BulletPrefab,
                    new Float3(at.X, at.Y - m_muzzle, at.Z + 0.1f));
            }
        }

        if ((at.X < -4.0f) || (at.X > 4.0f) || (at.Y < -3.0f))
        {
            m_dead = true;
            scene.DestroyEntity(Entity);
            return;
        }

        EntityHandle player = Arena.TouchesPlayer(scene, at, Arena.EnemyHalf);
        if (player.IsAssigned)
        {
            Send(player, "Damage");
            Die();
        }
    }

    private void Die()
    {
        Scene? scene = Scene;
        if ((scene == null) || m_dead)
        {
            return;
        }

        m_dead = true;
        Float3 at = scene.GetWorldPosition(Entity);
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(ExplosionPrefab,
            new Float3(at.X, at.Y, at.Z + 0.2f));
        _ = FindService<RunAudio>()?.PlayOneShot(ExplosionSound, AudioBus.Effects, 0.3f);
        scene.GetSystem<BehaviorSystem>()?.Emit("EnemyKilled");
        scene.DestroyEntity(Entity);
    }
}
