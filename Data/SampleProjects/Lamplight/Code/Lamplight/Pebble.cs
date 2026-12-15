using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Scenes;

/// Pebble: a thrown stone (Thief throws it). Its first hard landing clacks and makes a Noise there,
/// loud enough to draw a guard who hears it (Guard) away to look. Gone a while after.
public sealed class Pebble : EntityBehavior
{
    /// How loud its landing is (0..1).
    private float m_loudness = 1.0f;

    /// Landing slower than this (m/s) is not a clack.
    private float m_hardLanding = 1.5f;

    /// Seconds before the pebble is gone.
    private float m_lifetime = 6.0f;

    private float m_age;

    private bool m_landed;

    public Pebble()
    {
        Properties.Bind("loudness", () => m_loudness, v => m_loudness = v);
        Properties.Bind("hardLanding", () => m_hardLanding, v => m_hardLanding = v);
        Properties.Bind("lifetime", () => m_lifetime, v => m_lifetime = v);

        // A contact carries the other entity, the point, the normal and the speed, in that order.
        Messages.SubscribeArgs("contactBegin",
            args => ContactBegin(args[1].AsFloat3(), args[3].AsFloat()));
    }

    private void ContactBegin(Float3 point, float speed)
    {
        if (m_landed || (speed < m_hardLanding))
        {
            return;
        }

        m_landed = true;
        _ = FindService<RunAudio>()?.PlayOneShot3DPath("Audio/StepStone2", point);
        Scene?.GetSystem<BehaviorSystem>()?.Emit("Noise",
            BehaviorValue.FromFloat4(new Float4(point.X, point.Y, point.Z, m_loudness)));
    }

    public override void OnUpdate(float deltaTime)
    {
        m_age += deltaTime;
        if (m_age >= m_lifetime)
        {
            Scene?.DestroyEntity(Entity);
        }
    }
}
