using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;

/// Mover: moves an entity back and forth and spins it, a saw sliding along its track or a spiky
/// ball swinging across a bridge. The motion is a smooth swing (a sine) from where it was placed,
/// `distance` either side along `axis`; the spin is about `spinAxis`. With a Hazard on the same
/// entity, the hazard hurts wherever the mover has taken it.
public sealed class Mover : EntityBehavior
{
    [BehaviorProperty]
    private Float3 m_axis = new Float3(1.0f, 0.0f, 0.0f);

    [BehaviorProperty]
    private float m_distance = 2.0f;

    [BehaviorProperty]
    private float m_rate = 1.0f;

    [BehaviorProperty]
    private float m_phase;

    [BehaviorProperty]
    private Float3 m_spinAxis = new Float3(0.0f, 0.0f, 1.0f);

    [BehaviorProperty]
    private float m_spinSpeed;

    private Float3 m_home;
    private Quaternion m_rest = Quaternion.Identity;
    private float m_time;

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Transform placed = scene.GetLocalTransform(Entity);
        m_home = placed.Position;
        m_rest = placed.Rotation;
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_time += deltaTime;
        float swing = MathF.Sin(((m_time * m_rate) + m_phase) * MathF.Tau) * m_distance;
        scene.SetLocalPosition(Entity, new Float3(m_home.X + (m_axis.X * swing),
            m_home.Y + (m_axis.Y * swing), m_home.Z + (m_axis.Z * swing)));

        if (m_spinSpeed != 0.0f)
        {
            scene.SetLocalRotation(Entity,
                Quaternion.FromAxisAngle(m_spinAxis, m_time * m_spinSpeed) * m_rest);
        }
    }
}
