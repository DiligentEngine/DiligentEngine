using System;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// Coin: a pickup. It spins and bobs, and when the player comes within reach it is collected
/// ("CoinCollected") and gone. On the coin's entity, whose first child is the Coin model.
public sealed class Coin : EntityBehavior
{
    /// FX/FxCoinSparkle: the burst where a coin was taken.
    private static readonly Guid CoinSparkle = new Guid("79e75c17-16be-463b-bc11-fcc09bbb3d7b");

    /// Audio/powerUp7 (Kenney Digital Audio, CC0): the chime of a coin taken.
    private static readonly Guid CoinSound = new Guid("35a2d742-1c8b-4f6e-9782-9a6cc528010b");

    /// The hero looks at the nearest coin within its reach (an AimIkComponent on the Player) that
    /// it can turn its head to: one in front of it, not too steep above or below. A coin behind it
    /// would twist the head over backwards, so it does not count. The coins SHARE these, as one
    /// script module shared them: the first coin to update in a frame starts it over.
    private static double s_lookFrame = -1.0;

    private static float s_lookNearest;

    private float m_radius = 1.3f;
    private float m_spinSpeed = 3.0f;
    private float m_bobHeight = 0.2f;
    private int m_value = 1;
    private float m_lookRadius = 7.0f;
    private float m_lookTurn = 55.0f;
    private float m_lookPitch = 35.0f;

    private EntityHandle m_player;
    private Float3 m_home;
    private float m_time;

    public Coin()
    {
        Properties.Bind("radius", () => m_radius, v => m_radius = v);
        Properties.Bind("spinSpeed", () => m_spinSpeed, v => m_spinSpeed = v);
        Properties.Bind("bobHeight", () => m_bobHeight, v => m_bobHeight = v);
        Properties.Bind("value", () => m_value, v => m_value = v);
        Properties.Bind("lookRadius", () => m_lookRadius, v => m_lookRadius = v);
        Properties.Bind("lookTurn", () => m_lookTurn, v => m_lookTurn = v);
        Properties.Bind("lookPitch", () => m_lookPitch, v => m_lookPitch = v);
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
        scene.GetSystem<BehaviorSystem>()?.Emit("CoinRegistered", BehaviorValue.FromInt(1));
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
            m_home.Y + (MathF.Sin(m_time * 2.5f) * m_bobHeight), m_home.Z));

        if (!m_player.IsAssigned)
        {
            return;
        }

        Float3 here = scene.GetWorldPosition(Entity);
        float distance = Diligent.Core.Math.Distance(scene.GetWorldPosition(m_player), here);
        Look(scene, distance, here);
        if (distance >= m_radius)
        {
            return;
        }

        // A coin still in reach takes the look back next frame.
        SetAimActive(scene, false);
        scene.GetSystem<BehaviorSystem>()?.Emit("CoinCollected", BehaviorValue.FromInt(m_value));
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(CoinSparkle, here);
        _ = FindService<RunAudio>()?.PlayOneShot(CoinSound, AudioBus.Effects, 0.7f);
        scene.DestroyEntity(Entity);
    }

    /// The nearest coin in reach this frame turns the hero's head to it; none, and the head eases
    /// back.
    private void Look(Scene scene, float distance, Float3 here)
    {
        double frame = scene.GetSystem<BehaviorSystem>()?.Elapsed ?? 0.0;
        if (frame != s_lookFrame)
        {
            s_lookFrame = frame;
            s_lookNearest = m_lookRadius;
            SetAimActive(scene, false);
        }

        if ((distance >= s_lookNearest) || !InView(scene, here))
        {
            return;
        }

        s_lookNearest = distance;
        SetAimTarget(scene, here);
    }

    /// Whether the hero can turn its head to this coin: the turn from its facing, and the angle
    /// above or below, each within its limit. The hero's centre stands in for its eyes (the head
    /// is about 0.1 m below it).
    private bool InView(Scene scene, Float3 here)
    {
        Float3 at = scene.GetWorldPosition(m_player);
        Float3 to = new Float3(here.X - at.X, here.Y - at.Y, here.Z - at.Z);
        float flat = MathF.Sqrt((to.X * to.X) + (to.Z * to.Z));
        if (flat < 0.01f)
        {
            return false; // straight above or below
        }

        const float Degrees = MathF.PI / 180.0f;
        if (MathF.Abs(MathF.Atan2(to.Y, flat)) > (m_lookPitch * Degrees))
        {
            return false;
        }

        Float3 facing = Diligent.Core.Math.RotateVector(scene.GetWorldRotation(m_player),
            new Float3(0.0f, 0.0f, 1.0f));
        float facingFlat = MathF.Sqrt((facing.X * facing.X) + (facing.Z * facing.Z));
        if (facingFlat < 0.01f)
        {
            return false;
        }

        float along = ((facing.X * to.X) + (facing.Z * to.Z)) / (facingFlat * flat);
        return along >= MathF.Cos(m_lookTurn * Degrees);
    }

    /// The aim chain's target point, which the animation facade set upstream and which is a field
    /// on the component here.
    private void SetAimTarget(Scene scene, Float3 target)
    {
        AimIkComponentManager? aims = scene.GetSystem<AimIkComponentManager>();
        if ((aims == null) || !aims.Has(m_player))
        {
            return;
        }

        // IkScene.SetTarget is this engine's SetIkTarget: the world point every IK component on
        // the entity reaches for while it names no target entity.
        IkScene.SetTarget(scene, m_player, target);
        aims.Edit(m_player).Active = true;
    }

    private void SetAimActive(Scene scene, bool active)
    {
        AimIkComponentManager? aims = scene.GetSystem<AimIkComponentManager>();
        if ((aims == null) || !aims.Has(m_player))
        {
            return;
        }

        aims.Edit(m_player).Active = active;
    }
}
