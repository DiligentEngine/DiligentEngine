using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Navigation;
using static Diligent.Core.Math;

/// Player: a guest someone plays. On a guest's entity like any other (a navigation agent and an
/// Instance Member of a costume), so it looks like one. It moves where the stick points, relative
/// to where the camera looks, by driving its agent at that velocity (no path to wait for): the
/// crowd makes way round it and it round the crowd, as guests do for each other. A guest's stroll
/// by default; Sprint is faster (and marks you, Ball); Dance, held, dances; Tag tells the ball
/// (Ball decides who is in reach). It shoulders past guests, at half pace while it is pressed
/// against one (`crowd`), so it cannot plough through a group; standing guests step out of its way
/// (Guest). It wears its costume on a child, one of six looks (Ball picks), so the clip goes to
/// each look. Its `activity` is a guest's.
///
/// Over the network the host moves every hunter: a client's own hunter sends its stick, sprint,
/// dance and tags to the host (the "input" and "tag" RPCs), the host's Ball hands them to the
/// hunter ("Input"), and the transform and activity come back replicated. A spawned hunter (a
/// joining player's) finds the camera, the crowd and the Ball by name, and the client's own tells
/// the camera to follow it.
public sealed class Player : EntityBehavior
{
    /// The clips, in the Guests entity's instanced skinning order.
    private const int Idle = 0;

    private const int Walk = 1;

    private const int Dance = 3;

    /// The camera whose facing makes forward.
    private EntityHandle m_camera = EntityHandle.Invalid;

    /// The crowd: its children's children are the guests it pushes past.
    private EntityHandle m_crowd = EntityHandle.Invalid;

    /// Nearer than this to a guest (m) is pressing against it.
    private float m_pressDistance = 0.55f;

    /// Its pace while pressing against a guest (of the full).
    private float m_pressPace = 0.5f;

    /// Walking speed (m/s): a guest's, the Walk clip's.
    private float m_walkSpeed = 1.0f;

    /// Sprinting speed (m/s).
    private float m_sprintSpeed = 3.0f;

    /// What the player is doing (0 idle, 1 walk, 2 talk, 3 dance): the clip it plays. Replicated.
    private int m_activity;

    /// Sprinting now (a hunter sees it). Replicated.
    private bool m_sprinting;

    private float m_yaw;

    private bool m_moving;

    private float m_pressCheck;

    private bool m_pressed;

    /// A remote player's input (the host).
    private Float4 m_remote = new Float4(0.0f, 0.0f, 0.0f, 0.0f);

    private float m_remoteAge = 99.0f;

    /// The input last sent to the host (a client).
    private int m_sent = -1;

    /// The ring under this hunter shown (it is this peer's).
    private bool m_ringShown;

    private float m_sendIn;

    /// A client's: its agent stopped for the host's transforms.
    private bool m_handedOver;

    public Player()
    {
        Properties.Bind("camera", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_camera), value => m_camera = value.AsEntity());
        Properties.Bind("crowd", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_crowd), value => m_crowd = value.AsEntity());
        Properties.Bind("pressDistance", () => m_pressDistance, v => m_pressDistance = v);
        Properties.Bind("pressPace", () => m_pressPace, v => m_pressPace = v);
        Properties.Bind("walkSpeed", () => m_walkSpeed, v => m_walkSpeed = v);
        Properties.Bind("sprintSpeed", () => m_sprintSpeed, v => m_sprintSpeed = v);
        Properties.Bind("activity", () => m_activity, v => m_activity = v, replicated: true);
        Properties.Bind("sprinting", () => m_sprinting, v => m_sprinting = v, replicated: true);

        // The host: a remote player's stick (x, z), sprint and dance, from Ball.
        Messages.Subscribe("Input", value =>
        {
            m_remote = value.AsFloat4();
            m_remoteAge = 0.0f;
        });
    }

    private NetworkController? Net => FindService<NetworkController>();

    private bool IsClient => Net?.IsClient ?? false;

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        // A spawned hunter (a joining player's) names nothing in the scene: it finds what it needs.
        if (!m_camera.IsAssigned)
        {
            m_camera = scene.FindEntityByName("Camera");
        }

        if (!m_crowd.IsAssigned)
        {
            m_crowd = scene.FindEntityByName("Crowd");
        }

        EntityHandle ball = scene.FindEntityByName("Ball");
        if (ball.IsAssigned)
        {
            Send(ball, "Hunter", BehaviorValue.FromEntity(Entity)); // the seats find it, on every peer
        }

        if (Mine() && m_camera.IsAssigned)
        {
            Send(m_camera, "Follow", BehaviorValue.FromEntity(Entity));
        }
    }

    /// Whose: 0 the host, else the id the host gave a client.
    private int Owner()
    {
        NetworkComponentManager? nets = Scene?.GetSystem<NetworkComponentManager>();
        return ((nets != null) && nets.Has(Entity)) ? (int)nets.Get(Entity).Owner : 0;
    }

    /// Mine when this peer plays it.
    private bool Mine()
    {
        int me = Net?.LocalPlayer ?? -1;
        return Owner() == ((me < 0) ? 0 : me);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        NavAgentComponentManager? agents = scene?.GetSystem<NavAgentComponentManager>();
        if ((scene == null) || (agents == null) || !agents.Has(Entity))
        {
            return;
        }

        // The ring on the floor under your own guest (maps.py: hidden on every hunter), once whose
        // this hunter is is known (a joiner's hunter becomes its own as the host's state arrives).
        bool own = Mine();
        if (own != m_ringShown)
        {
            EntityHandle ring = scene.FindChildByName(Entity, "Ring");
            DecalComponentManager? decals = scene.GetSystem<DecalComponentManager>();
            if (ring.IsAssigned && (decals != null) && decals.Has(ring))
            {
                decals.Get(ring).Visible = own;
                m_ringShown = own;
            }
        }

        // What the player asks for: the stick as a direction on the floor, sprint, dance, a tag.
        float dx = 0.0f;
        float dz = 0.0f;
        bool sprint = false;
        bool dance = false;
        bool tag = false;
        RunInput? input = FindService<RunInput>();
        if (own && (input != null))
        {
            Float2 stick = input.Value2D("Move");
            float amount = Sqrt((stick.X * stick.X) + (stick.Y * stick.Y));
            if ((amount >= 0.1f) && m_camera.IsAssigned)
            {
                if (amount > 1.0f)
                {
                    stick = new Float2(stick.X / amount, stick.Y / amount);
                }

                // The camera's facing along the floor: forward, and right of it.
                Float3 look = RotateVector(scene.GetWorldRotation(m_camera),
                    new Float3(0.0f, 0.0f, -1.0f));
                float flat = Max(Sqrt((look.X * look.X) + (look.Z * look.Z)), 0.0001f);
                Float3 forward = new Float3(look.X / flat, 0.0f, look.Z / flat);
                Float3 right = new Float3(-forward.Z, 0.0f, forward.X);
                dx = (forward.X * stick.Y) + (right.X * stick.X);
                dz = (forward.Z * stick.Y) + (right.Z * stick.X);
            }

            sprint = input.IsDown("Sprint");
            dance = input.IsDown("Dance");
            tag = input.WasPressed("Tag");
        }
        else if (!IsClient)
        {
            m_remoteAge += deltaTime;
            if (m_remoteAge < 0.5f) // a quiet client stands still
            {
                dx = m_remote.X;
                dz = m_remote.Y;
                sprint = m_remote.Z > 0.5f;
                dance = m_remote.W > 0.5f;
            }
        }

        if (IsClient)
        {
            if (!m_handedOver)
            {
                agents.Get(Entity).Stop(); // walking since the scene loaded: the host's now
                m_handedOver = true;
            }

            // The host moves every hunter; a client sends its own player's asking, and plays what
            // the host replicates back.
            if (own)
            {
                SendInput(dx, dz, sprint, dance, deltaTime);
                if (tag)
                {
                    Net?.Rpc("tag");
                }
            }

            PlayClip(scene);
            return;
        }

        float pull = Sqrt((dx * dx) + (dz * dz));
        m_sprinting = false;
        if (pull >= 0.1f)
        {
            m_sprinting = sprint;
            float speed = m_sprinting ? m_sprintSpeed : m_walkSpeed;
            m_pressCheck -= deltaTime;
            if (m_pressCheck <= 0.0f)
            {
                m_pressCheck = 0.1f;
                m_pressed = Pressing(scene);
            }

            if (m_pressed)
            {
                speed *= m_pressPace;
            }

            float pace = Min(pull, 1.0f) * speed;
            agents.Get(Entity).Move(dx / pull * pace, dz / pull * pace);
            m_moving = true;
            Face(scene, dx, dz, deltaTime);
        }
        else
        {
            agents.Get(Entity).Move(0.0f, 0.0f);
            m_moving = false;
        }

        if (tag)
        {
            scene.GetSystem<BehaviorSystem>()?.Emit("Tag", BehaviorValue.FromInt(Owner())); // Ball finds the seat
        }

        m_activity = m_moving ? Walk : (dance ? Dance : Idle);
        PlayClip(scene);
    }

    /// A client: its player's asking, packed in one number (the stick to a hundredth, sprint and
    /// dance as bits), to the host when it changes and five times a second besides.
    private void SendInput(float dx, float dz, bool sprint, bool dance, float deltaTime)
    {
        int ix = (int)Clamp(((dx + 1.0f) * 100.0f) + 0.5f, 0.0f, 200.0f);
        int iz = (int)Clamp(((dz + 1.0f) * 100.0f) + 0.5f, 0.0f, 200.0f);
        int packed = ((((ix * 201) + iz) * 4) + (sprint ? 1 : 0)) + (dance ? 2 : 0);
        m_sendIn -= deltaTime;
        if ((packed != m_sent) || (m_sendIn <= 0.0f))
        {
            Net?.RpcNumber("input", packed);
            m_sent = packed;
            m_sendIn = 0.2f;
        }
    }

    /// The clip on each of its looks (only the one it wears is drawn), from its replicated activity.
    private void PlayClip(Scene scene)
    {
        InstanceMemberComponentManager? members = scene.GetSystem<InstanceMemberComponentManager>();
        if (members == null)
        {
            return;
        }

        for (EntityHandle child = scene.GetFirstChild(Entity); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            if (members.Has(child))
            {
                members.Get(child).Clip = (uint)m_activity;
            }
        }
    }

    /// Pressed against a guest: one of the crowd's within pressDistance.
    private bool Pressing(Scene scene)
    {
        if (!m_crowd.IsAssigned)
        {
            return false;
        }

        Float3 p = scene.GetWorldPosition(Entity);
        float near = m_pressDistance * m_pressDistance;
        for (EntityHandle group = scene.GetFirstChild(m_crowd); group.IsAssigned;
            group = scene.GetNextSibling(group))
        {
            for (EntityHandle guest = scene.GetFirstChild(group); guest.IsAssigned;
                guest = scene.GetNextSibling(guest))
            {
                Float3 q = scene.GetWorldPosition(guest);
                float dx = q.X - p.X;
                float dz = q.Z - p.Z;
                if (((dx * dx) + (dz * dz)) < near)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// Face where it goes (the model faces +Z), turning the short way round.
    private void Face(Scene scene, float dx, float dz, float deltaTime)
    {
        float want = Atan2(dx, dz);
        float delta = want - m_yaw;
        while (delta > 3.14159265f)
        {
            delta -= 6.2831853f;
        }

        while (delta < -3.14159265f)
        {
            delta += 6.2831853f;
        }

        m_yaw += delta * Min(10.0f * deltaTime, 1.0f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
    }
}
