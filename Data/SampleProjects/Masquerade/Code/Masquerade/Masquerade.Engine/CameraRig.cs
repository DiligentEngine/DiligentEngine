using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Input;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// CameraRig: the camera above and behind the player, turned a quarter at a time (TurnLeft and
/// TurnRight), swinging round to the new quarter rather than cutting to it, and following the
/// player with a little lag so a step does not jolt the view (Lamplight's, which follows its
/// thief). Behind the title it sweeps slowly to and fro before the ball's dais instead (each map's
/// dais stands against a wall, so a full circle would leave the hall), on the time the game hands
/// it: the scene holds still at time scale 0 there.
public sealed class CameraRig : EntityBehavior
{
    private const float Pi = 3.14159265f;

    /// The player to follow.
    private EntityHandle m_target = EntityHandle.Invalid;

    /// Distance back from the player, along the floor (m).
    private float m_distance = 6.5f;

    /// Height above the player (m).
    private float m_height = 7.0f;

    /// Aim this far above the player's feet (m).
    private float m_lookHeight = 0.8f;

    /// How quickly it catches up with the player.
    private float m_follow = 6.0f;

    /// How quickly it swings to a new quarter.
    private float m_swing = 7.0f;

    /// Behind the title: distance from the dais (m).
    private float m_titleDistance = 12.0f;

    /// Behind the title: height above the floor (m).
    private float m_titleHeight = 7.5f;

    /// Behind the title: aim this far above the dais, so it sits below the menu (m).
    private float m_titleLook = 4.0f;

    /// Behind the title: how far it sweeps each side of the dais's front (radians).
    private float m_titleSweep = 0.7f;

    /// Behind the title: how fast it sweeps (radians of its cycle a second).
    private float m_titleTurn = 0.12f;

    /// 0 = looking north (-Z), then quarters clockwise.
    private int m_quarter;

    /// The swing's current angle (radians).
    private float m_yaw;

    private Float3 m_focus = new Float3(0.0f, 0.0f, 0.0f);

    /// Sweeping before the dais behind the title.
    private bool m_title;

    /// Where in its sweep it is (radians of the cycle).
    private float m_phase;

    public CameraRig()
    {
        Properties.Bind("target", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_target), value => m_target = value.AsEntity());
        Properties.Bind("distance", () => m_distance, v => m_distance = v);
        Properties.Bind("height", () => m_height, v => m_height = v);
        Properties.Bind("lookHeight", () => m_lookHeight, v => m_lookHeight = v);
        Properties.Bind("follow", () => m_follow, v => m_follow = v);
        Properties.Bind("swing", () => m_swing, v => m_swing = v);
        Properties.Bind("titleDistance", () => m_titleDistance, v => m_titleDistance = v);
        Properties.Bind("titleHeight", () => m_titleHeight, v => m_titleHeight = v);
        Properties.Bind("titleLook", () => m_titleLook, v => m_titleLook = v);
        Properties.Bind("titleSweep", () => m_titleSweep, v => m_titleSweep = v);
        Properties.Bind("titleTurn", () => m_titleTurn, v => m_titleTurn = v);

        Messages.Subscribe("Follow", value => Follow(value.AsEntity()));
        Messages.Subscribe("TitleView", value => TitleView(value.AsFloat()));
    }

    /// Follow another entity from now on (a client's own hunter, which appears after the scene).
    private void Follow(EntityHandle who)
    {
        m_target = who;
        Scene? scene = Scene;
        if (m_target.IsAssigned && (scene != null))
        {
            m_focus = scene.GetWorldPosition(m_target);
        }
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

    /// The title's frame (Masquerade): its real time while the title is up, below zero once a
    /// round begins, when the rig is back behind the player at once.
    private void TitleView(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        if (deltaTime < 0.0f)
        {
            m_title = false;
            if (m_target.IsAssigned)
            {
                m_focus = scene.GetWorldPosition(m_target);
            }

            m_yaw = m_quarter * Pi * 0.5f;
            Place(scene);
            return;
        }

        EntityHandle dais = scene.FindEntityByName("Dais");
        if (!dais.IsAssigned)
        {
            return;
        }

        m_title = true;
        m_phase += m_titleTurn * deltaTime;
        float angle = m_titleSweep * Sin(m_phase); // 0 is straight out from the wall (+Z)
        Float3 at = scene.GetWorldPosition(dais);
        Look(scene,
            new Float3(at.X - (Sin(angle) * m_titleDistance), m_titleHeight,
                at.Z + (Cos(angle) * m_titleDistance)),
            new Float3(at.X, at.Y + m_titleLook, at.Z));
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (m_title || (scene == null))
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
        Look(scene, seat, new Float3(m_focus.X, m_focus.Y + m_lookHeight, m_focus.Z));
    }

    /// Sit at `seat` looking at `at`.
    private void Look(Scene scene, Float3 seat, Float3 at)
    {
        scene.SetLocalPosition(Entity, seat);
        Float3 dir = new Float3(at.X - seat.X, at.Y - seat.Y, at.Z - seat.Z);
        float len = Length(dir);
        if (len < 0.0001f)
        {
            return;
        }

        scene.SetLocalRotation(Entity,
            FromYawPitchRoll(Atan2(-dir.X, -dir.Z), Asin(dir.Y / len), 0.0f));
    }
}
