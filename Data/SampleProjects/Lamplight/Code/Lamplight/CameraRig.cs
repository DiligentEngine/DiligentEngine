using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Input;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// CameraRig: the camera above and behind the thief, turned a quarter at a time (TurnLeft and
/// TurnRight), swinging round to the new quarter rather than cutting to it, and following the
/// thief with a little lag so a step does not jolt the view.
public sealed class CameraRig : EntityBehavior
{
    private const float Pi = 3.14159265f;

    /// The thief to follow.
    private EntityHandle m_target = EntityHandle.Invalid;

    /// Distance back from the thief, along the floor (m).
    private float m_distance = 6.5f;

    /// Height above the thief (m).
    private float m_height = 7.0f;

    /// Aim this far above the thief's feet (m).
    private float m_lookHeight = 0.8f;

    /// How quickly it catches up with the thief.
    private float m_follow = 6.0f;

    /// How quickly it swings to a new quarter.
    private float m_swing = 7.0f;

    /// 0 = looking north (-Z), then quarters clockwise.
    private int m_quarter;

    /// The swing's current angle (radians).
    private float m_yaw;

    private Float3 m_focus = new Float3(0.0f, 0.0f, 0.0f);

    public CameraRig()
    {
        Properties.Bind("target", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_target), value => m_target = value.AsEntity());
        Properties.Bind("distance", () => m_distance, v => m_distance = v);
        Properties.Bind("height", () => m_height, v => m_height = v);
        Properties.Bind("lookHeight", () => m_lookHeight, v => m_lookHeight = v);
        Properties.Bind("follow", () => m_follow, v => m_follow = v);
        Properties.Bind("swing", () => m_swing, v => m_swing = v);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        if (m_target.IsAssigned)
        {
            m_focus = scene.GetWorldPosition(m_target);
        }

        Place(scene);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        RunInput? input = FindService<RunInput>();
        if (input != null)
        {
            if (input.WasPressed("TurnLeft"))
            {
                m_quarter = (m_quarter + 3) % 4;
            }

            if (input.WasPressed("TurnRight"))
            {
                m_quarter = (m_quarter + 1) % 4;
            }
        }

        float want = m_quarter * Pi * 0.5f;
        float delta = want - m_yaw;
        while (delta > Pi)
        {
            delta -= 2.0f * Pi;
        }

        while (delta < -Pi)
        {
            delta += 2.0f * Pi;
        }

        m_yaw += delta * Clamp(m_swing * deltaTime, 0.0f, 1.0f);
        if (m_target.IsAssigned)
        {
            Float3 at = scene.GetWorldPosition(m_target);
            float k = Clamp(m_follow * deltaTime, 0.0f, 1.0f);
            m_focus = new Float3(m_focus.X + ((at.X - m_focus.X) * k),
                m_focus.Y + ((at.Y - m_focus.Y) * k), m_focus.Z + ((at.Z - m_focus.Z) * k));
        }

        Place(scene);
    }

    /// Behind the focus for the current angle: yaw 0 sits south of it (+Z) looking north.
    /// Engine forward is -Z: yaw = atan2(-dir.x, -dir.z); a positive pitch looks up.
    private void Place(Scene scene)
    {
        Float3 seat = new Float3(m_focus.X - (Sin(m_yaw) * m_distance), m_focus.Y + m_height,
            m_focus.Z + (Cos(m_yaw) * m_distance));
        scene.SetLocalPosition(Entity, seat);
        Float3 dir = new Float3(m_focus.X - seat.X, m_focus.Y + m_lookHeight - seat.Y,
            m_focus.Z - seat.Z);
        float len = Length(dir);
        if (len < 0.0001f)
        {
            return;
        }

        scene.SetLocalRotation(Entity,
            FromYawPitchRoll(Atan2(-dir.X, -dir.Z), Asin(dir.Y / len), 0.0f));
    }
}
