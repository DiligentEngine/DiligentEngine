using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Behavior;
using Diligent.Scenes;

/// Checkpoint: a trigger volume the thief walks into. From then on a catch sends him back here (a
/// Checkpoint event with where to stand, which Thief keeps). Once each.
public sealed class Checkpoint : EntityBehavior
{
    [BehaviorProperty]
    [Description("The thief.")]
    private EntityHandle m_thief = EntityHandle.Invalid;

    private bool m_reached;

    public Checkpoint()
    {
        // A trigger carries the other entity alone.
        Messages.SubscribeArgs("triggerEnter", args => TriggerEnter(args[0].AsEntity()));
    }

    private void TriggerEnter(EntityHandle other)
    {
        Scene? scene = Scene;
        if (m_reached || !m_thief.IsAssigned || (other != m_thief) || (scene == null))
        {
            return;
        }

        m_reached = true;
        scene.GetSystem<BehaviorSystem>()?.Emit("Checkpoint",
            BehaviorValue.FromFloat3(scene.GetWorldPosition(Entity)));
    }
}
