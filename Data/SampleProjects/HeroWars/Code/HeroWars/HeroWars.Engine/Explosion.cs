using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Scenes;

/// Explosion: an enemy's death (the original's EnemyExplosionScript): the sixteen frames of the
/// explosion atlas (Tools/atlas.py: four a row, frame 0 top left) played once at
/// m_framesPerSecond through the sprite's UvRect, then gone. Thirty frames a second is the rate
/// Stride's SpriteAnimation played the original's at.
public sealed class Explosion : EntityBehavior
{
    private const int Frames = 16;

    private const int Columns = 4;

    [BehaviorProperty]
    private float m_framesPerSecond = 30.0f;

    private float m_age;

    private int m_shown = -1;

    public override void OnStart() => Show(0);

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_age += deltaTime;
        int frame = (int)(m_age * m_framesPerSecond);
        if (frame >= Frames)
        {
            scene.DestroyEntity(Entity);
            return;
        }

        Show(frame);
    }

    private void Show(int frame)
    {
        SpriteComponentManager? sprites = Scene?.GetSystem<SpriteComponentManager>();
        if ((frame == m_shown) || (sprites == null) || !sprites.Has(Entity))
        {
            return;
        }

        m_shown = frame;
        const float cell = 1.0f / Columns;
        // Edit, not Get: the edit is what tells the renderer the sprite changed.
        sprites.Edit(Entity).UvRect = new Float4(
            (frame % Columns) * cell, (frame / Columns) * cell, cell, cell);
    }
}
