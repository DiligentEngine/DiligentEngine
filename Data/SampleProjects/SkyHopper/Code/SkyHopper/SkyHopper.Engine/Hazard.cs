using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;

/// Hazard: spikes and the like. The player touching one is hurt (sent "Hurt"), walking into it or
/// landing on it.
///
/// Touching is a BOX, not a sphere: within `radius` across the ground and with the player's centre
/// no higher than `touchHeight` above the hazard's origin. A sphere could never be reached, since
/// the hazard's own collider stops the player at its side with the player's centre a metre above
/// the ground, and stood on top the centre is higher still (the spikes are 1.5 m tall, so their
/// centre stands 2.5 m above their origin).
public sealed class Hazard : EntityBehavior
{
    private float m_radius = 1.1f;

    private float m_touchHeight = 2.6f;

    private EntityHandle m_player;

    public Hazard()
    {
        Properties.Bind("radius", () => m_radius, v => m_radius = v);
        Properties.Bind("touchHeight", () => m_touchHeight, v => m_touchHeight = v);
    }

    public override void OnStart() =>
        m_player = Scene?.FindEntityByName("Player") ?? EntityHandle.Invalid;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_player.IsAssigned)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(m_player);
        Float3 here = scene.GetWorldPosition(Entity);
        float dx = at.X - here.X;
        float dz = at.Z - here.Z;
        float above = at.Y - here.Y;
        if (((dx * dx) + (dz * dz) < (m_radius * m_radius)) && (above <= m_touchHeight)
            && (above > -0.5f))
        {
            Send(m_player, "Hurt");
        }
    }
}
