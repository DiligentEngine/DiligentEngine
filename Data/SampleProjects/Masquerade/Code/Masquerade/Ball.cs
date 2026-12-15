using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Navigation;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// Ball: the round. Four hunters, the player and three bots, each hunting another and hunted by a
/// third, among guests who dress as they do. A hunter knows only its target's costume, and several
/// guests wear each one.
///
/// - The round: each hunter gets a costume (one of its six looks shown) and a target, the others
///   in a ring; `roundSeconds` later the most points wins.
/// - A tag ("Tag" from Player, or a bot's, here): the nearest person within `tagReach` in front of
///   the tagger. The target: points, and the target respawns elsewhere in a new costume. Anyone
///   else: points lost, and the tagger's mask flares (its Flare light) for `revealSeconds`, there
///   for everyone to see.
/// - The bots: guests (Guest) that this hunts for. A bot grows suspicious of its target when the
///   target stands out near it (sprinting, its mask flaring, not dancing when the music calls,
///   still walking when everyone gathers) and, sure enough, walks up to it and tags it. Now and
///   then it guesses instead: someone in its target's costume, often wrong, and its mask flares.
/// - The game (Masquerade) hears what the player needs: "Hud" each quarter second (score, seconds
///   left, the target's costume, the hunter's rank), "Note" when something happens to the player,
///   "RoundOver" with the scores, and "RoundStart" when the host starts another.
///
/// Over the network the host decides, and every peer's Ball follows its replicated state: each
/// seat's owner (a player id, or -1 for a bot), costume and target, the scores, the time, which
/// masks flare. A joining player takes a bot's seat (the host spawns them a hunter,
/// `hunterPrefab`, where the bot stands; the bot wanders on as a plain guest) and gives it back on
/// leaving. A client's input and tags come by RPC ("input", "tag"); notes go to one player
/// ("note"). Entity active flags do not replicate, so every peer shows each hunter's look from the
/// replicated costumes itself.
public sealed class Ball : EntityBehavior
{
    /// The hunter whose mark you are, nearer than this: you hear of it.
    private const float NearMetres = 6.0f;

    private const int Hunters = 4;

    private const int Costumes = 6;

    private const int DanceClip = 3;

    private const int WalkClip = 1;

    private const int GatherCue = 1;

    private const int DanceCue = 2;

    // Notes for the game (Masquerade): what happened, from the player's side.

    /// You tagged your target.
    private const int NoteGotTarget = 1;

    /// You tagged the wrong person: your mask flares.
    private const int NoteMissed = 2;

    /// Your hunter tagged you: a new costume, somewhere else.
    private const int NoteTagged = 3;

    /// Someone's mask flares: a hunter, there.
    private const int NoteFlare = 4;

    /// Every seat is a player's: you watch.
    private const int NoteFull = 6;

    private static Random s_random = Random.FromSystemEntropy();

    /// The player (seat 0), then the three bots (seats 1 to 3).
    private readonly EntityHandle[] m_seats =
        [EntityHandle.Invalid, EntityHandle.Invalid, EntityHandle.Invalid, EntityHandle.Invalid];

    /// The crowd: a child per costume, in the costume order, its guests under it.
    private EntityHandle m_crowd = EntityHandle.Invalid;

    /// The places guests go: its children (where the tagged reappear).
    private EntityHandle m_spotsRoot = EntityHandle.Invalid;

    /// Seconds in a round.
    private float m_roundSeconds = 240.0f;

    /// How near a tag reaches (m).
    private float m_tagReach = 1.6f;

    /// Seconds a wrong tag shows the tagger.
    private float m_revealSeconds = 4.0f;

    /// Points for tagging your target.
    private int m_targetPoints = 100;

    /// Points lost for tagging anyone else.
    private int m_missPoints = 25;

    /// Moving faster than this (m/s) is sprinting.
    private float m_sprintSpeed = 1.7f;

    /// How far a bot watches for its target standing out (m).
    private float m_watchRange = 16.0f;

    /// Shortest wait before a bot guesses (s).
    private float m_guessMin = 20.0f;

    /// Longest wait before a bot guesses (s).
    private float m_guessMax = 45.0f;

    /// A bot gives up walking up to someone after this (s).
    private float m_approachGiveUp = 15.0f;

    /// Where players' hunters go (guests make way for its children).
    private EntityHandle m_players = EntityHandle.Invalid;

    /// The hunter the host spawns for a joining player.
    private Guid m_hunterPrefab;

    // ---- replicated: the host's, which every peer reads ----

    /// Seconds left in the round.
    private float m_timeLeft;

    /// The round is over.
    private bool m_over;

    private readonly int[] m_scores = [0, 0, 0, 0];

    /// Each seat's owner: a player id (0 the host), or -1 for a bot.
    private readonly int[] m_owners = [0, -1, -1, -1];

    private readonly int[] m_costumes = [0, 0, 0, 0];

    /// Each seat's target seat.
    private readonly int[] m_targets = [1, 2, 3, 0];

    /// Which seats' masks flare (a bit a seat).
    private int m_flaring;

    // ---- this peer's ----

    private readonly EntityHandle[] m_hunters = new EntityHandle[Hunters];

    /// Each seat's own body when no player has it (seat 0: the host's player).
    private readonly EntityHandle[] m_bots = new EntityHandle[Hunters];

    /// The costume each seat's body shows now (-1 not yet).
    private readonly int[] m_dressed = [-1, -1, -1, -1];

    /// Players' hunters, as they announce themselves ("Hunter").
    private readonly List<EntityHandle> m_known = [];

    private bool m_overTold;

    /// The guests in each costume.
    private readonly List<EntityHandle>[] m_groups = new List<EntityHandle>[Costumes];

    private readonly List<EntityHandle> m_spots = [];

    // The host's seat state, published into the replicated properties.

    /// Each hunter's costume.
    private readonly int[] m_costume = new int[Hunters];

    /// Each hunter's target seat.
    private readonly int[] m_target = new int[Hunters];

    /// Seconds its mask still flares.
    private readonly float[] m_reveal = new float[Hunters];

    private readonly Float3[] m_lastPos = new Float3[Hunters];

    /// Measured over the last half second.
    private readonly float[] m_speed = new float[Hunters];

    /// A bot's, of its target.
    private readonly float[] m_suspicion = new float[Hunters];

    private readonly float[] m_guessIn = new float[Hunters];

    /// Whom a bot is walking up to (invalid: no one).
    private readonly EntityHandle[] m_chasing =
        [EntityHandle.Invalid, EntityHandle.Invalid, EntityHandle.Invalid, EntityHandle.Invalid];

    private readonly float[] m_chaseFor = new float[Hunters];

    /// Until a bot's approach order is refreshed.
    private readonly float[] m_orderIn = new float[Hunters];

    private float m_sample;

    private float m_hud;

    /// The "InReach" last sent.
    private bool m_reachTold;

    /// The "HunterNear" last sent.
    private bool m_nearTold;

    private int m_cue;

    /// A tag's search: the nearest in reach so far.
    private EntityHandle m_best = EntityHandle.Invalid;

    private float m_bestDistance;

    private float m_pulse;

    public Ball()
    {
        string[] seatNames = ["player", "bot1", "bot2", "bot3"];
        for (int s = 0; s < Hunters; ++s)
        {
            int seat = s;
            Properties.Bind(seatNames[seat], BehaviorValueKind.Entity,
                () => BehaviorValue.FromEntity(m_seats[seat]),
                value => m_seats[seat] = value.AsEntity());
        }

        Properties.Bind("crowd", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_crowd), value => m_crowd = value.AsEntity());
        Properties.Bind("spots", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_spotsRoot), value => m_spotsRoot = value.AsEntity());
        Properties.Bind("roundSeconds", () => m_roundSeconds, v => m_roundSeconds = v);
        Properties.Bind("tagReach", () => m_tagReach, v => m_tagReach = v);
        Properties.Bind("revealSeconds", () => m_revealSeconds, v => m_revealSeconds = v);
        Properties.Bind("targetPoints", () => m_targetPoints, v => m_targetPoints = v);
        Properties.Bind("missPoints", () => m_missPoints, v => m_missPoints = v);
        Properties.Bind("sprintSpeed", () => m_sprintSpeed, v => m_sprintSpeed = v);
        Properties.Bind("watchRange", () => m_watchRange, v => m_watchRange = v);
        Properties.Bind("guessMin", () => m_guessMin, v => m_guessMin = v);
        Properties.Bind("guessMax", () => m_guessMax, v => m_guessMax = v);
        Properties.Bind("approachGiveUp", () => m_approachGiveUp, v => m_approachGiveUp = v);
        Properties.Bind("players", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_players), value => m_players = value.AsEntity());
        Properties.Bind("hunterPrefab", BehaviorValueKind.Asset,
            () => BehaviorValue.FromAsset(m_hunterPrefab), value => m_hunterPrefab = value.AsAsset());

        Properties.Bind("timeLeft", () => m_timeLeft, v => m_timeLeft = v, replicated: true);
        Properties.Bind("over", () => m_over, v => m_over = v, replicated: true);
        BindSeats("score", m_scores);
        BindSeats("owner", m_owners);
        BindSeats("costume", m_costumes);
        BindSeats("target", m_targets);
        Properties.Bind("flaring", () => m_flaring, v => m_flaring = v, replicated: true);

        // A player's hunter announcing itself (Player, on every peer), so the seats can find it.
        Messages.Subscribe("Hunter", value => m_known.Add(value.AsEntity()));
        Messages.Subscribe("Cue", value => m_cue = (int)value.AsInt());

        // The host: another round in the same scene (Masquerade, hosting), the players kept.
        Messages.Subscribe("Restart", _ =>
        {
            if (!IsClient)
            {
                StartRound();
            }
        });

        // A tag by a player (the host's own Player sends its player id; a client's comes by RPC).
        Messages.Subscribe("Tag", value => Tag((int)value.AsInt()));
    }

    /// One replicated property a seat, "score0" to "score3", over its slot.
    private void BindSeats(string name, int[] slots)
    {
        for (int s = 0; s < Hunters; ++s)
        {
            int seat = s;
            Properties.Bind(name + seat.ToString(CultureInfo.InvariantCulture), () => slots[seat],
                v => slots[seat] = v, replicated: true);
        }
    }

    private NetworkController? Net => FindService<NetworkController>();

    private bool IsClient => Net?.IsClient ?? false;

    private BehaviorSystem? Bus => Scene?.GetSystem<BehaviorSystem>();

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        for (int h = 0; h < Hunters; ++h)
        {
            m_hunters[h] = m_seats[h];
            m_bots[h] = m_seats[h];
            m_dressed[h] = -1;
        }

        // The network's half: the host hears input, tags, joins and leaves; a client its notes (the
        // host's map is the game's: Masquerade). Registered on every peer (a handler that never
        // fires costs nothing).
        NetworkController? net = Net;
        if (net != null)
        {
            net.OnNumber("input", NetInput);
            net.On("tag", NetTag);
            net.OnNumber("note", NetNote);
            net.OnJoin(Joined);
            net.OnLeave(Left);
        }

        int k = 0;
        for (EntityHandle group = m_crowd.IsAssigned ? scene.GetFirstChild(m_crowd)
                : EntityHandle.Invalid;
            group.IsAssigned && (k < Costumes); group = scene.GetNextSibling(group), ++k)
        {
            m_groups[k] = [];
            for (EntityHandle guest = scene.GetFirstChild(group); guest.IsAssigned;
                guest = scene.GetNextSibling(guest))
            {
                m_groups[k].Add(guest);
            }
        }

        for (; k < Costumes; ++k)
        {
            m_groups[k] = [];
        }

        if (m_spotsRoot.IsAssigned)
        {
            for (EntityHandle spot = scene.GetFirstChild(m_spotsRoot); spot.IsAssigned;
                spot = scene.GetNextSibling(spot))
            {
                m_spots.Add(spot);
            }
        }

        if (!IsClient)
        {
            StartRound();
        }
    }

    private void StartRound()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        // The targets: a ring through the seats in a random order.
        int[] order = [0, 1, 2, 3];
        for (int i = Hunters - 1; i > 0; --i)
        {
            int j = s_random.NextInt(0, i);
            (order[i], order[j]) = (order[j], order[i]);
        }

        for (int i = 0; i < Hunters; ++i)
        {
            m_target[order[i]] = order[(i + 1) % Hunters];
            m_costume[i] = s_random.NextInt(0, Costumes - 1);
            m_reveal[i] = 0.0f;
            m_suspicion[i] = 0.0f;
            m_guessIn[i] = s_random.NextFloat(m_guessMin, m_guessMax);
            m_chasing[i] = EntityHandle.Invalid;
            m_lastPos[i] = scene.GetWorldPosition(m_hunters[i]);
        }

        Array.Clear(m_scores);
        m_timeLeft = m_roundSeconds;
        m_over = false;
        Publish();
    }

    /// The host's seat state into the replicated properties every peer reads.
    private void Publish()
    {
        for (int h = 0; h < Hunters; ++h)
        {
            m_costumes[h] = m_costume[h];
            m_targets[h] = m_target[h];
        }
    }

    /// The seat a player holds, or -1.
    private int SeatOfPlayer(int who) => Array.IndexOf(m_owners, who);

    /// The player this peer plays as: 0 the host (and offline), else the id the host gave it.
    private int LocalPlayer()
    {
        int me = Net?.LocalPlayer ?? -1;
        return (me < 0) ? 0 : me;
    }

    /// Every peer: each seat's body (its bot, or the hunter of the player who holds it), dressed
    /// in the seat's replicated costume.
    private void Follow(Scene scene)
    {
        NetworkComponentManager? nets = scene.GetSystem<NetworkComponentManager>();
        for (int h = 0; h < Hunters; ++h)
        {
            EntityHandle body = m_bots[h];
            int owner = m_owners[h];
            if (owner > 0)
            {
                body = EntityHandle.Invalid;
                foreach (EntityHandle known in m_known)
                {
                    if (scene.IsValid(known) && (nets != null) && nets.Has(known)
                        && ((int)nets.Get(known).Owner == owner))
                    {
                        body = known;
                    }
                }

                if (!body.IsAssigned)
                {
                    continue; // its hunter has not reached this peer yet
                }
            }

            if (body != m_hunters[h])
            {
                m_hunters[h] = body;
                m_dressed[h] = -1;
            }

            if (m_dressed[h] != m_costumes[h])
            {
                Dress(scene, h, m_costumes[h]);
            }
        }
    }

    /// A tag by a player: the host resolves it.
    private void Tag(int who)
    {
        int seat = SeatOfPlayer(who);
        Scene? scene = Scene;
        if (IsClient || m_over || (seat < 0) || (seat >= Hunters) || (scene == null))
        {
            return;
        }

        EntityHandle found = InReach(scene, seat);
        if (found.IsAssigned)
        {
            Resolve(scene, seat, found);
        }
    }

    /// Whether the hunter whose target `seat` is stands within NearMetres of it.
    private bool HunterNear(Scene scene, int seat)
    {
        Float3 p = scene.GetWorldPosition(m_hunters[seat]);
        for (int h = 0; h < Hunters; ++h)
        {
            if ((h == seat) || (m_targets[h] != seat))
            {
                continue;
            }

            Float3 q = scene.GetWorldPosition(m_hunters[h]);
            float dx = q.X - p.X;
            float dz = q.Z - p.Z;
            if (((dx * dx) + (dz * dz)) < (NearMetres * NearMetres))
            {
                return true;
            }
        }

        return false;
    }

    /// Whom a tag by `seat` would reach: the nearest person within tagReach in front of its hunter
    /// (or right beside it), else none. A tag's search, and the HUD's Tag prompt while it finds one.
    private EntityHandle InReach(Scene scene, int seat)
    {
        EntityHandle tagger = m_hunters[seat];
        Float3 p = scene.GetWorldPosition(tagger);
        Float3 ahead = RotateVector(scene.GetWorldRotation(tagger), new Float3(0.0f, 0.0f, 1.0f));
        m_best = EntityHandle.Invalid;
        m_bestDistance = m_tagReach;
        for (int c = 0; c < Costumes; ++c)
        {
            foreach (EntityHandle guest in m_groups[c])
            {
                Consider(scene, guest, p, ahead);
            }
        }

        for (int h = 0; h < Hunters; ++h)
        {
            if (h != seat)
            {
                Consider(scene, m_hunters[h], p, ahead);
            }
        }

        return m_best;
    }

    /// Someone in reach and in front (or right beside), nearer than the best so far (m_best).
    private void Consider(Scene scene, EntityHandle person, Float3 p, Float3 ahead)
    {
        Float3 q = scene.GetWorldPosition(person);
        float dx = q.X - p.X;
        float dz = q.Z - p.Z;
        float distance = Sqrt((dx * dx) + (dz * dz));
        if (distance >= m_bestDistance)
        {
            return;
        }

        if ((distance > 0.7f) && ((((dx * ahead.X) + (dz * ahead.Z)) / distance) < 0.3f))
        {
            return; // behind or well to the side
        }

        m_best = person;
        m_bestDistance = distance;
    }

    private void Resolve(Scene scene, int seat, EntityHandle tagged)
    {
        int victim = SeatOf(tagged);
        if (victim == m_target[seat])
        {
            m_scores[seat] += m_targetPoints;
            Respawn(scene, victim);
            Note(seat, NoteGotTarget);
            Note(victim, NoteTagged);
            return;
        }

        m_scores[seat] -= m_missPoints;
        m_reveal[seat] = m_revealSeconds;
        Note(seat, NoteMissed);
        for (int h = 0; h < Hunters; ++h) // everyone else sees the flare
        {
            if (h != seat)
            {
                Note(h, NoteFlare);
            }
        }
    }

    /// A note to the player at a seat: the host's own as an event here, a client's by RPC, a bot's
    /// nowhere.
    private void Note(int seat, int what)
    {
        int owner = m_owners[seat];
        if (owner == 0)
        {
            Bus?.Emit("Note", BehaviorValue.FromInt(what));
        }
        else if (owner > 0)
        {
            Net?.RpcNumberTo(owner, "note", what);
        }
    }

    private void Respawn(Scene scene, int seat)
    {
        // Somewhere well away from whoever hunts it, in a costume it was not wearing.
        EntityHandle hunter = m_hunters[HunterOf(seat)];
        Float3 at = scene.GetWorldPosition(m_hunters[seat]);
        for (int tries = 0; (tries < 12) && (m_spots.Count > 0); ++tries)
        {
            Float3 candidate =
                scene.GetWorldPosition(m_spots[s_random.NextInt(0, m_spots.Count - 1)]);
            at = candidate;
            if (Flat(candidate, scene.GetWorldPosition(hunter)) > 14.0f)
            {
                break;
            }
        }

        NavAgentComponentManager? agents = scene.GetSystem<NavAgentComponentManager>();
        if ((agents != null) && agents.Has(m_hunters[seat]))
        {
            agents.Get(m_hunters[seat]).Warp(at);
        }

        m_costume[seat] = (m_costume[seat] + s_random.NextInt(1, Costumes - 1)) % Costumes;
        Publish(); // every peer dresses it (Follow)
        m_reveal[seat] = 0.0f;
        m_lastPos[seat] = at;
        int hunterSeat = HunterOf(seat);
        m_suspicion[hunterSeat] = 0.0f;
        StopChase(hunterSeat);
        if (seat != 0)
        {
            StopChase(seat);
        }
    }

    /// A hunter's costume: the one look of its six shown (on this peer: active flags do not
    /// replicate).
    private void Dress(Scene scene, int seat, int costume)
    {
        m_dressed[seat] = costume;
        InstanceMemberComponentManager? members = scene.GetSystem<InstanceMemberComponentManager>();
        if (members == null)
        {
            return;
        }

        int k = 0;
        for (EntityHandle child = scene.GetFirstChild(m_hunters[seat]); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            if (members.Has(child))
            {
                scene.SetActive(child, k == costume);
                ++k;
            }
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((deltaTime <= 0.0f) || (scene == null))
        {
            return;
        }

        Follow(scene);
        Flares(scene, deltaTime);
        Tell(scene, deltaTime);
        if (IsClient || m_over)
        {
            return;
        }

        m_timeLeft -= deltaTime;
        if (m_timeLeft <= 0.0f)
        {
            m_timeLeft = 0.0f;
            m_over = true; // every peer tells its game (Tell)
            return;
        }

        m_sample -= deltaTime;
        if (m_sample <= 0.0f)
        {
            m_sample = 0.5f;
            for (int h = 0; h < Hunters; ++h)
            {
                Float3 now = scene.GetWorldPosition(m_hunters[h]);
                m_speed[h] = Flat(now, m_lastPos[h]) / 0.5f;
                m_lastPos[h] = now;
            }
        }

        for (int b = 1; b < Hunters; ++b)
        {
            if (m_owners[b] < 0) // a seat a player holds hunts for itself
            {
                Hunt(scene, b, deltaTime);
            }
        }

        int mask = 0;
        for (int h = 0; h < Hunters; ++h)
        {
            if (m_reveal[h] > 0.0f)
            {
                m_reveal[h] = Max(m_reveal[h] - deltaTime, 0.0f);
                mask |= 1 << h;
            }
        }

        m_flaring = mask;
    }

    /// Every peer: the game hears this peer's player's seat (the HUD four times a second) and the
    /// round's end, from the replicated state.
    private void Tell(Scene scene, float deltaTime)
    {
        int seat = SeatOfPlayer(LocalPlayer());

        // Someone to tag in front of this peer's hunter: the game shows Tag's prompt while there is.
        bool reach = !m_over && (seat >= 0) && InReach(scene, seat).IsAssigned;
        if (reach != m_reachTold)
        {
            m_reachTold = reach;
            Bus?.Emit("InReach", BehaviorValue.FromInt(reach ? 1 : 0));
        }

        // The hunter whose mark you are, near: the game says so, quietly.
        bool near = !m_over && (seat >= 0) && HunterNear(scene, seat);
        if (near != m_nearTold)
        {
            m_nearTold = near;
            Bus?.Emit("HunterNear", BehaviorValue.FromInt(near ? 1 : 0));
        }

        m_hud -= deltaTime;
        if ((m_hud <= 0.0f) && (seat >= 0))
        {
            m_hud = 0.25f;
            Bus?.Emit("Hud", BehaviorValue.FromFloat4(new Float4(m_scores[seat], m_timeLeft,
                m_costumes[m_targets[seat]], Rank(seat))));
        }

        if (!m_over && m_overTold)
        {
            m_overTold = false;
            Bus?.Emit("RoundStart", BehaviorValue.FromInt(0)); // a new round: the host started another
        }

        if (m_over && !m_overTold)
        {
            m_overTold = true;

            // The player's own score first, then the others' in seat order.
            List<float> others = [];
            for (int h = 0; h < Hunters; ++h)
            {
                if (h != seat)
                {
                    others.Add(m_scores[h]);
                }
            }

            Bus?.Emit("RoundOver", BehaviorValue.FromFloat4(new Float4(
                (seat >= 0) ? m_scores[seat] : 0, others[0], others[1], others[2])));
        }
    }

    /// A flaring mask: its light pulses while the seat's flare bit is set, on every peer.
    private void Flares(Scene scene, float deltaTime)
    {
        m_pulse += deltaTime;
        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        for (int h = 0; h < Hunters; ++h)
        {
            if (!m_hunters[h].IsAssigned)
            {
                continue;
            }

            bool on = (m_flaring & (1 << h)) != 0;
            Glow(scene, m_hunters[h], on);
            EntityHandle flare = scene.FindChildByName(m_hunters[h], "Flare");
            if (flare.IsAssigned && (lights != null) && lights.Has(flare))
            {
                lights.Get(flare).Intensity = on ? (6.0f + (4.0f * Sin(m_pulse * 12.0f))) : 0.0f;
            }
        }
    }

    /// A flaring mask glows (Mask.hlsl: the instance's tint alpha below 1 is the glow; the cloth,
    /// drawn with the same tint, keeps its colour). Every look of the hunter, so the one shown does.
    private static void Glow(Scene scene, EntityHandle hunter, bool on)
    {
        InstanceMemberComponentManager? members = scene.GetSystem<InstanceMemberComponentManager>();
        if (members == null)
        {
            return;
        }

        for (EntityHandle child = scene.GetFirstChild(hunter); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            if (members.Has(child))
            {
                members.Get(child).Tint = new Color(1.0f, 1.0f, 1.0f, on ? 0.0f : 1.0f);
            }
        }
    }

    // ---- the network ----

    /// The host: a client's stick, sprint and dance (Player packs them in one number), to the
    /// hunter that player holds.
    private void NetInput(int sender, double packed)
    {
        int seat = SeatOfPlayer(sender);
        if (IsClient || (seat < 0) || !m_hunters[seat].IsAssigned)
        {
            return;
        }

        int v = (int)packed;
        int flags = v % 4;
        v /= 4;
        float z = ((v % 201) / 100.0f) - 1.0f;
        float x = ((v / 201) / 100.0f) - 1.0f;
        Send(m_hunters[seat], "Input", BehaviorValue.FromFloat4(new Float4(x, z,
            ((flags & 1) != 0) ? 1.0f : 0.0f, ((flags & 2) != 0) ? 1.0f : 0.0f)));
    }

    private void NetTag(int sender)
    {
        if (!IsClient)
        {
            Tag(sender);
        }
    }

    /// A client: a note for its player, from the host.
    private void NetNote(int sender, double what)
    {
        if (IsClient)
        {
            Bus?.Emit("Note", BehaviorValue.FromInt((int)what));
        }
    }

    /// The host: a player has joined. They take a bot's seat with a score of their own, from zero:
    /// a hunter spawned for them where the bot stands, in its costume; the bot wanders on as a
    /// plain guest. No bot seat left: they watch.
    private void Joined(int who)
    {
        Scene? scene = Scene;
        NetworkController? net = Net;
        if (IsClient || (scene == null) || (net == null))
        {
            return;
        }

        net.RpcTextTo(who, "map", scene.Name);
        for (int h = 1; h < Hunters; ++h)
        {
            if (m_owners[h] >= 0)
            {
                continue;
            }

            StopChase(h);
            EntityHandle hunter = net.SpawnFor(who, m_hunterPrefab,
                scene.GetWorldPosition(m_bots[h]));
            if (!hunter.IsAssigned)
            {
                return;
            }

            if (m_players.IsAssigned)
            {
                scene.SetParent(hunter, m_players, true); // guests make way for it
            }

            m_known.Add(hunter);
            m_owners[h] = who;
            m_scores[h] = 0; // the player starts at nothing, not at the bot's score
            return;
        }

        net.RpcNumberTo(who, "note", NoteFull);
    }

    /// The host: a player has left. Their seat goes back to its bot, keeping the score they made,
    /// and their hunter goes.
    private void Left(int who)
    {
        Scene? scene = Scene;
        if (IsClient || (scene == null))
        {
            return;
        }

        int seat = SeatOfPlayer(who);
        if (seat <= 0)
        {
            return;
        }

        EntityHandle hunter = m_hunters[seat];
        m_owners[seat] = -1;
        m_hunters[seat] = m_bots[seat];
        m_dressed[seat] = -1;
        m_suspicion[seat] = 0.0f;
        m_guessIn[seat] = s_random.NextFloat(m_guessMin, m_guessMax);
        if (hunter.IsAssigned && (hunter != m_bots[seat]))
        {
            scene.DestroyEntity(hunter);
        }
    }

    /// One bot's hunt: watch its target for standing out, walk up to it when sure, or guess.
    private void Hunt(Scene scene, int b, float deltaTime)
    {
        int t = m_target[b];
        EntityHandle bot = m_hunters[b];
        EntityHandle target = m_hunters[t];
        if (m_chasing[b].IsAssigned)
        {
            m_chaseFor[b] += deltaTime;
            float distance = Flat(scene.GetWorldPosition(bot), scene.GetWorldPosition(m_chasing[b]));
            if (distance <= m_tagReach)
            {
                EntityHandle tagged = m_chasing[b];
                StopChase(b);
                Resolve(scene, b, tagged);
                return;
            }

            if (m_chaseFor[b] > m_approachGiveUp)
            {
                StopChase(b);
                return;
            }

            m_orderIn[b] -= deltaTime;
            if (m_orderIn[b] <= 0.0f)
            {
                m_orderIn[b] = 0.5f;
                Send(bot, "Approach", BehaviorValue.FromFloat3(scene.GetWorldPosition(m_chasing[b])));
            }

            return;
        }

        if (Flat(scene.GetWorldPosition(bot), scene.GetWorldPosition(target)) < m_watchRange)
        {
            m_suspicion[b] += StandingOut(scene, t) * deltaTime;
        }

        m_suspicion[b] = Max(m_suspicion[b] - (0.03f * deltaTime), 0.0f);
        if (m_suspicion[b] >= 1.0f)
        {
            Chase(b, target);
            return;
        }

        m_guessIn[b] -= deltaTime;
        if (m_guessIn[b] <= 0.0f)
        {
            m_guessIn[b] = s_random.NextFloat(m_guessMin, m_guessMax);
            EntityHandle guess = SomeoneDressedAs(scene, m_costume[t], b);
            if (guess.IsAssigned)
            {
                Chase(b, guess);
            }
        }
    }

    /// How much a hunter stands out right now (suspicion a second): sprinting, its mask flaring,
    /// not dancing when the music calls, walking when everyone gathers.
    private float StandingOut(Scene scene, int seat)
    {
        float amount = 0.0f;
        if (m_speed[seat] > m_sprintSpeed)
        {
            amount += 0.8f;
        }

        if (m_reveal[seat] > 0.0f)
        {
            amount += 2.0f;
        }

        int clip = ClipOf(scene, seat);
        if ((m_cue == DanceCue) && (clip != DanceClip))
        {
            amount += 0.4f;
        }
        else if ((m_cue == GatherCue) && (clip == WalkClip))
        {
            amount += 0.15f;
        }

        return amount;
    }

    /// A guess: someone near the bot in the costume, a guest or a hunter (not the bot itself).
    private EntityHandle SomeoneDressedAs(Scene scene, int costume, int b)
    {
        Float3 p = scene.GetWorldPosition(m_hunters[b]);
        List<EntityHandle> near = [];
        foreach (EntityHandle guest in m_groups[costume])
        {
            if (Flat(p, scene.GetWorldPosition(guest)) < m_watchRange)
            {
                near.Add(guest);
            }
        }

        for (int h = 0; h < Hunters; ++h)
        {
            if ((h != b) && (m_costume[h] == costume)
                && (Flat(p, scene.GetWorldPosition(m_hunters[h])) < m_watchRange))
            {
                near.Add(m_hunters[h]);
            }
        }

        return (near.Count > 0) ? near[s_random.NextInt(0, near.Count - 1)] : EntityHandle.Invalid;
    }

    private void Chase(int b, EntityHandle person)
    {
        m_chasing[b] = person;
        m_chaseFor[b] = 0.0f;
        m_orderIn[b] = 0.0f;
    }

    private void StopChase(int b)
    {
        if ((b <= 0) || !m_chasing[b].IsAssigned)
        {
            return;
        }

        m_chasing[b] = EntityHandle.Invalid;
        Send(m_hunters[b], "Resume", BehaviorValue.FromInt(0));
    }

    /// The clip the hunter's shown look plays.
    private int ClipOf(Scene scene, int seat)
    {
        InstanceMemberComponentManager? members = scene.GetSystem<InstanceMemberComponentManager>();
        if (members == null)
        {
            return 0;
        }

        for (EntityHandle child = scene.GetFirstChild(m_hunters[seat]); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            if (scene.IsActive(child) && members.Has(child))
            {
                return (int)members.Get(child).Clip;
            }
        }

        return 0;
    }

    private int SeatOf(EntityHandle person) => Array.IndexOf(m_hunters, person);

    private int HunterOf(int seat)
    {
        for (int h = 0; h < Hunters; ++h)
        {
            if (m_target[h] == seat)
            {
                return h;
            }
        }

        return seat;
    }

    /// 1 for the lead (ties share it).
    private int Rank(int seat)
    {
        int r = 1;
        for (int h = 0; h < Hunters; ++h)
        {
            if (m_scores[h] > m_scores[seat])
            {
                ++r;
            }
        }

        return r;
    }

    private static float Flat(Float3 a, Float3 b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return Sqrt((dx * dx) + (dz * dz));
    }
}
