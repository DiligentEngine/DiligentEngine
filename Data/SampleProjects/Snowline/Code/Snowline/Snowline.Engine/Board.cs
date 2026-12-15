using System;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Engine.Physics;
using Diligent.Engine.Spline;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Particles;
using static Diligent.Core.Math;

/// Board: the rider on the snow.
///
/// A grounded character moves only by its input, so the board drives the whole velocity
/// (CharacterComponent.Drive): each frame, gravity less its part along the ground's normal is
/// added to the velocity the rider has, kept along the ground; snow friction and air drag take
/// some back. The stick turns that velocity (a carve), at a rate, keeping its speed but for what a
/// hard carve scrubs off; a tuck cuts the drag and the turning; a jump pops the rider off the
/// snow. In the air, gravity alone: the stick spins the rider instead of carving, and the grab
/// button holds a grab.
///
/// A landing after real air (`minAir`) is judged against the path: the board within
/// `landTolerance` of the way the rider is travelling, forward or switch (backward), is clean and
/// gives a burst of speed; anything else is a crash, which takes most of the speed and the control
/// for `crashTime`. Each trick is announced for the game to score: "TrickAir" (centiseconds in the
/// air), "TrickSpin" (degrees, in half turns), "TrickGrab" (centiseconds grabbed), then
/// "TrickLanded" (1 clean, 0 crashed); a crash is "RiderCrashed" too.
///
/// Riding into something solid at speed (a tree, a rock: what took the speed did not go into the
/// snow) is a crash too. Riding past a trunk close and fast without touching it is a near miss
/// ("NearMiss", once per trunk): an overlap in the trees' collision group around the rider.
///
/// A kicker launches the rider itself ("KickerAngle", then "KickerLaunch"): the board takes off
/// along its heading at the speed and angle given. Landing short in a crevasse ("GapShort") is a
/// crash, and so is the avalanche catching the rider ("AvalancheCaught").
///
/// The rider's animation graph (graph.py) follows by parameters: Lean (heel -1 to toe +1), Tuck,
/// Airborne, Grab and Crashed. The lean is the turn the board makes, not the stick: as a rider
/// leans into a turn by its speed times how fast it turns (the lean that balances the turn's pull,
/// atan(v w / g)), full at `fullLean` degrees. Riding straight is upright whatever the stick says,
/// and a tuck, turning half as hard, leans less. The rider stands left foot forward facing the
/// board's right side, so a right turn is on the toe edge.
///
/// With `autopilot`, the board steers itself down the course line (playtests, the measurements).
public sealed class Board : EntityBehavior
{
    /// The longest step the board integrates at once (s).
    private const float Step = 1.0f / 60.0f;

    /// The board's sounds (sounds.py, Kenney's Impact Sounds): the pop of a jump or a kicker's
    /// lip, a clean landing, a crash into the snow and a hit on a tree or rock.
    private static readonly Guid PopSound = new Guid("fa2941bb-c7df-4fff-9d20-a5e556603902");

    private static readonly Guid LandSound = new Guid("de75fe83-28ee-4d7e-88cc-48a11625beba");

    private static readonly Guid CrashSound = new Guid("296678bb-4f3a-4db5-8a3d-074990e08d04");

    private static readonly Guid TreeHitSound = new Guid("a05efa32-873a-45bb-aefc-dcce144d513f");

    private EntityHandle m_course = EntityHandle.Invalid;

    private bool m_autopilot;

    private float m_lookAhead = 15.0f;

    private float m_autopilotSpin;

    private bool m_autopilotGrab;

    private float m_gazeAhead = 12.0f;

    private float m_lookEase = 4.0f;

    private float m_carveRate = 80.0f;

    private float m_carveScrub = 0.35f;

    private float m_scrubSpeed = 12.0f;

    private float m_friction = 0.04f;

    private float m_drag = 0.0025f;

    private float m_tuckDrag = 0.45f;

    private float m_tuckTurn = 0.5f;

    private float m_jumpSpeed = 5.5f;

    private float m_spinRate = 540.0f;

    private float m_minAir = 0.35f;

    private float m_landTolerance = 35.0f;

    private float m_landBurst = 3.0f;

    private float m_crashKeep = 0.25f;

    private float m_crashTime = 1.2f;

    private float m_hitLoss = 5.0f;

    private int m_treesGroup = 2;

    private float m_nearMissReach = 2.2f;

    private float m_nearMissSpeed = 9.0f;

    private Guid m_trackMark;

    private float m_trackSpacing = 1.5f;

    private float m_trackSpeed = 2.0f;

    private float m_sprayCarve = 0.45f;

    private float m_spraySpeed = 6.0f;

    private float m_windSpeed = 25.0f;

    private float m_windVolume = 0.7f;

    private float m_fullLean = 40.0f;

    private Float3 m_start;

    /// Radians; 0 faces +Z.
    private float m_yaw;

    /// The eased lean into the turn, -1 heel .. +1 toe.
    private float m_lean;

    /// The travel's heading last frame (radians), for the turn rate.
    private float m_lastHeading;

    private bool m_headingKnown;

    /// Where the head looks (eased).
    private Float3 m_lookAt;

    private bool m_lookKnown;

    private bool m_airborne;

    /// The skinned mesh the graph drives.
    private EntityHandle m_figure = EntityHandle.Invalid;

    /// Metres ridden since the last mark of the track.
    private float m_sinceMark;

    private bool m_spraying;

    /// The gate the rider looks at next.
    private int m_nextGate;

    private Quaternion m_startRotation = Quaternion.Identity;

    /// A run begins: the next update starts from rest.
    private bool m_fromRest = true;

    /// Off the snow since the last landing.
    private bool m_inAir;

    /// How long this time in the air has lasted (s).
    private float m_air;

    /// How far the rider has spun in it (radians, signed).
    private float m_spin;

    /// How long it has held a grab in it (s).
    private float m_grabbed;

    /// How long the crash still holds (s).
    private float m_crash;

    /// The velocity the board drove last frame.
    private Float3 m_driven;

    /// The next kicker launch's angle above level (degrees).
    private float m_launchAngle;

    /// Its speed (m/s); 0 when none is due.
    private float m_launchSpeed;

    /// The last trunk passed close (its centre).
    private Float3 m_lastTrunk = new Float3(1.0e9f, 0.0f, 0.0f);

    /// A crash told to the board (a short gap), taken next update.
    private bool m_crashDue;

    public Board()
    {
        Properties.Bind("course", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_course), value => m_course = value.AsEntity());
        Properties.Bind("autopilot", () => m_autopilot, v => m_autopilot = v);
        Properties.Bind("lookAhead", () => m_lookAhead, v => m_lookAhead = v);
        Properties.Bind("autopilotSpin", () => m_autopilotSpin, v => m_autopilotSpin = v);
        Properties.Bind("autopilotGrab", () => m_autopilotGrab, v => m_autopilotGrab = v);
        Properties.Bind("gazeAhead", () => m_gazeAhead, v => m_gazeAhead = v);
        Properties.Bind("lookEase", () => m_lookEase, v => m_lookEase = v);
        Properties.Bind("carveRate", () => m_carveRate, v => m_carveRate = v);
        Properties.Bind("carveScrub", () => m_carveScrub, v => m_carveScrub = v);
        Properties.Bind("scrubSpeed", () => m_scrubSpeed, v => m_scrubSpeed = v);
        Properties.Bind("friction", () => m_friction, v => m_friction = v);
        Properties.Bind("drag", () => m_drag, v => m_drag = v);
        Properties.Bind("tuckDrag", () => m_tuckDrag, v => m_tuckDrag = v);
        Properties.Bind("tuckTurn", () => m_tuckTurn, v => m_tuckTurn = v);
        Properties.Bind("jumpSpeed", () => m_jumpSpeed, v => m_jumpSpeed = v);
        Properties.Bind("spinRate", () => m_spinRate, v => m_spinRate = v);
        Properties.Bind("minAir", () => m_minAir, v => m_minAir = v);
        Properties.Bind("landTolerance", () => m_landTolerance, v => m_landTolerance = v);
        Properties.Bind("landBurst", () => m_landBurst, v => m_landBurst = v);
        Properties.Bind("crashKeep", () => m_crashKeep, v => m_crashKeep = v);
        Properties.Bind("crashTime", () => m_crashTime, v => m_crashTime = v);
        Properties.Bind("hitLoss", () => m_hitLoss, v => m_hitLoss = v);
        Properties.Bind("treesGroup", () => m_treesGroup, v => m_treesGroup = v);
        Properties.Bind("nearMissReach", () => m_nearMissReach, v => m_nearMissReach = v);
        Properties.Bind("nearMissSpeed", () => m_nearMissSpeed, v => m_nearMissSpeed = v);
        Properties.Bind("trackMark", BehaviorValueKind.Asset,
            () => BehaviorValue.FromAsset(m_trackMark), value => m_trackMark = value.AsAsset());
        Properties.Bind("trackSpacing", () => m_trackSpacing, v => m_trackSpacing = v);
        Properties.Bind("trackSpeed", () => m_trackSpeed, v => m_trackSpeed = v);
        Properties.Bind("sprayCarve", () => m_sprayCarve, v => m_sprayCarve = v);
        Properties.Bind("spraySpeed", () => m_spraySpeed, v => m_spraySpeed = v);
        Properties.Bind("windSpeed", () => m_windSpeed, v => m_windSpeed = v);
        Properties.Bind("windVolume", () => m_windVolume, v => m_windVolume = v);
        Properties.Bind("fullLean", () => m_fullLean, v => m_fullLean = v);

        // The game starts the next run (the finish card's Jump): back to the top, at rest, facing
        // down the course as at the start, the first gate next.
        Messages.Subscribe("RunRestart", _ => RunRestart());

        // A kicker's launch: its angle comes first, then its speed, applied next update.
        Messages.Subscribe("KickerAngle", value => m_launchAngle = value.AsInt() / 10.0f);
        Messages.Subscribe("KickerLaunch", value => m_launchSpeed = value.AsInt() / 100.0f);

        // Down in the crevasse, short of its far side, or caught by the avalanche.
        Messages.Subscribe("GapShort", _ => m_crashDue = true);
        Messages.Subscribe("AvalancheCaught", _ => m_crashDue = true);

        // The gate the rider looks at next is the one after the last crossed.
        Messages.Subscribe("GatePassed", value => m_nextGate = (int)value.AsInt() + 1);
        Messages.Subscribe("GateMissed", value => m_nextGate = (int)value.AsInt() + 1);
    }

    private RunAudio? Audio => FindService<RunAudio>();

    private RunInput? Input => FindService<RunInput>();

    private BehaviorSystem? Bus => Scene?.GetSystem<BehaviorSystem>();

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Transform local = scene.GetLocalTransform(Entity);
        m_start = local.Position;
        m_startRotation = local.Rotation;
        m_yaw = StartYaw();

        // The run starts with the rider's first frame: the clock and the medal ghosts count from
        // here, so a rider level with a ghost crosses the line on its medal's time.
        Bus?.Emit("RunStarted", BehaviorValue.FromInt(0));
    }

    /// The skinned mesh the graph sits on: the model's root, its rig, the mesh under it. Found on
    /// first use, not at start (the model's instance may not have its children yet then).
    private EntityHandle Figure()
    {
        Scene? scene = Scene;
        if (m_figure.IsAssigned || (scene == null))
        {
            return m_figure;
        }

        EntityHandle model = scene.FindChildByName(Entity, "RiderModel");
        EntityHandle rig = model.IsAssigned
            ? scene.FindChildByName(model, "RiderRig")
            : EntityHandle.Invalid;
        m_figure = rig.IsAssigned
            ? scene.FindChildByName(rig, "RiderModel")
            : EntityHandle.Invalid;
        return m_figure;
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        CharacterComponentManager? characters = scene?.GetSystem<CharacterComponentManager>();
        if ((scene == null) || (characters == null) || !characters.Has(Entity)
            || (deltaTime <= 0.0f))
        {
            return;
        }

        bool struck = HitSomething(characters);
        Float3 v = AlongTheSnow(characters);
        if (m_fromRest)
        {
            // Every run starts from rest, and on the frame after it begins: the clock hears
            // "RunStarted" or restarts on this frame and counts from the next, so the board waits
            // for it. Integrating this frame (the long first one after the scene loads) gave the
            // first run a head start the clock never saw, and a restarted one would carry the last
            // run's speed.
            characters.Get(Entity).Drive(new Float3(0.0f, 0.0f, 0.0f));
            m_driven = new Float3(0.0f, 0.0f, 0.0f);
            m_fromRest = false;
            return;
        }

        Float3 at = scene.GetWorldPosition(Entity);
        float down = Travelled(at);

        // What the rider asks for: the carve (-1 left .. +1 right), a tuck, a jump, a grab.
        float steer = 0.0f;
        bool tuck = false;
        bool jump = false;
        RunInput? input = Input;
        if (m_autopilot)
        {
            steer = AutoSteer(v, at, down);
        }
        else if (input != null)
        {
            steer = input.Value2D("Move").X;
            tuck = input.IsDown("Tuck");
            jump = input.WasPressed("Jump");
        }

        bool grab = m_autopilot ? m_autopilotGrab : ((input != null) && input.IsDown("Grab"));
        if (m_crash > 0.0f)
        {
            // Down in the snow: no control until the crash is over.
            m_crash -= deltaTime;
            steer = 0.0f;
            tuck = false;
            jump = false;
            grab = false;
        }

        bool grounded = characters.Get(Entity).Grounded;
        if (m_launchSpeed > 0.0f)
        {
            // Off a kicker's lip: along the heading, up at the lip's angle, and into the air.
            float heading = (((v.X * v.X) + (v.Z * v.Z)) > 0.04f) ? Atan2(v.X, v.Z) : m_yaw;
            float up = DegreesToRadians(m_launchAngle);
            v = new Float3(Sin(heading) * Cos(up) * m_launchSpeed, Sin(up) * m_launchSpeed,
                Cos(heading) * Cos(up) * m_launchSpeed);
            m_launchSpeed = 0.0f;
            grounded = false;
            _ = Audio?.PlayOneShot(PopSound, AudioBus.Effects, 0.8f);
        }
        else if (jump && grounded && (m_crash <= 0.0f))
        {
            _ = Audio?.PlayOneShot(PopSound, AudioBus.Effects, 0.6f, 1.1f);
        }

        if (!grounded)
        {
            // In the air the stick spins the rider (the autopilot holds autopilotSpin).
            float stick = m_autopilot ? m_autopilotSpin : steer;
            float spin = ((m_crash > 0.0f) ? 0.0f : stick) * DegreesToRadians(m_spinRate)
                * deltaTime;
            m_spin += spin;
            m_yaw += spin;
            m_air += deltaTime;
            if (grab)
            {
                m_grabbed += deltaTime;
            }

            m_inAir = true;
        }

        // The frame in steps of at most Step: a long frame (the first after the scene loads, a
        // hitch) is integrated as the short ones it stands for, so the speed a run gathers does
        // not hang on the frame rate. One long step had given a first run a 0.4 m/s head start.
        int steps = (int)Ceil(deltaTime / Step);
        float h = deltaTime / steps;

        // A jump pops the rider off the snow in the first step; the rest of the frame is in the
        // air. (Integrated as still on the snow, each later step laid the velocity back along the
        // slope and took the jump away: no jump at all whenever a frame ran longer than Step.)
        bool onSnow = grounded;
        for (int i = 0; i < steps; ++i)
        {
            bool popping = jump && (i == 0) && onSnow && (m_crash <= 0.0f);
            v = Integrate(characters, v, onSnow, steer, tuck, popping, h);
            if (popping)
            {
                onSnow = false;
            }
        }

        if (grounded && m_inAir)
        {
            v = Land(v);
        }

        if (struck)
        {
            _ = Audio?.PlayOneShot(TreeHitSound, AudioBus.Effects, 0.9f);
        }

        if (struck || (m_crashDue && (m_crash <= 0.0f)))
        {
            v = Crash(v);
        }

        m_crashDue = false;
        NearMiss(at, v);
        characters.Get(Entity).Drive(v);
        m_driven = v;
        Face(v, deltaTime, grounded);
        Track(at, v, grounded, deltaTime);
        Snow(v, steer, grounded);
        Wind(v);
        Animate(grounded ? TurnLean(v, deltaTime) : 0.0f, tuck, !grounded, grab && !grounded,
            deltaTime);
        Look(at, v, deltaTime);
    }

    /// One step of the board's motion: on the snow, gravity along the slope, friction, a carve's
    /// scrub, drag and the carve's turn (and a jump's pop); in the air, gravity.
    private Float3 Integrate(CharacterComponentManager characters, Float3 v, bool grounded,
        float steer, bool tuck, bool jump, float d)
    {
        const float G = 9.81f;
        if (!grounded)
        {
            return new Float3(v.X, v.Y - (G * d), v.Z);
        }

        Float3 n = characters.Get(Entity).GroundNormal;

        // Keep the velocity along the ground, then add gravity's pull along it.
        float vn = Dot(v, n);
        v = new Float3(v.X - (n.X * vn), v.Y - (n.Y * vn), v.Z - (n.Z * vn));
        float gn = -G * n.Y; // gravity (0, -g, 0) along the normal
        v = new Float3(v.X - (n.X * gn * d), v.Y + ((-G - (n.Y * gn)) * d), v.Z - (n.Z * gn * d));

        // Friction and a carve's scrub (from the press into the slope) and drag, against the
        // motion.
        float speed = Length(v);
        if (speed > 0.01f)
        {
            // A carve's scrub grows with speed (the turn's sideways push), nothing at a crawl.
            float bite = (speed < m_scrubSpeed) ? (speed / m_scrubSpeed) : 1.0f;
            float grip = (m_friction + (m_carveScrub * Abs(steer) * bite)) * G * n.Y;
            float air = m_drag * (tuck ? m_tuckDrag : 1.0f) * speed * speed;
            float slow = (grip + air) * d;
            float keep = (speed > slow) ? ((speed - slow) / speed) : 0.0f;
            v *= keep;
        }

        v = Carve(v, steer * (tuck ? m_tuckTurn : 1.0f), d);
        return jump ? new Float3(v.X, v.Y + m_jumpSpeed, v.Z) : v;
    }

    private void RunRestart()
    {
        Scene? scene = Scene;
        CharacterComponentManager? characters = scene?.GetSystem<CharacterComponentManager>();
        if ((scene == null) || (characters == null) || !characters.Has(Entity))
        {
            return;
        }

        characters.Get(Entity).SetPosition(m_start);
        scene.SetLocalRotation(Entity, m_startRotation);
        m_yaw = StartYaw();
        m_fromRest = true;
        m_inAir = false;
        m_air = 0.0f;
        m_spin = 0.0f;
        m_grabbed = 0.0f;
        m_crash = 0.0f;
        m_crashDue = false;
        m_driven = new Float3(0.0f, 0.0f, 0.0f);
        m_nextGate = 0;
        m_lean = 0.0f;
        m_headingKnown = false;
        m_lookKnown = false;
    }

    /// The facing the scene started the rider with (radians; 0 faces +Z): the board turns from it,
    /// not from +Z, so the rider sets off without swinging round first.
    private float StartYaw()
    {
        Float3 forward = RotateVector(m_startRotation, new Float3(0.0f, 0.0f, 1.0f));
        return Atan2(forward.X, forward.Z);
    }

    /// Turns the velocity's ground direction by the carve, keeping its speed. A right turn (steer
    /// &gt; 0) turns the heading toward -X when going +Z: the yaw (atan2(x, z)) falls.
    private Float3 Carve(Float3 v, float steer, float d)
    {
        float flat = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if ((flat < 0.2f) || (steer == 0.0f))
        {
            return v;
        }

        float heading = Atan2(v.X, v.Z) - (steer * DegreesToRadians(m_carveRate) * d);
        return new Float3(Sin(heading) * flat, v.Y, Cos(heading) * flat);
    }

    /// The autopilot's carve: toward a point down the course line, -1..1.
    private float AutoSteer(Float3 v, Float3 at, float down)
    {
        Scene? scene = Scene;
        SplineComponentManager? splines = scene?.GetSystem<SplineComponentManager>();
        if ((splines == null) || !m_course.IsAssigned)
        {
            return 0.0f;
        }

        float length = splines.Length(m_course);
        float aim = down + m_lookAhead;
        SplineHit ahead = splines.SampleAtDistance(m_course, (aim < length) ? aim : length);
        float flat = Sqrt((v.X * v.X) + (v.Z * v.Z));
        float want = Atan2(ahead.Position.X - at.X, ahead.Position.Z - at.Z);
        float have = (flat > 0.2f) ? Atan2(v.X, v.Z) : want;
        float turn = Wrap(want - have);

        // A turn to the left (the yaw rising) is a negative steer; full lock past 35 degrees off.
        float steer = -turn / DegreesToRadians(35.0f);
        return (steer > 1.0f) ? 1.0f : ((steer < -1.0f) ? -1.0f : steer);
    }

    /// The rider's head looks at the next gate (an AimIkComponent on the board's entity), then the
    /// finish, while it lies ahead; once it is behind (the finish crossed, a gate gone by), down
    /// the way the rider is travelling instead. The point eases from one target to the next, so
    /// the head turns rather than snaps. About eye height above the snow.
    private void Look(Float3 at, Float3 v, float d)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        float flat = Sqrt((v.X * v.X) + (v.Z * v.Z));
        float dx = (flat > 0.5f) ? (v.X / flat) : Sin(m_yaw);
        float dz = (flat > 0.5f) ? (v.Z / flat) : Cos(m_yaw);
        Float3 want = new Float3(at.X + (dx * m_gazeAhead), at.Y + 0.3f, at.Z + (dz * m_gazeAhead));

        EntityHandle next = scene.FindEntityByName("Gate" + m_nextGate.ToString(
            System.Globalization.CultureInfo.InvariantCulture));
        if (!next.IsAssigned)
        {
            next = scene.FindEntityByName("Finish");
        }

        if (next.IsAssigned)
        {
            Float3 p = scene.GetWorldPosition(next);
            float tx = p.X - at.X;
            float tz = p.Z - at.Z;
            float distance = Sqrt((tx * tx) + (tz * tz));

            // Ahead: within about 60 degrees of the travel.
            if ((distance > 1.0f) && (((tx * dx) + (tz * dz)) > (0.5f * distance)))
            {
                want = new Float3(p.X, p.Y + 1.2f, p.Z);
            }
        }

        if (!m_lookKnown)
        {
            m_lookAt = want;
            m_lookKnown = true;
        }

        float ease = m_lookEase * d;
        ease = (ease < 1.0f) ? ease : 1.0f;
        m_lookAt += (want - m_lookAt) * ease;

        // IkScene.SetTarget is this engine's SetIkTarget: the world point every IK component on
        // the entity reaches for while it names no target entity.
        AimIkComponentManager? aims = scene.GetSystem<AimIkComponentManager>();
        if ((aims != null) && aims.Has(Entity))
        {
            IkScene.SetTarget(scene, Entity, m_lookAt);
        }
    }

    /// How far down the course line the rider is (m): the closest point's distance along it.
    private float Travelled(Float3 at)
    {
        SplineComponentManager? splines = Scene?.GetSystem<SplineComponentManager>();
        if ((splines == null) || !m_course.IsAssigned)
        {
            return 0.0f;
        }

        SplineHit here = splines.ClosestPoint(m_course, at);
        return here.Valid ? here.Distance : 0.0f;
    }

    /// The board's track: a mark every `trackSpacing` metres on the snow, under the board, along
    /// the heading. None in the air, nor at a crawl.
    private void Track(Float3 at, Float3 v, bool grounded, float d)
    {
        Scene? scene = Scene;
        float speed = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if ((scene == null) || !grounded || (speed < m_trackSpeed) || (m_trackMark == Guid.Empty))
        {
            m_sinceMark = m_trackSpacing; // the first mark on touching down lands at once
            return;
        }

        m_sinceMark += speed * d;
        if (m_sinceMark < m_trackSpacing)
        {
            return;
        }

        m_sinceMark = 0.0f;

        // The character's position is its capsule's centre; the board is 0.9 m below it.
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(m_trackMark,
            new Float3(at.X, at.Y - 0.9f, at.Z),
            FromYawPitchRoll(Atan2(v.X, v.Z), 0.0f, 0.0f));
    }

    /// The board's snow: spray off its edge while it carves hard and fast (the Spray child, played
    /// and stopped only on a change), and a burst of powder as it lands (the Powder child).
    private void Snow(Float3 v, float steer, bool grounded)
    {
        Scene? scene = Scene;
        ParticleEffectComponentManager? particles =
            scene?.GetSystem<ParticleEffectComponentManager>();
        if ((scene == null) || (particles == null))
        {
            return;
        }

        float speed = Sqrt((v.X * v.X) + (v.Z * v.Z));
        bool spraying = grounded && (Abs(steer) > m_sprayCarve) && (speed > m_spraySpeed);
        if (spraying != m_spraying)
        {
            EntityHandle spray = scene.FindChildByName(Entity, "Spray");
            if (spray.IsAssigned)
            {
                if (spraying)
                {
                    particles.Play(spray);
                }
                else
                {
                    particles.Stop(spray);
                }
            }

            m_spraying = spraying;
        }

        if (grounded && m_airborne)
        {
            EntityHandle powder = scene.FindChildByName(Entity, "Powder");
            if (powder.IsAssigned)
            {
                particles.Restart(powder);
            }
        }
    }

    /// The wind in the rider's ears: silent standing, rising with the speed to its loudest at
    /// `windSpeed`, and a little higher in pitch the faster it blows.
    private void Wind(Float3 v)
    {
        Scene? scene = Scene;
        AudioSceneSystem? audio = scene?.GetSystem<AudioSceneSystem>();
        if ((scene == null) || (audio == null))
        {
            return;
        }

        EntityHandle source = scene.FindChildByName(Entity, "Wind");
        if (!source.IsAssigned)
        {
            return;
        }

        float k = Length(v) / m_windSpeed;
        k = (k > 1.0f) ? 1.0f : k;
        audio.SetVolume(source, m_windVolume * k * k, 0.15f);
        audio.SetPitch(source, 0.8f + (0.5f * k), 0.15f);
    }

    /// The velocity to carry on from. The character's own step takes away whatever went into a
    /// surface; the snow under the board only turns it, though (its push is square to the motion
    /// along it). So when what was lost since the last drive went into the ground:
    /// riding (or after a hop too short to be a trick, as over a kicker's curve), the board turns
    /// its own velocity along the snow and keeps its speed; landing from real air, it keeps what
    /// lies along the snow and loses what went into it. Speed lost to anything else stays lost.
    private Float3 AlongTheSnow(CharacterComponentManager characters)
    {
        Float3 v = characters.Get(Entity).Velocity;
        if (!characters.Get(Entity).Grounded)
        {
            return v;
        }

        Float3 n = characters.Get(Entity).GroundNormal;
        Float3 lost = m_driven - v;
        float lostLength = Length(lost);
        if ((lostLength < 0.05f) || (Abs(Dot(lost, n)) < (0.8f * lostLength)))
        {
            return v;
        }

        float into = Dot(m_driven, n);
        Float3 along = m_driven - (n * into);
        float alongLength = Length(along);
        if (alongLength < 0.01f)
        {
            return v;
        }

        if (m_inAir && (m_air >= m_minAir))
        {
            return along; // a landing
        }

        return along * (Length(m_driven) / alongLength);
    }

    /// Judges a landing: the board along the path (forward or switch) is clean, a burst of speed
    /// along it; across it is a crash. Short hops (under minAir) are neither. The trick's parts
    /// are announced for the game to score. Returns the velocity the rider rides on with.
    private Float3 Land(Float3 v)
    {
        m_inAir = false;
        float air = m_air;
        float spun = m_spin;
        float grabbed = m_grabbed;
        m_air = 0.0f;
        m_spin = 0.0f;
        m_grabbed = 0.0f;

        float flat = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if ((air < m_minAir) || (flat < 1.0f))
        {
            return v;
        }

        float off = Wrap(m_yaw - Atan2(v.X, v.Z));
        if (Abs(off) > 1.5708f)
        {
            off = Wrap(off - 3.14159f); // landing switch: judged against riding backward
        }

        bool clean = Abs(off) <= DegreesToRadians(m_landTolerance);
        int halfTurns = (int)((Abs(spun) / 3.14159f) + 0.5f);
        BehaviorSystem? bus = Bus;
        bus?.Emit("TrickAir", BehaviorValue.FromInt((int)((air * 100.0f) + 0.5f)));
        bus?.Emit("TrickSpin", BehaviorValue.FromInt(halfTurns * 180));
        bus?.Emit("TrickGrab", BehaviorValue.FromInt((int)((grabbed * 100.0f) + 0.5f)));
        bus?.Emit("TrickLanded", BehaviorValue.FromInt(clean ? 1 : 0));

        if (!clean)
        {
            return Crash(v);
        }

        _ = Audio?.PlayOneShot(LandSound, AudioBus.Effects, 0.9f);
        float k = (flat + m_landBurst) / flat;
        return new Float3(v.X * k, v.Y, v.Z * k);
    }

    /// Down: most of the speed gone, the control for crashTime.
    private Float3 Crash(Float3 v)
    {
        _ = Audio?.PlayOneShot(CrashSound, AudioBus.Effects, 1.0f);
        m_crash = m_crashTime;
        Bus?.Emit("RiderCrashed", BehaviorValue.FromInt(1));
        return new Float3(v.X * m_crashKeep, v.Y, v.Z * m_crashKeep);
    }

    /// Whether the character's step took a lot of speed into something that is not the snow: a
    /// tree, a rock. (Speed the snow takes goes along its normal, and AlongTheSnow gives it back.)
    private bool HitSomething(CharacterComponentManager characters)
    {
        if (m_crash > 0.0f)
        {
            return false;
        }

        Float3 v = characters.Get(Entity).Velocity;
        float driven = Sqrt((m_driven.X * m_driven.X) + (m_driven.Z * m_driven.Z));
        float now = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if ((driven - now) < m_hitLoss)
        {
            return false;
        }

        Float3 lost = m_driven - v;
        float lostLength = Length(lost);
        if (characters.Get(Entity).Grounded
            && (Abs(Dot(lost, characters.Get(Entity).GroundNormal)) >= (0.8f * lostLength)))
        {
            return false; // into the snow, not into something on it
        }

        // Thrown upward by what it met: a slope under it, not an obstacle. A hop on a kicker's
        // curve came back down onto the steeper ramp still counted as in the air, and the ramp
        // turning it upward read as a crash into something. A tree or a rock takes the speed back
        // along the travel and pushes nothing up.
        return (v.Y - m_driven.Y) <= (0.5f * lostLength);
    }

    /// A trunk passing within reach at speed, not touched: a near miss, once for each trunk.
    private void NearMiss(Float3 at, Float3 v)
    {
        Scene? scene = Scene;
        PhysicsSceneSystem? physics = scene?.GetSystem<PhysicsSceneSystem>();
        if ((physics == null) || (m_crash > 0.0f)
            || (((v.X * v.X) + (v.Z * v.Z)) < (m_nearMissSpeed * m_nearMissSpeed)))
        {
            return;
        }

        PhysicsHit trunk = physics.NearestOverlap(at, m_nearMissReach, 1u << m_treesGroup);
        if (!trunk.Hit)
        {
            return;
        }

        Float3 p = trunk.Position;
        float dx = p.X - m_lastTrunk.X;
        float dz = p.Z - m_lastTrunk.Z;
        if (((dx * dx) + (dz * dz)) < 0.25f)
        {
            return; // this one again
        }

        m_lastTrunk = p;
        Bus?.Emit("NearMiss", BehaviorValue.FromInt(1));
    }

    private static float Wrap(float a)
    {
        while (a > 3.14159f)
        {
            a -= 6.28318f;
        }

        while (a < -3.14159f)
        {
            a += 6.28318f;
        }

        return a;
    }

    /// On the snow the rider turns to its travel (easing); in the air it holds the facing it spun
    /// to.
    private void Face(Float3 v, float d, bool grounded)
    {
        if (grounded && (((v.X * v.X) + (v.Z * v.Z)) >= 0.04f))
        {
            float turn = Wrap(Atan2(v.X, v.Z) - m_yaw);
            float ease = 8.0f * d;
            m_yaw += turn * ((ease < 1.0f) ? ease : 1.0f);
        }

        Scene?.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
    }

    /// How far the rider leans into the turn the board is making, -1 (heel) .. +1 (toe): the angle
    /// that balances the turn, atan(speed x turn rate / g), against fullLean. A right turn (the
    /// heading falling) is on the toe edge.
    private float TurnLean(Float3 v, float d)
    {
        float speed = Sqrt((v.X * v.X) + (v.Z * v.Z));
        if (speed < 1.0f)
        {
            m_headingKnown = false;
            return 0.0f;
        }

        float heading = Atan2(v.X, v.Z);
        float rate = m_headingKnown ? (Wrap(heading - m_lastHeading) / d) : 0.0f;
        m_lastHeading = heading;
        m_headingKnown = true;
        float angle = RadiansToDegrees(Atan2(speed * Abs(rate), 9.81f));
        float lean = angle / m_fullLean;
        lean = (lean > 1.0f) ? 1.0f : lean;
        return (rate < 0.0f) ? lean : -lean;
    }

    /// The graph's parameters: the lean eases toward the carve (a right turn is the toe edge).
    private void Animate(float steer, bool tuck, bool airborne, bool grab, float d)
    {
        Scene? scene = Scene;
        AnimationGraphComponentManager? graphs =
            scene?.GetSystem<AnimationGraphComponentManager>();
        EntityHandle figure = Figure();
        if ((scene == null) || (graphs == null) || !figure.IsAssigned)
        {
            return;
        }

        float ease = 6.0f * d;
        m_lean += (steer - m_lean) * ((ease < 1.0f) ? ease : 1.0f);
        graphs.SetFloat(figure, "Lean", m_lean);
        graphs.SetBool(figure, "Tuck", tuck);
        graphs.SetBool(figure, "Airborne", airborne);
        graphs.SetBool(figure, "Grab", grab);
        graphs.SetBool(figure, "Crashed", m_crash > 0.0f);
        m_airborne = airborne;
    }
}
