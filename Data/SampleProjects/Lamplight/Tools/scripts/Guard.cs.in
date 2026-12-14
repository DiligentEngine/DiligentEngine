using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Scenes;
using Navigation;
using static Diligent.Core.Math;

/// Guard: walks a round with a lantern, and sees and hears the thief. On the guard's entity, which
/// carries a navigation agent and the model (its graph: Speed, Searching); the lantern's spot
/// light is a child, and what it lights is what he sees.
///
/// - Patrol: the route's points (the children of `route`) in turn, round and round.
/// - Seeing: the thief inside the lantern's cone and range, nothing between his eye and the
///   thief's chest (a ray that ignores the guards' own group), fills `awareness` by how lit the
///   thief is (RenderExtract.LightAt, his own lantern included) and faster the nearer; unseen, it
///   drains.
/// - Within `touch` he notices the thief whatever the light (bumped into).
/// - A shut door in his way he opens (Knock; he has the keys).
/// - Suspicious at half: he stops and turns to look. Chase when full: he runs at the thief and
///   catches him within `catchDistance` (a Caught event: the thief to his checkpoint, the guards
///   to their rounds). Lose him, or hear a Noise within its reach: Search, go there and look
///   round, then back to the round.
public sealed class Guard : EntityBehavior
{
    private const int Patrol = 0;

    private const int Suspicious = 1;

    private const int Chase = 2;

    private const int Search = 3;

    /// The thief.
    private EntityHandle m_thief = EntityHandle.Invalid;

    /// The round: its children are the points walked in turn.
    private EntityHandle m_route = EntityHandle.Invalid;

    /// The lantern's spot light (a child): its cone and range are what he sees.
    private EntityHandle m_lantern = EntityHandle.Invalid;

    /// The meter over his head (a GUI billboard: a mark and a bar).
    private EntityHandle m_meter = EntityHandle.Invalid;

    /// Walking speed (m/s): the Walk clip's.
    private float m_walkSpeed = 1.2f;

    /// Running speed (m/s): the Run clip's.
    private float m_runSpeed = 4.0f;

    /// Eye height (m).
    private float m_eyeHeight = 1.6f;

    /// Seconds to see a fully lit thief at arm's length.
    private float m_noticeSeconds = 1.2f;

    /// The light (luminance) that counts as half lit.
    private float m_halfLight = 0.15f;

    /// How fast awareness drains, unseen (per second).
    private float m_forget = 0.4f;

    /// Catches the thief within this (m).
    private float m_catchDistance = 1.0f;

    /// How far away a noise of loudness 1 is heard (m).
    private float m_hearing = 14.0f;

    /// Seconds spent looking round at a searched place.
    private float m_searchSeconds = 4.0f;

    /// Within this (m) he feels the thief, cone or no cone: bumped into, he notices.
    private float m_touch = 1.2f;

    /// Seconds after a catch the guards leave the thief be (he is back at his checkpoint).
    private float m_grace = 3.0f;

    /// The guards' collision group: their own rays look past it.
    private int m_group = 2;

    private int m_state = Patrol;

    private float m_awareness;

    private EntityHandle m_point = EntityHandle.Invalid;

    private Float3 m_spot = new Float3(0.0f, 0.0f, 0.0f);

    private float m_timer;

    private float m_yaw;

    private EntityHandle m_figure = EntityHandle.Invalid;

    /// After a catch: not looking for the thief yet.
    private float m_calm;

    /// Until the next look for a door in his way.
    private float m_knockIn;

    public Guard()
    {
        Properties.Bind("thief", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_thief), value => m_thief = value.AsEntity());
        Properties.Bind("route", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_route), value => m_route = value.AsEntity());
        Properties.Bind("lantern", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_lantern), value => m_lantern = value.AsEntity());
        Properties.Bind("meter", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_meter), value => m_meter = value.AsEntity());
        Properties.Bind("walkSpeed", () => m_walkSpeed, v => m_walkSpeed = v);
        Properties.Bind("runSpeed", () => m_runSpeed, v => m_runSpeed = v);
        Properties.Bind("eyeHeight", () => m_eyeHeight, v => m_eyeHeight = v);
        Properties.Bind("noticeSeconds", () => m_noticeSeconds, v => m_noticeSeconds = v);
        Properties.Bind("halfLight", () => m_halfLight, v => m_halfLight = v);
        Properties.Bind("forget", () => m_forget, v => m_forget = v);
        Properties.Bind("catchDistance", () => m_catchDistance, v => m_catchDistance = v);
        Properties.Bind("hearing", () => m_hearing, v => m_hearing = v);
        Properties.Bind("searchSeconds", () => m_searchSeconds, v => m_searchSeconds = v);
        Properties.Bind("touch", () => m_touch, v => m_touch = v);
        Properties.Bind("grace", () => m_grace, v => m_grace = v);
        Properties.Bind("group", () => m_group, v => m_group = v);

        Messages.Subscribe("Noise", value => Noise(value.AsFloat4()));
        Messages.Subscribe("Caught", _ => StandDown());
    }

    private BehaviorSystem? Bus => Scene?.GetSystem<BehaviorSystem>();

    /// Every collision group but the guards' own.
    private uint Mask => 0xFFFFFFFFu & ~(1u << m_group);

    public override void OnStart() => GoPatrol();

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        NavAgentComponentManager? agents = scene?.GetSystem<NavAgentComponentManager>();
        if ((deltaTime <= 0.0f) || (scene == null) || (agents == null) || !agents.Has(Entity))
        {
            return;
        }

        See(scene, deltaTime);
        if (m_state == Patrol)
        {
            if (m_awareness >= 0.5f)
            {
                m_state = Suspicious;
                agents.Get(Entity).Stop();
            }
            else if (agents.Get(Entity).Finished)
            {
                Next();
            }
        }
        else if (m_state == Suspicious)
        {
            Face(scene, scene.GetWorldPosition(m_thief), deltaTime);
            if (m_awareness >= 1.0f)
            {
                m_state = Chase;
                Bus?.Emit("Spotted", BehaviorValue.FromInt(0)); // the game counts it (Lamplight)
            }
            else if (m_awareness < 0.25f)
            {
                GoSearch(m_spot);
            }
        }
        else if (m_state == Chase)
        {
            Float3 t = scene.GetWorldPosition(m_thief);
            agents.Get(Entity).NavigateAt(t, m_runSpeed, 0.5f);
            if (FlatDistance(scene.GetWorldPosition(Entity), t) <= m_catchDistance)
            {
                // Caught: once (stand down now; the event reaches everyone next frame).
                Bus?.Emit("Caught", BehaviorValue.FromFloat3(scene.GetWorldPosition(Entity)));
                StandDown();
            }
            else if (m_awareness < 0.5f)
            {
                GoSearch(m_spot); // lost him: where he was last seen
            }
        }
        else if (m_state == Search)
        {
            if (m_awareness >= 0.5f)
            {
                m_state = Suspicious;
                agents.Get(Entity).Stop();
            }
            else if (agents.Get(Entity).Finished)
            {
                m_timer -= deltaTime;
                if (m_timer <= 0.0f)
                {
                    GoPatrol();
                }
            }
        }

        Animate(scene, agents, deltaTime);
        Show(scene);
        Knock(scene, deltaTime);
    }

    /// A shut door in his way (a guard has the keys): what is just ahead of him at the waist, told
    /// to open (Door answers on its hinge, the collider's parent). The navigation runs through
    /// doorways whether their doors are open or not, so without this he would walk into one and
    /// stop.
    private void Knock(Scene scene, float deltaTime)
    {
        m_knockIn -= deltaTime;
        if (m_knockIn > 0.0f)
        {
            return;
        }

        m_knockIn = 0.25f;
        PhysicsSceneSystem? physics = scene.GetSystem<PhysicsSceneSystem>();
        if (physics == null)
        {
            return;
        }

        Float3 p = scene.GetWorldPosition(Entity);
        Float3 ahead = new Float3(Sin(m_yaw), 0.0f, Cos(m_yaw)); // the model faces +Z
        PhysicsHit hit = physics.RayCast(new Float3(p.X, p.Y + 1.0f, p.Z), ahead, 1.2f, Mask);
        if (!hit.Hit || !hit.Entity.IsAssigned)
        {
            return;
        }

        EntityHandle hinge = scene.GetParent(hit.Entity);
        if (hinge.IsAssigned)
        {
            Send(hinge, "Knock", BehaviorValue.FromFloat3(p));
        }
    }

    /// The meter over his head: hidden while he has seen nothing, then the bar fills with his
    /// awareness under a "?", and a "!" once he is after the thief.
    private void Show(Scene scene)
    {
        GuiBillboardComponentManager? boards = scene.GetSystem<GuiBillboardComponentManager>();
        if (!m_meter.IsAssigned || (boards == null) || !boards.Has(m_meter))
        {
            return;
        }

        ref GuiBillboardComponent board = ref boards.Get(m_meter);
        bool shown = (m_awareness > 0.02f) || (m_state == Chase);
        board.Visible = shown;
        Node? panel = board.Root;
        if (!shown || (panel == null))
        {
            return; // hidden, or not built yet
        }

        if (panel.FindElement("meter") is ProgressBar bar)
        {
            bar.Value = (m_state == Chase) ? 1.0f : m_awareness;
        }

        if (panel.FindElement("mark") is Label mark)
        {
            mark.Text = (m_state == Chase) ? "!" : "?";
        }
    }

    /// A noise: heard within its reach, it is searched (unless he is already after the thief).
    private void Noise(Float4 n)
    {
        Scene? scene = Scene;
        if ((m_state == Chase) || (m_state == Suspicious) || (scene == null))
        {
            return;
        }

        Float3 at = new Float3(n.X, n.Y, n.Z);
        if (FlatDistance(scene.GetWorldPosition(Entity), at) <= (m_hearing * n.W))
        {
            GoSearch(at);
        }
    }

    /// The thief caught (by any guard): back to the round, forgetting him for a while.
    private void StandDown()
    {
        m_awareness = 0.0f;
        m_calm = m_grace;
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).Stop();
        }

        GoPatrol();
    }

    /// How much of the thief this guard sees this frame, into awareness.
    private void See(Scene scene, float deltaTime)
    {
        float rate = -m_forget;
        if (m_calm > 0.0f)
        {
            m_calm -= deltaTime;
            m_awareness = 0.0f;
            return;
        }

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        PhysicsSceneSystem? physics = scene.GetSystem<PhysicsSceneSystem>();
        if (m_thief.IsAssigned && m_lantern.IsAssigned && (lights != null) && (physics != null)
            && lights.Has(m_lantern))
        {
            Float3 eye = scene.GetWorldPosition(Entity);
            eye = new Float3(eye.X, eye.Y + m_eyeHeight, eye.Z);
            Float3 t = scene.GetWorldPosition(m_thief);
            Float3 chest = new Float3(t.X, t.Y + 0.4f, t.Z);
            Float3 to = new Float3(chest.X - eye.X, chest.Y - eye.Y, chest.Z - eye.Z);
            float dist = Sqrt((to.X * to.X) + (to.Y * to.Y) + (to.Z * to.Z));
            LightComponent cone = lights.Get(m_lantern);
            Float3 ahead = RotateVector(scene.GetWorldRotation(m_lantern),
                new Float3(0.0f, 0.0f, -1.0f));
            float cosAngle = (dist > 0.001f)
                ? ((to.X * ahead.X) + (to.Y * ahead.Y) + (to.Z * ahead.Z)) / dist : 1.0f;
            if ((dist < cone.Range) && (cosAngle >= Cos(cone.OuterAngle)))
            {
                PhysicsHit hit = physics.RayCast(eye,
                    new Float3(to.X / dist, to.Y / dist, to.Z / dist), dist, Mask);

                // The thief has a body: the ray reaching him first is a clear view of him.
                if (!hit.Hit || (hit.Entity == m_thief))
                {
                    Float3 light = RenderExtract.LightAt(scene, chest, Mask);
                    float lum = (0.2126f * light.X) + (0.7152f * light.Y) + (0.0722f * light.Z);
                    float lit = lum / (lum + m_halfLight);
                    float near = 1.0f - (dist / cone.Range);
                    rate = lit * (0.4f + (0.6f * near)) / m_noticeSeconds;
                    m_spot = t;
                }
            }
        }

        if (m_thief.IsAssigned
            && (FlatDistance(scene.GetWorldPosition(Entity), scene.GetWorldPosition(m_thief))
                <= m_touch))
        {
            rate = 2.0f; // too close to miss
            m_spot = scene.GetWorldPosition(m_thief);
        }

        m_awareness = Clamp(m_awareness + (rate * deltaTime), 0.0f, 1.0f);
    }

    private void GoPatrol()
    {
        m_state = Patrol;
        Scene? scene = Scene;
        if (!m_point.IsAssigned && (scene != null))
        {
            m_point = m_route.IsAssigned ? scene.GetFirstChild(m_route) : EntityHandle.Invalid;
        }

        Go(m_point, m_walkSpeed);
    }

    private void Next()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        if (m_point.IsAssigned)
        {
            m_point = scene.GetNextSibling(m_point);
        }

        if (!m_point.IsAssigned && m_route.IsAssigned)
        {
            m_point = scene.GetFirstChild(m_route);
        }

        Go(m_point, m_walkSpeed);
    }

    private void Go(EntityHandle point, float speed)
    {
        Scene? scene = Scene;
        NavAgentComponentManager? agents = scene?.GetSystem<NavAgentComponentManager>();
        if (!point.IsAssigned || (scene == null) || (agents == null) || !agents.Has(Entity))
        {
            return;
        }

        agents.Get(Entity).NavigateAt(scene.GetWorldPosition(point), speed, 0.3f);
    }

    private void GoSearch(Float3 at)
    {
        m_state = Search;
        m_timer = m_searchSeconds;
        NavAgentComponentManager? agents = Scene?.GetSystem<NavAgentComponentManager>();
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).NavigateAt(at, m_walkSpeed, 0.6f);
        }
    }

    /// The body faces where it goes, or (suspicious) the thief; the graph follows the speed.
    private void Animate(Scene scene, NavAgentComponentManager agents, float deltaTime)
    {
        Float3 p = scene.GetWorldPosition(Entity);

        // The crowd's own velocity for him, not his positions differenced: behaviours update
        // before the crowd, so a position here is last frame's, and dividing its change by this
        // frame's time swings the speed (and the graph's blend) with every uneven frame.
        Float3 v = agents.Get(Entity).DesiredVelocity;
        float speed = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if ((speed > 0.2f) && (m_state != Suspicious))
        {
            Face(scene, new Float3(p.X + v.X, p.Y, p.Z + v.Z), deltaTime);
        }

        EntityHandle figure = Figure(scene);
        AnimationGraphComponentManager? graphs = scene.GetSystem<AnimationGraphComponentManager>();
        if (figure.IsAssigned && (graphs != null))
        {
            graphs.SetFloat(figure, "Speed", speed);
            graphs.SetBool(figure, "Searching",
                ((m_state == Search) && (speed < 0.2f)) || (m_state == Suspicious));
        }
    }

    private void Face(Scene scene, Float3 at, float deltaTime)
    {
        Float3 p = scene.GetWorldPosition(Entity);
        float want = Atan2(at.X - p.X, at.Z - p.Z); // the model faces +Z
        float delta = want - m_yaw;
        while (delta > 3.14159265f)
        {
            delta -= 6.2831853f;
        }

        while (delta < -3.14159265f)
        {
            delta += 6.2831853f;
        }

        m_yaw += delta * Min(8.0f * deltaTime, 1.0f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
    }

    private static float FlatDistance(Float3 a, Float3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return Sqrt((dx * dx) + (dz * dz));
    }

    /// The model's skinned mesh, which carries the graph: Guard (the instance) / GuardRig / Guard.
    private EntityHandle Figure(Scene scene)
    {
        if (!m_figure.IsAssigned)
        {
            EntityHandle model = scene.FindChildByName(Entity, "Guard");
            EntityHandle rig = model.IsAssigned ? scene.FindChildByName(model, "GuardRig")
                : EntityHandle.Invalid;
            m_figure = rig.IsAssigned ? scene.FindChildByName(rig, "Guard") : EntityHandle.Invalid;
        }

        return m_figure;
    }
}
