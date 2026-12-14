using System;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;

/// Gem: a pickup off the safe line. It spins and bobs, and when the rider comes within reach it is
/// taken ("GemCollected"), with a sparkle and a chime. Taken, its model hides; the gem itself
/// stays, so a new run ("RunRestart") brings it back. On the gem's entity, whose first child is
/// the Gem model. Placed by Tools/course.py, in rows beside the course between the gates.
public sealed class Gem : EntityBehavior
{
    /// Prefabs/GemSparkle (gems.py): the burst where a gem was taken.
    private static readonly Guid GemSparkle = new Guid("5c2cd38c-e38a-40cf-b7b4-8ca29fb62340");

    /// Audio/GemChime (sounds.py): the chime of a gem taken.
    private static readonly Guid GemChime = new Guid("7ec30d2b-5b73-4f96-a402-dc4df06f92c6");

    private float m_radius = 1.4f;

    private float m_spinSpeed = 2.5f;

    private float m_bobHeight = 0.15f;

    private int m_value = 1;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private EntityHandle m_model = EntityHandle.Invalid;

    private bool m_taken;

    private float m_time;

    public Gem()
    {
        Properties.Bind("radius", () => m_radius, v => m_radius = v);
        Properties.Bind("spinSpeed", () => m_spinSpeed, v => m_spinSpeed = v);
        Properties.Bind("bobHeight", () => m_bobHeight, v => m_bobHeight = v);
        Properties.Bind("value", () => m_value, v => m_value = v);

        // A new run: the gem is back for the taking.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_taken = false;
            if (m_model.IsAssigned)
            {
                Scene?.SetActive(m_model, true);
            }
        });
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_rider = scene.FindEntityByName("Rider");
        m_model = scene.GetFirstChild(Entity);

        // Gems along the course bob out of step with each other.
        m_time = scene.GetWorldPosition(Entity).Z * 0.37f;
        scene.GetSystem<BehaviorSystem>()?.Emit("GemRegistered", BehaviorValue.FromInt(m_value));
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (m_taken || (scene == null) || !m_model.IsAssigned)
        {
            return;
        }

        m_time += deltaTime;
        scene.SetLocalRotation(m_model,
            Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), m_time * m_spinSpeed));
        scene.SetLocalPosition(m_model,
            new Float3(0.0f, Sin(m_time * 2.2f) * m_bobHeight, 0.0f));

        if (!m_rider.IsAssigned)
        {
            return;
        }

        // A world position read in an update is this frame's.
        Float3 here = scene.GetWorldPosition(Entity);
        if (Distance(scene.GetWorldPosition(m_rider), here) >= m_radius)
        {
            return;
        }

        m_taken = true;
        scene.SetActive(m_model, false);
        scene.GetSystem<BehaviorSystem>()?.Emit("GemCollected", BehaviorValue.FromInt(m_value));
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(GemSparkle, here);
        _ = FindService<RunAudio>()?.PlayOneShot(GemChime, AudioBus.Effects, 0.6f);
    }
}
