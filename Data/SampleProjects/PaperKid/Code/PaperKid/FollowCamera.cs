using Diligent.Core;
using Diligent.Behavior;
using Diligent.Scenes;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// FollowCamera: the chase camera. It springs toward a seat behind and above the target and aims
/// at it. "Behind" is the camera's own lag: as the bike rides on, the camera falls back, so the
/// ground direction from the bike back to the camera already points the right way. A crash
/// ("BikeCrashed") shakes it.
public sealed class FollowCamera : EntityBehavior
{
    private static Random s_shakeJitter = Random.FromSystemEntropy();

    private EntityHandle m_target = EntityHandle.Invalid;

    private float m_distance = 8.0f;

    private float m_height = 3.4f;

    private float m_lookHeight = 1.2f;

    private float m_positionSmoothing = 4.5f;

    private float m_shakeTime = 0.35f;

    private float m_shakeAmount = 0.35f;

    /// The follow works on an UNSHAKEN position; a crash's shake is added only to where the camera
    /// is drawn, dying away, so it never pulls the follow off course.
    private Float3 m_base;

    private float m_shake;

    public FollowCamera()
    {
        Properties.Bind("target", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_target), value => m_target = value.AsEntity());
        Properties.Bind("distance", () => m_distance, v => m_distance = v);
        Properties.Bind("height", () => m_height, v => m_height = v);
        Properties.Bind("lookHeight", () => m_lookHeight, v => m_lookHeight = v);
        Properties.Bind("positionSmoothing", () => m_positionSmoothing, v => m_positionSmoothing = v);
        Properties.Bind("shakeTime", () => m_shakeTime, v => m_shakeTime = v);
        Properties.Bind("shakeAmount", () => m_shakeAmount, v => m_shakeAmount = v);
        Messages.Subscribe("BikeCrashed", () => m_shake = m_shakeTime);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_target.IsAssigned)
        {
            return;
        }

        // Start straight behind the bike's facing, not wherever the scene put the camera.
        Float3 at = scene.GetWorldPosition(m_target);
        Float3 back = RotateVector(scene.GetLocalTransform(m_target).Rotation,
            new Float3(0.0f, 0.0f, -1.0f));
        Float3 seat = new Float3(at.X + (back.X * m_distance), at.Y + m_height,
            at.Z + (back.Z * m_distance));
        scene.SetLocalPosition(Entity, seat);
        m_base = seat;
        FaceToward(seat, new Float3(at.X, at.Y + m_lookHeight, at.Z));
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || (deltaTime <= 0.0f) || !m_target.IsAssigned)
        {
            return;
        }

        // The target's LOCAL position (the bike is a root): physics has already written this
        // frame's interpolated pose there.
        Float3 at = scene.GetLocalTransform(m_target).Position;
        Float3 camera = m_base;
        float backX = camera.X - at.X;
        float backZ = camera.Z - at.Z;
        float flat = Sqrt((backX * backX) + (backZ * backZ));
        if (flat < 0.001f)
        {
            backX = 0.0f;
            backZ = 1.0f;
            flat = 1.0f;
        }

        Float3 seat = new Float3(at.X + (backX / flat * m_distance), at.Y + m_height,
            at.Z + (backZ / flat * m_distance));
        Float3 next = Lerp(camera, seat, Clamp(m_positionSmoothing * deltaTime, 0.0f, 1.0f));
        m_base = next;

        if (m_shake > 0.0f)
        {
            m_shake -= deltaTime;
            float k = m_shakeAmount * Clamp(m_shake / m_shakeTime, 0.0f, 1.0f);
            next = new Float3(next.X + s_shakeJitter.NextFloat(-k, k),
                next.Y + s_shakeJitter.NextFloat(-k, k),
                next.Z + s_shakeJitter.NextFloat(-k, k));
        }

        scene.SetLocalPosition(Entity, next);
        FaceToward(next, new Float3(at.X, at.Y + m_lookHeight, at.Z));
    }

    /// Engine forward is -Z: yaw is atan2(-x, -z), and a positive pitch looks up.
    private void FaceToward(Float3 from, Float3 to)
    {
        Float3 direction = to - from;
        float length = Length(direction);
        if (length < 0.0001f)
        {
            return;
        }

        Scene?.SetLocalRotation(Entity,
            FromYawPitchRoll(Atan2(-direction.X, -direction.Z), Asin(direction.Y / length), 0.0f));
    }
}
