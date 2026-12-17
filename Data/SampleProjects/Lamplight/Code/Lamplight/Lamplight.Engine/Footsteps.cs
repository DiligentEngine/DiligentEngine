using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Engine.Physics;
using Diligent.Physics.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Footsteps: the thief's steps. One each stride (the clips' strides, blender/thief.py), the sound
/// of what the foot lands on (the physical material under it, PhysicsHit.Material) and a Noise for
/// whoever listens (the guards): a Float4 of where it was and how loud, 0 to 1. Sneaking is
/// silent; a run is louder than a walk, and gravel louder than boards, grass softer.
public sealed class Footsteps : EntityBehavior
{
    [BehaviorProperty, References(typeof(PhysicalMaterial))]
    [Description("Boards (Surfaces/Wood).")]
    private Guid m_wood;

    [BehaviorProperty, References(typeof(PhysicalMaterial))]
    [Description("Flags (Surfaces/Stone).")]
    private Guid m_stone;

    [BehaviorProperty, References(typeof(PhysicalMaterial))]
    private Guid m_gravel;

    [BehaviorProperty, References(typeof(PhysicalMaterial))]
    private Guid m_grass;

    [BehaviorProperty]
    [Description("Metres a step, sneaking.")]
    private float m_sneakStride = 0.6f;

    [BehaviorProperty]
    [Description("Metres a step, walking.")]
    private float m_walkStride = 0.8f;

    [BehaviorProperty]
    [Description("Metres a step, running.")]
    private float m_runStride = 1.35f;

    [BehaviorProperty]
    [Description("Faster than this (m/s) is a run.")]
    private float m_runSpeed = 3.0f;

    [BehaviorProperty]
    [Description("How loud a walking step is (0..1, on boards).")]
    private float m_walkNoise = 0.4f;

    [BehaviorProperty]
    [Description("How loud a running step is (0..1, on boards).")]
    private float m_runNoise = 1.0f;

    [BehaviorProperty]
    [Description("From the thief's centre down to the floor (m).")]
    private float m_footDrop = 0.9f;

    private float m_travel;

    private int m_take;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        CharacterComponentManager? characters = scene?.GetSystem<CharacterComponentManager>();
        if ((scene == null) || (characters == null) || !characters.Has(Entity))
        {
            return;
        }

        Float3 v = characters.Get(Entity).Velocity;
        float speed = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if (speed < 0.2f)
        {
            m_travel = 0.0f; // stood still: the next step is a whole stride away
            return;
        }

        bool sneaking = FindService<RunInput>()?.IsDown("Sneak") ?? false;
        bool running = !sneaking && (speed > m_runSpeed);
        float stride = sneaking ? m_sneakStride : (running ? m_runStride : m_walkStride);
        m_travel += speed * deltaTime;
        if (m_travel < stride)
        {
            return;
        }

        m_travel -= stride;
        if (!sneaking)
        {
            Step(scene, running ? m_runNoise : m_walkNoise);
        }
    }

    /// A step: what is underfoot, its sound at the foot, and the noise it makes.
    private void Step(Scene scene, float noise)
    {
        PhysicsSceneSystem? physics = scene.GetSystem<PhysicsSceneSystem>();
        if (physics == null)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(Entity);
        PhysicsHit hit = physics.RayCast(at, new Float3(0.0f, -1.0f, 0.0f), m_footDrop + 0.3f);
        if (!hit.Hit)
        {
            return; // in the air
        }

        Guid under = hit.Material;
        string surface = "Wood";
        float loudness = 1.0f;
        if ((m_stone != Guid.Empty) && (under == m_stone))
        {
            surface = "Stone";
            loudness = 0.9f;
        }
        else if ((m_gravel != Guid.Empty) && (under == m_gravel))
        {
            surface = "Gravel";
            loudness = 1.4f;
        }
        else if ((m_grass != Guid.Empty) && (under == m_grass))
        {
            surface = "Grass";
            loudness = 0.4f;
        }

        m_take = (m_take % 3) + 1;
        Float3 foot = hit.Position;
        _ = FindService<RunAudio>()?.PlayOneShot3DPath(
            "Audio/Step" + surface + m_take.ToString(CultureInfo.InvariantCulture), foot);
        scene.GetSystem<BehaviorSystem>()?.Emit("Noise",
            BehaviorValue.FromFloat4(new Float4(foot.X, foot.Y, foot.Z, Min(noise * loudness, 1.0f))));
    }
}
