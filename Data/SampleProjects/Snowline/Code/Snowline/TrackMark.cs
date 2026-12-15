using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Render;
using Diligent.Scenes;

/// TrackMark: one stretch of the board's track in the snow (Prefabs/TrackMark, effects.py). It
/// lies as it was dropped, fades over the end of its life and removes itself, so the track behind
/// the rider stays a few seconds long.
public sealed class TrackMark : EntityBehavior
{
    private float m_life = 6.0f;

    private float m_fade = 2.0f;

    private float m_age;

    /// The decal's alpha as authored, read at the first update.
    private float m_alpha = -1.0f;

    public TrackMark()
    {
        Properties.Bind("life", () => m_life, v => m_life = v);
        Properties.Bind("fade", () => m_fade, v => m_fade = v);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_age += deltaTime;

        EntityHandle decal = scene.GetFirstChild(Entity);
        DecalComponentManager? decals = scene.GetSystem<DecalComponentManager>();
        if (decal.IsAssigned && (decals != null) && decals.Has(decal))
        {
            Color colour = decals.Get(decal).Color;
            if (m_alpha < 0.0f)
            {
                m_alpha = colour.A;
            }

            float left = m_life - m_age;
            float k = (left < m_fade) ? ((left > 0.0f) ? (left / m_fade) : 0.0f) : 1.0f;
            decals.Get(decal).Color = new Color(colour.R, colour.G, colour.B, m_alpha * k);
        }

        if (m_age >= m_life)
        {
            scene.DestroyEntity(Entity);
        }
    }
}
