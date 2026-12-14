using System;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Scenes;
using Random = Diligent.Core.Random;

/// FollowCamera: a platformer camera, behind and above the player at a fixed offset, springing
/// after it and aiming just above it. The offset NEVER TURNS, so the controls stay world
/// relative: forward is always away from the camera.
public sealed class FollowCamera : EntityBehavior
{
    /// The shake's jitter. The engine's Random is PCG32 and seedable; this one takes system
    /// entropy, since a camera's shake wants no repeatable sequence.
    ///
    /// ALIASED because this file is not under Diligent: with  and
    ///  a bare Random is ambiguous, which Random's own documentation says
    /// game code will meet.
    private static Random s_jitter = Random.FromSystemEntropy();

    private EntityHandle m_target;
    private float m_distance = 11.0f;
    private float m_height = 6.0f;
    private float m_lookHeight = 1.0f;
    private float m_positionSmoothing = 5.0f;
    private float m_shakeDecay = 6.0f;

    /// The shake's strength now (m), set by "Shake" and decaying to nothing.
    private float m_shake;

    /// Where the follow has the camera, before any shake.
    private Float3 m_followPos;

    public FollowCamera()
    {
        Properties.Bind("target", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_target), v => m_target = v.AsEntity());
        Properties.Bind("distance", () => m_distance, v => m_distance = v);
        Properties.Bind("height", () => m_height, v => m_height = v);
        Properties.Bind("lookHeight", () => m_lookHeight, v => m_lookHeight = v);
        Properties.Bind("positionSmoothing", () => m_positionSmoothing,
            v => m_positionSmoothing = v);
        Properties.Bind("shakeDecay", () => m_shakeDecay, v => m_shakeDecay = v);

        // Something jolted the view: a hit, a landing from high up. Strength in metres.
        Messages.Subscribe("Shake", value =>
        {
            float strength = value.AsFloat();
            if (strength > m_shake)
            {
                m_shake = strength;
            }
        });
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_target.IsAssigned)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(m_target);
        Float3 start = new Float3(at.X, at.Y + m_height, at.Z + m_distance);
        scene.SetLocalPosition(Entity, start);
        m_followPos = start;
        FaceToward(scene, start, new Float3(at.X, at.Y + m_lookHeight, at.Z));
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || (deltaTime <= 0.0f) || !m_target.IsAssigned)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(m_target);
        Float3 desired = new Float3(at.X, at.Y + m_height, at.Z + m_distance);
        float k = Clamp01(m_positionSmoothing * deltaTime);
        Float3 moved = new Float3(m_followPos.X + ((desired.X - m_followPos.X) * k),
            m_followPos.Y + ((desired.Y - m_followPos.Y) * k),
            m_followPos.Z + ((desired.Z - m_followPos.Z) * k));
        m_followPos = moved;
        scene.SetLocalPosition(Entity, moved);
        FaceToward(scene, moved, new Float3(at.X, at.Y + m_lookHeight, at.Z));

        // The shake rides on top of the follow, which never sees it.
        if (m_shake <= 0.001f)
        {
            return;
        }

        scene.SetLocalPosition(Entity, new Float3(moved.X + Range(m_shake),
            moved.Y + Range(m_shake), moved.Z));
        m_shake -= m_shake * Clamp01(m_shakeDecay * deltaTime);
    }

    private static float Range(float extent) => s_jitter.NextFloat(-extent, extent);

    private static float Clamp01(float v) => System.Math.Clamp(v, 0.0f, 1.0f);

    /// Tilts the camera's forward (-Z) down toward `to`. The camera never turns (it always looks
    /// down -Z), so the aim is a PITCH alone: a rotation about +X, negative to look down.
    private void FaceToward(Scene scene, Float3 from, Float3 to)
    {
        float dy = to.Y - from.Y;
        float dz = from.Z - to.Z;
        if ((MathF.Abs(dy) + MathF.Abs(dz)) < 0.0001f)
        {
            return;
        }

        scene.SetLocalRotation(Entity,
            Quaternion.FromAxisAngle(Float3.UnitX, MathF.Atan2(dy, dz)));
    }
}
