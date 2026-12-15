using System.Collections.Generic;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Scenes;
using Navigation;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// Guest: one guest of the ball. On a guest's entity, which carries a navigation agent and an
/// Instance Member of its costume's instanced mesh (the Guests entity's: one draw for everyone in
/// that costume); what the guest is doing is its `activity`, which is also the clip it plays.
///
/// The orchestra's cue (the "Cue" event, from Orchestra) says what the ball does:
/// - Stroll (0): wander from place to place (the children of `spots`), stopping a while at each to
///   stand or to talk; mostly somewhere near, now and then across the ball.
/// - Gather (1): go to the nearest place and talk there until the cue changes.
/// - Dance (2): dance, there and then, wherever the guest is (the music calls everyone).
///
/// A bot hunter is a guest too (Ball hunts for it): it wears its costume on a child, one of six
/// looks, so the clip goes to whichever it wears, and Ball sends it "Approach" (walk to someone, a
/// little brisk) and "Resume" (back to the ball). A guest standing in a player's way steps aside,
/// as people at a ball do, then back to its group (walking guests already steer round).
/// `activity` is replicated: the host decides it, and every peer's guest plays it.
public sealed class Guest : EntityBehavior
{
    /// The clips, in the Guests entity's instanced skinning order.
    private const int Idle = 0;

    private const int Walk = 1;

    private const int Talk = 2;

    private const int Dance = 3;

    private const int StrollCue = 0;

    private const int GatherCue = 1;

    private const int DanceCue = 2;

    private static Random s_random = Random.FromSystemEntropy();

    /// The places guests wander to: its children.
    private EntityHandle m_spotsRoot = EntityHandle.Invalid;

    /// The players guests make way for: its children.
    private EntityHandle m_players = EntityHandle.Invalid;

    /// How near a player coming at a standing guest makes it step aside (m).
    private float m_makeWayRange = 1.3f;

    /// Walking speed (m/s): the Walk clip's.
    private float m_walkSpeed = 1.0f;

    /// How far from a place a guest stands (m), so groups spread round it.
    private float m_spread = 2.0f;

    /// Shortest stop at a place (s).
    private float m_stayMin = 8.0f;

    /// Longest stop at a place (s).
    private float m_stayMax = 24.0f;

    /// How often the next place is a near one (0 to 1).
    private float m_nearChance = 0.85f;

    /// What the guest is doing (0 idle, 1 walk, 2 talk, 3 dance): the clip it plays. Replicated.
    private int m_activity;

    private int m_cue = StrollCue;

    private bool m_going;

    private float m_stay;

    /// What to do on arriving.
    private int m_settle = Idle;

    private float m_yaw;

    /// The middle of where it is going: a group faces it.
    private Float3 m_place = new Float3(0.0f, 0.0f, 0.0f);

    private bool m_hasPlace;

    /// The spot by the place it is walking to.
    private Float3 m_target = new Float3(0.0f, 0.0f, 0.0f);

    /// Where it was at the last progress check.
    private Float3 m_last = new Float3(0.0f, 0.0f, 0.0f);

    /// Until the next progress check.
    private float m_check;

    /// Seconds on the way.
    private float m_walked;

    private readonly List<EntityHandle> m_spots = [];

    /// A bot walking to someone it means to tag.
    private bool m_approaching;

    /// A client's guest, its agent stopped for the host's transforms.
    private bool m_handedOver;

    /// Stepping out of a player's way.
    private bool m_aside;

    private float m_asideFor;

    /// What it was doing, to go back to.
    private int m_asideActivity;

    /// Until the next look for a player coming.
    private float m_wayCheck;

    public Guest()
    {
        Properties.Bind("spots", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_spotsRoot), value => m_spotsRoot = value.AsEntity());
        Properties.Bind("players", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_players), value => m_players = value.AsEntity());
        Properties.Bind("makeWayRange", () => m_makeWayRange, v => m_makeWayRange = v);
        Properties.Bind("walkSpeed", () => m_walkSpeed, v => m_walkSpeed = v);
        Properties.Bind("spread", () => m_spread, v => m_spread = v);
        Properties.Bind("stayMin", () => m_stayMin, v => m_stayMin = v);
        Properties.Bind("stayMax", () => m_stayMax, v => m_stayMax = v);
        Properties.Bind("nearChance", () => m_nearChance, v => m_nearChance = v);
        Properties.Bind("activity", () => m_activity, v => m_activity = v, replicated: true);

        Messages.Subscribe("Cue", value => Cue((int)value.AsInt()));
        Messages.Subscribe("Approach", value => Approach(value.AsFloat3()));
        Messages.Subscribe("Resume", _ => Resume());
    }

    /// The host decides; a client's guest plays what it is told (offline is the host).
    private bool Authority => !(FindService<NetworkController>()?.IsClient ?? false);

    private NavAgentComponentManager? Agents => Scene?.GetSystem<NavAgentComponentManager>();

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        if (m_spotsRoot.IsAssigned)
        {
            for (EntityHandle child = scene.GetFirstChild(m_spotsRoot); child.IsAssigned;
                child = scene.GetNextSibling(child))
            {
                m_spots.Add(child);
            }
        }

        m_yaw = s_random.NextFloat(-3.14159f, 3.14159f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));

        // Start mid-evening: some walking, some standing, some talking.
        m_stay = s_random.NextFloat(0.0f, m_stayMax);
        m_activity = s_random.NextBool() ? Talk : Idle;
        m_wayCheck = s_random.NextFloat(0.0f, 0.25f); // not every guest looks on the same frame
    }

    private void Cue(int cue)
    {
        if (cue == m_cue)
        {
            return;
        }

        m_cue = cue;
        if (!Authority || m_approaching)
        {
            return;
        }

        // Not all at once: a guest finishes a sentence before following the music.
        m_stay = s_random.NextFloat(0.0f, 2.5f);
        if (m_going)
        {
            Stop();
            m_going = false;
            m_activity = Idle;
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        NavAgentComponentManager? agents = Agents;
        if ((scene == null) || (agents == null) || !agents.Has(Entity))
        {
            return;
        }

        if (Authority && (deltaTime > 0.0f))
        {
            Decide(scene, agents, deltaTime);
        }
        else if (!m_handedOver)
        {
            // Joined: the host moves this guest now, so its own agent (walking since the scene
            // loaded) stops, or it would fight the replicated transform.
            agents.Get(Entity).Stop();
            m_handedOver = true;
        }

        PlayClip(scene, (uint)m_activity);
        Turn(scene, agents, deltaTime);
    }

    /// A bot's order (Ball): walk, a little brisk, to the point (where the one it suspects is now;
    /// sent again as they move).
    private void Approach(Float3 at)
    {
        m_approaching = true;
        m_going = false;
        NavAgentComponentManager? agents = Agents;
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).NavigateAt(at, m_walkSpeed * 1.3f, 0.3f);
        }

        m_activity = Walk;
    }

    /// A bot's order (Ball): back to the ball, soon.
    private void Resume()
    {
        m_approaching = false;
        Stop();
        m_activity = Idle;
        m_stay = s_random.NextFloat(1.0f, 4.0f);
    }

    private void Stop()
    {
        NavAgentComponentManager? agents = Agents;
        if ((agents != null) && agents.Has(Entity))
        {
            agents.Get(Entity).Stop();
        }
    }

    /// The clip on the guest's own Instance Member, or (a hunter) on each of its looks: only the
    /// one it wears is drawn.
    private void PlayClip(Scene scene, uint clip)
    {
        InstanceMemberComponentManager? members = scene.GetSystem<InstanceMemberComponentManager>();
        if (members == null)
        {
            return;
        }

        if (members.Has(Entity))
        {
            members.Get(Entity).Clip = clip;
            return;
        }

        for (EntityHandle child = scene.GetFirstChild(Entity); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            if (members.Has(child))
            {
                members.Get(child).Clip = clip;
            }
        }
    }

    private void Decide(Scene scene, NavAgentComponentManager agents, float deltaTime)
    {
        if (MakeWay(scene, agents, deltaTime))
        {
            return;
        }

        if (m_approaching)
        {
            if (agents.Get(Entity).Finished)
            {
                m_activity = Idle; // there; Ball decides what comes next
            }

            return;
        }

        if (m_going)
        {
            if (Arrived(scene, agents, deltaTime))
            {
                agents.Get(Entity).Stop();
                m_going = false;
                m_activity = m_settle;
                m_stay = (m_cue == StrollCue) ? s_random.NextFloat(m_stayMin, m_stayMax) : 1.0e9f;
            }

            return;
        }

        m_stay -= deltaTime;
        if (m_stay > 0.0f)
        {
            return;
        }

        if (m_cue == DanceCue)
        {
            m_activity = Dance; // until the music changes
            m_stay = 1.0e9f;
            return;
        }

        // Off to the next place, and what to do there, by the cue.
        if (m_spots.Count == 0)
        {
            m_stay = m_stayMax;
            return;
        }

        EntityHandle place = (m_cue == GatherCue) ? Nearest(scene) : Pick(scene);
        float a = s_random.NextFloat(-3.14159f, 3.14159f);
        float r = m_spread * Sqrt(s_random.NextFloat(0.1f, 1.0f));
        m_place = scene.GetWorldPosition(place);
        m_hasPlace = true;
        Float3 at = new Float3(m_place.X + (Sin(a) * r), m_place.Y, m_place.Z + (Cos(a) * r));
        m_target = at;
        m_last = scene.GetWorldPosition(Entity);
        m_check = 1.0f;
        m_walked = 0.0f;
        m_settle = (m_cue == GatherCue) ? Talk : ((s_random.NextFloat(0.0f, 1.0f) < 0.6f) ? Talk : Idle);
        agents.Get(Entity).NavigateAt(at, m_walkSpeed, 0.4f);
        m_activity = Walk;
        m_going = true;
    }

    /// A standing guest a player is coming at steps aside, to the side it already stands on, and
    /// after a moment goes back to what it was doing. True while it is out of the way.
    private bool MakeWay(Scene scene, NavAgentComponentManager agents, float deltaTime)
    {
        if (m_aside)
        {
            m_asideFor -= deltaTime;
            if (m_asideFor <= 0.0f)
            {
                m_aside = false;
                agents.Get(Entity).Stop();
                m_activity = m_asideActivity;
            }

            return true;
        }

        if (m_going || m_approaching || !m_players.IsAssigned)
        {
            return false;
        }

        m_wayCheck -= deltaTime;
        if (m_wayCheck > 0.0f)
        {
            return false;
        }

        m_wayCheck = 0.25f;
        Float3 p = scene.GetWorldPosition(Entity);
        for (EntityHandle player = scene.GetFirstChild(m_players); player.IsAssigned;
            player = scene.GetNextSibling(player))
        {
            Float3 q = scene.GetWorldPosition(player);
            float dx = p.X - q.X;
            float dz = p.Z - q.Z;
            float distance = Sqrt((dx * dx) + (dz * dz));
            if (!agents.Has(player) || (distance >= m_makeWayRange) || (distance <= 0.01f))
            {
                continue;
            }

            Float3 v = agents.Get(player).DesiredVelocity;
            float speed = Sqrt((v.X * v.X) + (v.Z * v.Z));

            // Coming at it: moving, and this guest ahead of it.
            if ((speed <= 0.3f) || ((((dx * v.X) + (dz * v.Z)) / (distance * speed)) <= 0.5f))
            {
                continue;
            }

            // Out of the line it walks, on the side the guest is already on.
            float side = (((v.X * dz) - (v.Z * dx)) > 0.0f) ? 1.0f : -1.0f;
            float ox = -v.Z / speed * side;
            float oz = v.X / speed * side;
            agents.Get(Entity).NavigateAt(new Float3(p.X + (ox * 0.9f), p.Y, p.Z + (oz * 0.9f)),
                1.4f, 0.1f);
            m_asideActivity = m_activity;
            m_activity = Walk;
            m_aside = true;
            m_asideFor = 1.2f;
            return true;
        }

        return false;
    }

    /// There, or as near as the crowd lets it: a place is a group, and its middle is taken. Close
    /// to its spot, or near the place and no longer getting anywhere (the group in the way), or
    /// walking far too long (a spot it cannot reach), it stops where it is.
    private bool Arrived(Scene scene, NavAgentComponentManager agents, float deltaTime)
    {
        m_walked += deltaTime;
        if (agents.Get(Entity).Finished)
        {
            return true;
        }

        Float3 p = scene.GetWorldPosition(Entity);
        if ((FlatDistance(p, m_target) < 0.6f) || (m_walked > 45.0f))
        {
            return true;
        }

        m_check -= deltaTime;
        if (m_check > 0.0f)
        {
            return false;
        }

        m_check = 1.0f;
        bool stuck = FlatDistance(p, m_last) < 0.3f;
        m_last = p;
        return stuck && (FlatDistance(p, m_place) < (m_spread + 2.5f));
    }

    /// The next place: mostly the nearest of a few picked at random, so most walks are short and
    /// the crowd drifts rather than crossing the ball all the time.
    private EntityHandle Pick(Scene scene)
    {
        EntityHandle best = m_spots[s_random.NextInt(0, m_spots.Count - 1)];
        if (s_random.NextFloat(0.0f, 1.0f) >= m_nearChance)
        {
            return best;
        }

        Float3 p = scene.GetWorldPosition(Entity);
        float bestDistance = FlatDistance(p, scene.GetWorldPosition(best));
        for (int k = 0; k < 3; ++k)
        {
            EntityHandle other = m_spots[s_random.NextInt(0, m_spots.Count - 1)];
            float distance = FlatDistance(p, scene.GetWorldPosition(other));
            if ((distance < bestDistance) && (distance > 1.0f)) // not the place it is already at
            {
                best = other;
                bestDistance = distance;
            }
        }

        return best;
    }

    private EntityHandle Nearest(Scene scene)
    {
        Float3 p = scene.GetWorldPosition(Entity);
        EntityHandle best = m_spots[0];
        float bestDistance = FlatDistance(p, scene.GetWorldPosition(best));
        for (int k = 1; k < m_spots.Count; ++k)
        {
            float distance = FlatDistance(p, scene.GetWorldPosition(m_spots[k]));
            if (distance < bestDistance)
            {
                best = m_spots[k];
                bestDistance = distance;
            }
        }

        return best;
    }

    private static float FlatDistance(Float3 a, Float3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return Sqrt((dx * dx) + (dz * dz));
    }

    /// Facing where the crowd moves the guest (its own velocity, not positions differenced:
    /// behaviours update before the crowd).
    private void Turn(Scene scene, NavAgentComponentManager agents, float deltaTime)
    {
        if (deltaTime <= 0.0f)
        {
            return;
        }

        Float3 v = agents.Get(Entity).DesiredVelocity;
        float vx = v.X;
        float vz = v.Z;
        if (((vx * vx) + (vz * vz)) < 0.04f)
        {
            if (!m_hasPlace || (m_activity == Walk))
            {
                return;
            }

            Float3 p = scene.GetWorldPosition(Entity); // standing: face the middle of the group
            vx = m_place.X - p.X;
            vz = m_place.Z - p.Z;
            if (((vx * vx) + (vz * vz)) < 0.01f)
            {
                return;
            }
        }

        float want = Atan2(vx, vz); // the model faces +Z
        float delta = want - m_yaw;
        while (delta > 3.14159265f)
        {
            delta -= 6.2831853f;
        }

        while (delta < -3.14159265f)
        {
            delta += 6.2831853f;
        }

        m_yaw += delta * Min(6.0f * deltaTime, 1.0f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
    }
}
