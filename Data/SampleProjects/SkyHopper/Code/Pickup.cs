using System;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// Pickup: something worth taking that is not a coin, a heart (a life) or a gem (a bonus). It
/// spins and bobs like a coin, and when the player comes within reach it is taken: the event named
/// in `takenEvent` goes out with `value` ("LifeCollected", "GemCollected"), a sparkle and a chime
/// mark it, and it is gone. On the pickup's entity, whose first child is its model.
public sealed class Pickup : EntityBehavior
{
    /// FX/FxCoinSparkle: the burst where something was taken.
    private static readonly Guid TakenSparkle = new Guid("79e75c17-16be-463b-bc11-fcc09bbb3d7b");

    /// Audio/powerUp7 (Kenney Digital Audio, CC0), played higher than a coin's.
    private static readonly Guid TakenSound = new Guid("35a2d742-1c8b-4f6e-9782-9a6cc528010b");

    private string m_takenEvent = "LifeCollected";
    private int m_value = 1;
    private float m_radius = 1.3f;
    private float m_spinSpeed = 2.0f;
    private float m_bobHeight = 0.25f;
    private float m_chimePitch = 1.3f;

    private EntityHandle m_player;
    private Float3 m_home;
    private float m_time;

    public Pickup()
    {
        Properties.Bind("takenEvent", () => m_takenEvent, v => m_takenEvent = v);
        Properties.Bind("value", () => m_value, v => m_value = v);
        Properties.Bind("radius", () => m_radius, v => m_radius = v);
        Properties.Bind("spinSpeed", () => m_spinSpeed, v => m_spinSpeed = v);
        Properties.Bind("bobHeight", () => m_bobHeight, v => m_bobHeight = v);
        Properties.Bind("chimePitch", () => m_chimePitch, v => m_chimePitch = v);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_player = scene.FindEntityByName("Player");
        m_home = scene.GetLocalTransform(Entity).Position;
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_time += deltaTime;
        scene.SetLocalRotation(Entity,
            Quaternion.FromAxisAngle(Float3.UnitY, m_time * m_spinSpeed));
        scene.SetLocalPosition(Entity, new Float3(m_home.X,
            m_home.Y + (MathF.Sin(m_time * 2.0f) * m_bobHeight), m_home.Z));

        Float3 here = scene.GetWorldPosition(Entity);
        if (!m_player.IsAssigned
            || (Diligent.Core.Math.Distance(scene.GetWorldPosition(m_player), here) >= m_radius))
        {
            return;
        }

        scene.GetSystem<BehaviorSystem>()?.Emit(m_takenEvent, BehaviorValue.FromInt(m_value));
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(TakenSparkle, here);
        _ = FindService<RunAudio>()?.PlayOneShot(TakenSound, AudioBus.Effects, 0.8f, m_chimePitch);
        FindService<RunInput>()?.Rumble(0.1f, 0.5f, 0.12f);
        scene.DestroyEntity(Entity);
    }
}
