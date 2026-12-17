using System;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Scenes;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// Stroller: crosses the title backdrop along X, from `xFrom` to `xTo`, then after a pause comes
/// round again from the start, a car on the road or a person on the pavement. It moves itself,
/// not a navigation agent (the backdrop has no navmesh), and faces the way it goes.
///
/// Its model is its first child. With a walk clip, the clip plays at the pace it moves (over the
/// metres the clip covers at speed 1); a car has none.
public sealed class Stroller : EntityBehavior
{
    private static Random s_where = Random.FromSystemEntropy();

    [BehaviorProperty]
    private float m_xFrom = -30.0f;

    [BehaviorProperty]
    private float m_xTo = 30.0f;

    [BehaviorProperty]
    private float m_speed = 1.4f;

    [BehaviorProperty]
    private float m_pause = 6.0f;

    [BehaviorProperty, References(typeof(AnimationClip))]
    private Guid m_walkClip;

    [BehaviorProperty]
    private float m_walkMetres = 1.3f;

    private float m_x;

    private float m_wait;

    private EntityHandle m_model = EntityHandle.Invalid;

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        // Somewhere along the way already, so the backdrop is busy from the first frame.
        m_x = s_where.NextFloat(m_xFrom, m_xTo);
        float heading = (m_xTo > m_xFrom) ? 90.0f : -90.0f;
        scene.SetLocalRotation(Entity,
            FromYawPitchRoll(DegreesToRadians(heading), 0.0f, 0.0f));
        Place();

        m_model = scene.GetFirstChild(Entity);
        if (!m_model.IsAssigned || (m_walkClip == Guid.Empty))
        {
            return;
        }

        SkeletalAnimationComponentManager? animators =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        if ((animators == null) || !animators.Has(m_model))
        {
            return;
        }

        animators.SetClip(m_model, m_walkClip);
        animators.Play(m_model);
        animators.Edit(m_model).Speed = m_speed / m_walkMetres;
    }

    public override void OnUpdate(float deltaTime)
    {
        if (m_wait > 0.0f)
        {
            m_wait -= deltaTime;
            if (m_wait <= 0.0f)
            {
                m_x = m_xFrom;
                Place();
            }

            return;
        }

        float way = (m_xTo > m_xFrom) ? 1.0f : -1.0f;
        m_x += way * m_speed * deltaTime;
        if (((m_x - m_xTo) * way) >= 0.0f)
        {
            m_wait = s_where.NextFloat(0.5f, m_pause);
        }

        Place();
    }

    private void Place()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 at = scene.GetLocalTransform(Entity).Position;
        scene.SetLocalPosition(Entity, new Float3(m_x, at.Y, at.Z));
    }
}
