using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Behavior;
using Diligent.Scenes;

/// Exit: the way out of a level (a trigger volume). The thief walking in says so (Escaped); the
/// game (Lamplight) ends the level if he carries the target, or tells him to find it.
public sealed class Exit : EntityBehavior
{
    [BehaviorProperty]
    [Description("The thief.")]
    private EntityHandle m_thief = EntityHandle.Invalid;

    public Exit()
    {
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
