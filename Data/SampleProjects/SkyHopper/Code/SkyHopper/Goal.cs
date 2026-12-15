using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Behavior;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// Goal: the level's end. The player reaching the flag emits "GoalReached", once.
public sealed class Goal : EntityBehavior
{
    /// FX/FxConfetti: the celebration at the flag.
    private static readonly Guid Confetti = new Guid("64e192f4-cf9f-497d-9511-e570fc140b3c");

    private float m_radius = 1.8f;

    private EntityHandle m_player;

    private bool m_reached;

    public Goal() => Properties.Bind("radius", () => m_radius, v => m_radius = v);

    public override void OnStart() =>
        m_player = Scene?.FindEntityByName("Player") ?? EntityHandle.Invalid;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (m_reached || (scene == null) || !m_player.IsAssigned)
        {
            return;
        }

        Float3 here = scene.GetWorldPosition(Entity);
        if (Diligent.Core.Math.Distance(scene.GetWorldPosition(m_player), here) >= m_radius)
        {
            return;
        }

        m_reached = true;
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(Confetti,
            new Float3(here.X, here.Y + 1.0f, here.Z));
        Send(m_player, "Celebrate");
        scene.GetSystem<BehaviorSystem>()?.Emit("GoalReached", BehaviorValue.FromInt(0));
    }
}
