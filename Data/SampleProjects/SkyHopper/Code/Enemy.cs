using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// Enemy: a patroller. It walks back and forth along X between two points, facing the way it
/// walks. Touching it hurts the player, unless the player comes down on it from the air, which
/// defeats it ("EnemyDefeated") and bounces the player off it. On the enemy's entity, whose first
/// child is its model.
///
/// Touching is a BOX, not a sphere: within `radius` across the ground and with the player's centre
/// no higher than `touchHeight` above the enemy's origin (and not below it). Only a player in the
/// air and on the way down stomps; one on the ground, walking or standing into the enemy, is hurt,
/// however the enemy's origin sits against the ground the player walks on.
///
/// A FLIER (the bee) is the same enemy in the air: it hovers, bobbing `hoverHeight` up and down,
/// and may patrol across the path (along Z) rather than along it. It is stomped and hurts the
/// same way, measured from where it flies.
public sealed class Enemy : EntityBehavior
{
    /// FX/FxStompStars: the burst where an enemy was stomped.
    private static readonly Guid StompStars = new Guid("ea7a97ea-48e2-4f7b-8761-25e58d6a26a5");

    /// Audio/impactSoft_heavy_000 (Kenney Impact Sounds, CC0): an enemy stomped flat.
    private static readonly Guid SquashSound = new Guid("4d675143-944b-44ef-a561-a1e5d69a4922");

    private float m_patrolDistance = 3.0f;
    private float m_speed = 2.0f;
    private float m_radius = 1.1f;
    private float m_touchHeight = 1.8f;
    private float m_stompSpeed = 1.0f;
    private string m_walkClip = string.Empty;
    private float m_hoverHeight;
    private float m_hoverSpeed = 2.0f;
    private bool m_patrolAlongZ;

    private EntityHandle m_player;
    private Float3 m_home;
    private float m_offset;
    private float m_direction = 1.0f;
    private float m_lastPlayerY;
    private float m_time;

    public Enemy()
    {
        Properties.Bind("patrolDistance", () => m_patrolDistance, v => m_patrolDistance = v);
        Properties.Bind("speed", () => m_speed, v => m_speed = v);
        Properties.Bind("radius", () => m_radius, v => m_radius = v);
        Properties.Bind("touchHeight", () => m_touchHeight, v => m_touchHeight = v);
        Properties.Bind("stompSpeed", () => m_stompSpeed, v => m_stompSpeed = v);
        Properties.Bind("walkClip", () => m_walkClip, v => m_walkClip = v);
        Properties.Bind("hoverHeight", () => m_hoverHeight, v => m_hoverHeight = v);
        Properties.Bind("hoverSpeed", () => m_hoverSpeed, v => m_hoverSpeed = v);
        Properties.Bind("patrolAlongZ", () => m_patrolAlongZ, v => m_patrolAlongZ = v);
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

        EntityHandle model = scene.GetFirstChild(Entity);
        if (model.IsAssigned && (m_walkClip.Length > 0)
            && Guid.TryParse(m_walkClip, out Guid clip))
        {
            SkeletalAnimationComponentManager? animators =
                scene.GetSystem<SkeletalAnimationComponentManager>();
            animators?.SetClip(model, clip);
            animators?.Play(model);
        }

        if (m_player.IsAssigned)
        {
            m_lastPlayerY = scene.GetWorldPosition(m_player).Y;
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_offset += m_direction * m_speed * deltaTime;
        if (m_offset > m_patrolDistance)
        {
            m_offset = m_patrolDistance;
            m_direction = -1.0f;
        }
        else if (m_offset < -m_patrolDistance)
        {
            m_offset = -m_patrolDistance;
            m_direction = 1.0f;
        }

        m_time += deltaTime;
        float bob = MathF.Sin(m_time * m_hoverSpeed) * m_hoverHeight;
        if (m_patrolAlongZ)
        {
            scene.SetLocalPosition(Entity,
                new Float3(m_home.X, m_home.Y + bob, m_home.Z + m_offset));
            scene.SetLocalRotation(Entity, Quaternion.FromAxisAngle(Float3.UnitY,
                (m_direction > 0.0f) ? 0.0f : 3.14159f));
        }
        else
        {
            scene.SetLocalPosition(Entity,
                new Float3(m_home.X + m_offset, m_home.Y + bob, m_home.Z));
            scene.SetLocalRotation(Entity, Quaternion.FromAxisAngle(Float3.UnitY,
                (m_direction > 0.0f) ? 1.5708f : -1.5708f));
        }

        if (!m_player.IsAssigned)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(m_player);
        float fallSpeed = (deltaTime > 0.0f) ? ((m_lastPlayerY - at.Y) / deltaTime) : 0.0f;
        m_lastPlayerY = at.Y;

        Float3 here = scene.GetWorldPosition(Entity);
        float dx = at.X - here.X;
        float dz = at.Z - here.Z;
        float above = at.Y - here.Y;
        if (((dx * dx) + (dz * dz) >= (m_radius * m_radius)) || (above > m_touchHeight)
            || (above < 0.0f))
        {
            return;
        }

        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        bool airborne = (characters != null) && characters.Has(m_player)
            && !characters.Get(m_player).Grounded;
        if (airborne && (fallSpeed >= m_stompSpeed))
        {
            scene.GetSystem<BehaviorSystem>()?.Emit("EnemyDefeated", BehaviorValue.FromInt(1));
            Send(m_player, "Bounce");
            _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(StompStars,
                new Float3(here.X, here.Y + 0.4f, here.Z));
            _ = FindService<RunAudio>()?.PlayOneShot(SquashSound);
            scene.DestroyEntity(Entity);
            return;
        }

        Send(m_player, "Hurt");
    }
}
