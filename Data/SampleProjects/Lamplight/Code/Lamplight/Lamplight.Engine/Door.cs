using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.GUI;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Door: a door on its hinge (this entity, at the hinge edge; the leaf and its kinematic collider
/// are children, so they swing with it). Locked, it is picked by holding Interact at it: the
/// thief's hand goes to the lock (two-bone IK on the thief, TwoBoneIkComponent), a bar fills on
/// the HUD, and letting go starts the pick over. Unlocked, Interact opens it away from the thief
/// and closes it again. A guard who comes to it (Knock) opens it, locked or not: guards have the
/// keys.
public sealed class Door : EntityBehavior
{
    private const float Pi = 3.14159265f;

    /// The thief (it carries the hand's two-bone IK).
    private EntityHandle m_thief = EntityHandle.Invalid;

    /// Locked at the start.
    private bool m_locked = true;

    /// Seconds of holding Interact to pick the lock.
    private float m_pickSeconds = 3.0f;

    /// How near the lock the thief must stand (m): within an arm's reach.
    private float m_reach = 0.8f;

    /// The door's yaw when shut (degrees; the leaf runs along +X from the hinge).
    private float m_shutYaw;

    /// The lock's distance along the leaf from the hinge (m).
    private float m_lockAlong = 0.94f;

    /// The lock's height (m).
    private float m_lockHeight = 1.0f;

    /// How far it swings open (degrees).
    private float m_openAngle = 100.0f;

    /// How fast it swings (degrees a second).
    private float m_swingSpeed = 160.0f;

    private float m_angle;

    private float m_target;

    private float m_pick;

    private bool m_picking;

    private bool m_prompting;

    public Door()
    {
        Properties.Bind("thief", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_thief), value => m_thief = value.AsEntity());
        Properties.Bind("locked", () => m_locked, v => m_locked = v);
        Properties.Bind("pickSeconds", () => m_pickSeconds, v => m_pickSeconds = v);
        Properties.Bind("reach", () => m_reach, v => m_reach = v);
        Properties.Bind("shutYaw", () => m_shutYaw, v => m_shutYaw = v);
        Properties.Bind("lockAlong", () => m_lockAlong, v => m_lockAlong = v);
        Properties.Bind("lockHeight", () => m_lockHeight, v => m_lockHeight = v);
        Properties.Bind("openAngle", () => m_openAngle, v => m_openAngle = v);
        Properties.Bind("swingSpeed", () => m_swingSpeed, v => m_swingSpeed = v);

        Messages.Subscribe("Knock", value => Knock(value.AsFloat3()));
    }

    public override void OnStart() => Turn(m_shutYaw);

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        RunInput? input = FindService<RunInput>();
        if (!m_thief.IsAssigned || (scene == null) || (input == null))
        {
            return;
        }

        float yaw = m_shutYaw * Pi / 180.0f;
        Float3 hinge = scene.GetWorldPosition(Entity);
        Float3 along = new Float3(Cos(yaw), 0.0f, -Sin(yaw)); // the shut leaf, hinge to lock
        Float3 normal = new Float3(Sin(yaw), 0.0f, Cos(yaw)); // its face
        Float3 t = scene.GetWorldPosition(m_thief);
        float side = ((((t.X - hinge.X) * normal.X) + ((t.Z - hinge.Z) * normal.Z)) >= 0.0f)
            ? 1.0f : -1.0f;

        // The lock on the thief's face of the shut leaf.
        Float3 lockAt = new Float3(hinge.X + (along.X * m_lockAlong) + (normal.X * side * 0.05f),
            hinge.Y + m_lockHeight,
            hinge.Z + (along.Z * m_lockAlong) + (normal.Z * side * 0.05f));
        float dx = lockAt.X - t.X;
        float dz = lockAt.Z - t.Z;
        bool near = (((dx * dx) + (dz * dz)) <= (m_reach * m_reach)) && (m_angle == 0.0f);

        bool picking = m_locked && near && input.IsDown("Interact");
        if (picking)
        {
            m_pick += deltaTime;
            IkScene.SetTarget(scene, m_thief, lockAt);
            scene.GetSystem<BehaviorSystem>()?.Emit("Picking", BehaviorValue.FromFloat3(lockAt));
            if (m_pick >= m_pickSeconds)
            {
                m_locked = false;
                picking = false;
            }
        }
        else
        {
            m_pick = 0.0f; // let go: the pick starts over
        }

        if (picking != m_picking)
        {
            m_picking = picking;
            TwoBoneIkComponentManager? iks = scene.GetSystem<TwoBoneIkComponentManager>();
            if ((iks != null) && iks.Has(m_thief))
            {
                iks.Get(m_thief).Weight = picking ? 1.0f : 0.0f;
            }
        }

        if (!m_locked && input.WasPressed("Interact") && (near || (m_target != 0.0f)))
        {
            // Open away from the thief (turned by a, the leaf points along (cos a, 0, -sin a), so
            // away from the thief's side is a = side x the angle); shut again from either side.
            m_target = (m_target != 0.0f) ? 0.0f : (side * m_openAngle);
        }

        float step = m_swingSpeed * deltaTime;
        float delta = m_target - m_angle;
        m_angle = (Abs(delta) <= step) ? m_target : (m_angle + ((delta > 0.0f) ? step : -step));
        Turn(m_shutYaw + m_angle);
        Prompt(input, near || (!m_locked && (m_target != 0.0f)
            && (((dx * dx) + (dz * dz)) <= (4.0f * m_reach * m_reach))));
    }

    /// A guard at the door (Guard knocks): he has the keys, so a shut door opens away from him,
    /// locked or not, and stays open behind him.
    private void Knock(Float3 at)
    {
        Scene? scene = Scene;
        if ((m_target != 0.0f) || (m_angle != 0.0f) || (scene == null))
        {
            return;
        }

        float yaw = m_shutYaw * Pi / 180.0f;
        Float3 hinge = scene.GetWorldPosition(Entity);
        float side = ((((at.X - hinge.X) * Sin(yaw)) + ((at.Z - hinge.Z) * Cos(yaw))) >= 0.0f)
            ? 1.0f : -1.0f;
        m_locked = false;
        m_target = side * m_openAngle;
    }

    /// The hinge turned to `degrees` about up (the hinge is a root, so its own turn is its turn in
    /// the world).
    private void Turn(float degrees) =>
        Scene?.SetLocalRotation(Entity, FromYawPitchRoll(degrees * Pi / 180.0f, 0.0f, 0.0f));

    /// The HUD's prompt and the pick's progress while in reach; cleared on leaving, only by the
    /// door that set it.
    private void Prompt(RunInput input, bool show)
    {
        RunGui? gui = FindService<RunGui>();
        if (show)
        {
            Node? panel = gui?.Find("hud-prompt-panel");
            if (panel == null)
            {
                return; // the HUD is not up
            }

            // The control Interact takes on the device in hand ("F", "Pad South"), not the
            // action's name.
            string use = input.Describe("Interact");
            if (gui?.Find("hud-prompt") is Label prompt)
            {
                prompt.Text = m_locked
                    ? (m_picking ? "Picking the lock..." : ("Hold " + use + ": pick the lock"))
                    : ((m_target != 0.0f) ? (use + ": close the door") : (use + ": open the door"));
            }

            panel.Visible = true;
            if (gui?.Find("hud-pick") is ProgressBar bar)
            {
                bar.Visible = m_picking;
                bar.Value = m_pick / m_pickSeconds;
            }

            m_prompting = true;
        }
        else if (m_prompting)
        {
            if (gui?.Find("hud-prompt-panel") is Node panel)
            {
                panel.Visible = false;
            }

            m_prompting = false;
        }
    }
}
