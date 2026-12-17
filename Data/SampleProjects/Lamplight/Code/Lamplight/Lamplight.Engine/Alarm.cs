using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Scenes;

/// Alarm: the upper floor's bell. When a guard gives chase (Spotted), it rings, and every guard on
/// the floor hears it and comes to where the thief was seen (a Noise there, loud enough for the
/// whole floor; a guard already giving chase keeps chasing). The game says so (Alarm). Once rung
/// it rests a while before it can ring again.
public sealed class Alarm : EntityBehavior
{
    [BehaviorProperty]
    [Description("The thief.")]
    private EntityHandle m_thief = EntityHandle.Invalid;

    [BehaviorProperty]
    [Description("How loud: a noise of loudness 1 is heard 14 m away.")]
    private float m_loudness = 40.0f;

    [BehaviorProperty]
    [Description("Seconds before it can ring again.")]
    private float m_rest = 8.0f;

    private float m_resting;

    public Alarm()
    {
        Messages.Subscribe("Spotted", _ => Spotted());
    }

    public override void OnUpdate(float deltaTime)
    {
        if (m_resting > 0.0f)
        {
            m_resting -= deltaTime;
        }
    }

    private void Spotted()
    {
        Scene? scene = Scene;
        if ((m_resting > 0.0f) || !m_thief.IsAssigned || (scene == null))
        {
            return;
        }

        m_resting = m_rest;
        Float3 at = scene.GetWorldPosition(m_thief);
        _ = FindService<RunAudio>()?.PlayOneShot3DPath("Audio/Bell", at);
        BehaviorSystem? bus = scene.GetSystem<BehaviorSystem>();
        bus?.Emit("Noise", BehaviorValue.FromFloat4(new Float4(at.X, at.Y, at.Z, m_loudness)));
        bus?.Emit("Alarm", BehaviorValue.FromFloat3(at));
    }
}
