using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Random = Diligent.Core.Random;

/// LevelManager: the main scene's spawner (the spawning half of the original's
/// LevelManagerScript; the score, the HUD, the music and the game over are HeroWarsGame's). An
/// enemy ship every m_enemyInterval seconds, the first after m_firstEnemy, and a health pickup
/// every m_healthUpInterval seconds, each at the top of the screen (y m_spawnY) at a whole x from
/// -3 to 2, as the original's Random.Next(-3, 3) chose it.
public sealed class LevelManager : EntityBehavior
{
    /// Prefabs/EnemyShip.
    private static readonly Guid EnemyPrefab = new Guid("cf30a9e8-f300-4d9f-b63c-4bcf097c66f8");

    /// Prefabs/HealthUp.
    private static readonly Guid HealthUpPrefab = new Guid("4053eef1-0820-4a2d-84df-c1cbf7e22670");

    private static Random s_random = Random.FromSystemEntropy();

    [BehaviorProperty]
    private float m_firstEnemy = 3.0f;

    [BehaviorProperty]
    private float m_enemyInterval = 1.0f;

    [BehaviorProperty]
    private float m_healthUpInterval = 10.0f;

    [BehaviorProperty]
    private float m_spawnY = 2.25f;

    private float m_enemyIn;

    private float m_healthUpIn;

    public override void OnStart()
    {
        m_enemyIn = m_firstEnemy;
        m_healthUpIn = m_healthUpInterval;
    }

    public override void OnUpdate(float deltaTime)
    {
        m_enemyIn -= deltaTime;
        if (m_enemyIn <= 0.0f)
        {
            Spawn(EnemyPrefab);
            m_enemyIn = m_enemyInterval;
        }

        m_healthUpIn -= deltaTime;
        if (m_healthUpIn <= 0.0f)
        {
            Spawn(HealthUpPrefab);
            m_healthUpIn = m_healthUpInterval;
        }
    }

    private void Spawn(Guid prefab) =>
        _ = Scene?.GetSystem<PrefabSpawnSystem>()?.Spawn(prefab,
            new Float3(s_random.NextInt(-3, 2), m_spawnY, 0.0f));
}
