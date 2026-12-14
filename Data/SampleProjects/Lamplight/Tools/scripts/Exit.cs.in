using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Scenes;

/// Exit: the way out of a level (a trigger volume). The thief walking in says so (Escaped); the
/// game (Lamplight) ends the level if he carries the target, or tells him to find it.
public sealed class Exit : EntityBehavior
{
    /// The thief.
    private EntityHandle m_thief = EntityHandle.Invalid;

    public Exit()
    {
        Properties.Bind("thief", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_thief), value => m_thief = value.AsEntity());

        // A trigger carries the other entity alone.
        Messages.SubscribeArgs("triggerEnter", args => TriggerEnter(args[0].AsEntity()));
    }

    private void TriggerEnter(EntityHandle other)
    {
        Scene? scene = Scene;
        if (!m_thief.IsAssigned || (other != m_thief) || (scene == null))
        {
            return;
        }

        scene.GetSystem<BehaviorSystem>()?.Emit("Escaped",
            BehaviorValue.FromFloat3(scene.GetWorldPosition(Entity)));
    }
}
