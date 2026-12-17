using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Loot: something to take. Walked over, it is taken (a Loot event with its value, a chime, and it
/// is gone). The level's target is taken the same way and says so instead (Taken), so the game
/// (Lamplight) knows the thief may now leave by the exit.
public sealed class Loot : EntityBehavior
{
    [BehaviorProperty]
    [Description("The thief.")]
    private EntityHandle m_thief = EntityHandle.Invalid;

    [BehaviorProperty]
    [Description("What it is worth.")]
    private int m_value = 10;

    [BehaviorProperty]
    [Description("The level's target: carried to the exit, it ends the level.")]
    private bool m_target;

    [BehaviorProperty]
    [Description("How near the thief takes it (m).")]
    private float m_reach = 0.9f;

    [BehaviorProperty]
    [Description("How fast it turns, to catch the eye (turns a second).")]
    private float m_spin = 0.6f;

    /// Degrees.
    private float m_turn;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_turn += m_spin * 360.0f * deltaTime;
        scene.SetLocalRotation(Entity, FromYawPitchRoll(DegreesToRadians(m_turn), 0.0f, 0.0f));
        if (!m_thief.IsAssigned)
        {
            return;
        }

        Float3 a = scene.GetWorldPosition(Entity);
        Float3 b = scene.GetWorldPosition(m_thief);
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        if (((dx * dx) + (dz * dz)) > (m_reach * m_reach))
        {
            return;
        }

        _ = FindService<RunAudio>()?.PlayOneShot3DPath(m_target ? "Audio/Taken" : "Audio/Coins", a);
        scene.GetSystem<BehaviorSystem>()?.Emit(m_target ? "Taken" : "Loot",
            BehaviorValue.FromInt(m_value));
        scene.DestroyEntity(Entity);
    }
}
