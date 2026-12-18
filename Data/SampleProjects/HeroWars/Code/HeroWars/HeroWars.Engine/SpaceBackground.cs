using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;

/// SpaceBackground: one tile of the scrolling star field (the original's SpaceBackgroundScript).
/// Two tiles, m_tileSize apart, slide down at m_scrollSpeed and each jumps back up by a tile as
/// it slides a whole tile, so the field scrolls without a seam.
public sealed class SpaceBackground : EntityBehavior
{
    [BehaviorProperty]
    private float m_tileSize = 4.5f;

    [BehaviorProperty]
    private float m_scrollSpeed = 0.4f;

    private Float3 m_start;

    private float m_time;

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene != null)
        {
            m_start = scene.GetLocalTransform(Entity).Position;
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_time += deltaTime;
        float travel = m_time * m_scrollSpeed;
        float offset = travel - (System.MathF.Floor(travel / m_tileSize) * m_tileSize);
        scene.SetLocalPosition(Entity, new Float3(m_start.X, m_start.Y - offset, m_start.Z));
    }
}
