using System;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Scenes;
using Navigation;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// Pedestrian: wanders the block on the navmesh, picking a spot around the ring road (on a verge
/// or across it), walking there, then picking another. The Level sets the walking speed
/// ("PedestrianSpeed") and says where the ring road runs ("BlockRing"), which sets the band the
/// walks stay in.
///
/// The figure (Models/Town/PedestrianModel) turns toward where it walks, easing round rather than
/// snapping, and its Walk clip (two 0.65 m steps a second) plays at the pace it walks.
public sealed class Pedestrian : EntityBehavior
{
    private static Random s_where = Random.FromSystemEntropy();

    private float m_speed = 1.6f;

    private float m_inner = 18.0f;

    private float m_outer = 31.0f;

    private Guid m_walkClip;

    private float m_walkMetres = 1.3f;

    private bool m_walking;

    private EntityHandle m_figure = EntityHandle.Invalid;

    /// Radians; 0 faces +Z.
    private float m_yaw;

    public Pedestrian()
    {
        Properties.Bind("speed", () => m_speed, v => m_speed = v);
        Properties.Bind("inner", () => m_inner, v => m_inner = v);
        Properties.Bind("outer", () => m_outer, v => m_outer = v);
        Properties.Bind("walkClip", BehaviorValueKind.Asset,
            () => BehaviorValue.FromAsset(m_walkClip), value => m_walkClip = value.AsAsset());
        Properties.Bind("walkMetres", () => m_walkMetres, v => m_walkMetres = v);

        Messages.Subscribe("PedestrianSpeed", value =>
        {
            m_speed = value.AsFloat();
            SetMaxSpeed(m_speed);
        });
        Messages.Subscribe("BlockRing", value =>
        {
            float ring = value.AsFloat();
            m_inner = ring - 6.0f;
            m_outer = ring + 7.0f;
            PickTarget();
        });
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        SetMaxSpeed(m_speed);
        PickTarget();

        m_figure = scene.FindChildByName(Entity, "PedestrianModel");
        if (!m_figure.IsAssigned || (m_walkClip == Guid.Empty))
        {
            return;
        }

        SkeletalAnimationComponentManager? animators =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        if ((animators == null) || !animators.Has(m_figure))
        {
            return;
        }

        animators.SetClip(m_figure, m_walkClip);
        animators.Play(m_figure);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        NavAgentComponentManager? agents = scene?.GetSystem<NavAgentComponentManager>();
        if ((scene == null) || (agents == null) || !agents.Has(Entity))
        {
            return;
        }

        if (m_walking && agents.Get(Entity).Finished)
        {
            PickTarget();
        }

        // Face the way the walk goes (turning the short way round, a few times a second), and step
        // at the pace of it; standing, the figure stands still.
        Float3 velocity = agents.Get(Entity).DesiredVelocity;
        float pace = Sqrt((velocity.X * velocity.X) + (velocity.Z * velocity.Z));
        if (pace > 0.05f)
        {
            float turn = Atan2(velocity.X, velocity.Z) - m_yaw;
            while (turn > 3.14159f)
            {
                turn -= 6.28318f;
            }

            while (turn < -3.14159f)
            {
                turn += 6.28318f;
            }

            float ease = 8.0f * deltaTime;
            m_yaw += turn * ((ease < 1.0f) ? ease : 1.0f);
            scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
        }

        if (m_figure.IsAssigned)
        {
            SkeletalAnimationComponentManager? animators =
                scene.GetSystem<SkeletalAnimationComponentManager>();
            if ((animators != null) && animators.Has(m_figure))
            {
                animators.Get(m_figure).Speed = pace / m_walkMetres;
            }
        }
    }

    private void SetMaxSpeed(float speed)
    {
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).MaxSpeed = speed;
        }
    }

    /// A point in the band around the ring road, on one of its four sides.
    private void PickTarget()
    {
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents == null) || !agents.Has(Entity))
        {
            return;
        }

        float along = s_where.NextFloat(-m_outer, m_outer);
        float across = s_where.NextFloat(m_inner, m_outer);
        if (s_where.NextBool())
        {
            across = -across;
        }

        float x = along;
        float z = across;
        if (s_where.NextBool())
        {
            x = across;
            z = along;
        }

        agents.Get(Entity).Navigate(new Float3(x, 0.0f, z));
        m_walking = true;
    }
}
