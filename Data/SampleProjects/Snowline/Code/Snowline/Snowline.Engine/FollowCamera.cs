using Diligent.Core;
using Diligent.Behavior;
using Diligent.Scenes;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// FollowCamera: the chase camera. It springs toward a seat behind and above the target and aims
/// at it. "Behind" is the camera's own lag: as the rider goes on, the camera falls back, so the
/// ground direction from the rider back to the camera already points the right way.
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

    private float m_snapDistance = 40.0f;

    /// The follow works on an UNSHAKEN position; a crash's shake is added only to where the camera
    /// is drawn, dying away, so it never pulls the follow off course.
    private Float3 m_base;

    private float m_shake;

    /// A new run: seat behind the rider again on the next update.
    private bool m_reseat;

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
        Properties.Bind("snapDistance", () => m_snapDistance, v => m_snapDistance = v);

        // A new run puts the rider back at the top: the camera goes straight behind it again. Its
        // lag would otherwise seat it on the side it was last on (downhill, at the finish), facing
        // the rider. On the next update, once the board has turned the rider back down the course.
        Messages.Subscribe("RunRestart", _ => m_reseat = true);
        Messages.Subscribe("RiderCrashed", _ => m_shake = m_shakeTime);
    }

    public override void OnStart() => SeatBehind();

    /// Straight behind the rider's facing, not wherever the scene or the last run left the camera.
    private void SeatBehind()
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_target.IsAssigned)
        {
            return;
        }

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

        if (m_reseat)
        {
            m_reseat = false;
            SeatBehind();
            return;
        }

        // This frame's pose: physics has already written the rider's interpolated position, and a
        // world position read in an update is current.
        Float3 at = scene.GetWorldPosition(m_target);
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

        // A jump of the target (a respawn back at the top) snaps the seat rather than flying the
        // camera the length of the course behind it.
        if (LengthSquared(seat - camera) > (m_snapDistance * m_snapDistance))
        {
            camera = seat;
        }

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
