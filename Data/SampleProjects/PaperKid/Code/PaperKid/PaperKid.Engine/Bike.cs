using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Engine.Physics;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// Bike: the player's ride, on the Bike entity (a Character component, a kinematic capsule).
///
/// "Move": Y is throttle and brake, X steers. The bike keeps a heading and a signed speed, turns
/// the heading (harder the faster it goes, and reversed while backing up), drives the character
/// along it, and points the entity the same way.
///
/// "Throw" launches a paper along the aim: the bike's forward, biased toward the nearest delivery
/// zone in front (the soft auto aim), with an upward arc. The Level owns the paper count: each
/// throw is "PaperThrown", and the Level answers with "PapersLeft".
///
/// A crash ("Crashed", sent by an Obstacle) knocks the bike back against the way it was going and
/// leaves the steering and throttle weak for a moment; the Level takes the time penalty.
///
/// The feel: the bike leans into its turns (harder the faster it goes) and wobbles while it
/// recovers from a crash, which kicks up road dust; a throw and a crash each have their sound,
/// pitched a little at random so repeats do not sound the same, and each kicks the pad (a crash a
/// heavy jolt, a throw a flick). A cleared block bursts confetti over the rider. Near a
/// subscriber, the throw is shown before it is made: a trail of glowing dots along the path a
/// paper would take, drifting forward, and a ring spinning on the porch the throw is pulled
/// toward (the AimDot and TargetRing prefabs, spawned once and moved each frame).
public sealed class Bike : EntityBehavior
{
    private static readonly Guid PaperPrefab = new Guid("5d5d918d-3a76-4936-9d61-1a1e5ce68659");

    private static readonly Guid AimDotPrefab = new Guid("e0ebee1f-28c0-4a24-8090-3ff06152cd1a");

    private static readonly Guid TargetRingPrefab = new Guid("c094576a-46d7-494f-8d13-e06f5b01dc14");

    private static readonly Guid FxDust = new Guid("6185ce42-a510-46d6-a40d-e41575994ed7");

    private static readonly Guid FxConfetti = new Guid("4e89e281-221c-4856-90fd-fe59349a9176");

    /// Audio/Throw: the paper leaving his hand.
    private static readonly Guid ThrowSound = new Guid("e779f68f-76db-4fd2-8678-702cd84f7d2f");

    /// Audio/Crash: the bike meeting something.
    private static readonly Guid CrashSound = new Guid("6810cffc-8ec8-472f-88e8-3236d133946b");

    /// The kid's clips (Models/KidBike, from Tools/blender/kid_bike.py). Ride turns the wheels
    /// twice and the pedals once a second, 4.4 m of road, so it plays at the bike's speed over
    /// that; each throw is the same second with that arm's throw in its first half, so Ride picks
    /// up where it ends. He throws with the hand on the side the paper goes.
    private static readonly Guid RideClip = new Guid("75f42429-1839-40bf-9d68-17459bc4f31a");

    private static readonly Guid ThrowLeftClip = new Guid("62459e51-16ad-4854-bcf2-57967a4d0045");

    private static readonly Guid ThrowRightClip = new Guid("589bdd02-e1b5-4c64-87d4-2060b1738a7d");

    private const int AimDots = 14;

    /// Flight seconds between dots.
    private const float AimStep = 0.09f;

    private const float RideMetres = 4.4f;

    /// The pitch each sound is nudged by, so repeats do not sound the same.
    private static Random s_pitch = Random.FromSystemEntropy();

    private float m_maxSpeed = 11.0f;

    private float m_reverseSpeed = 3.5f;

    private float m_acceleration = 10.0f;

    private float m_braking = 22.0f;

    private float m_coastDeceleration = 5.0f;

    private float m_turnSpeedDegrees = 120.0f;

    private float m_minSteerFraction = 0.3f;

    private float m_throwSpeed = 9.0f;

    private float m_throwArc = 0.55f;

    private float m_autoAim = 0.85f;

    private float m_aimRange = 16.0f;

    private int m_zoneGroup = 2;

    private float m_crashTime = 1.5f;

    private float m_crashControl = 0.25f;

    private float m_knockback = 4.0f;

    private float m_maxLean = 14.0f;

    /// Radians; 0 faces +Z.
    private float m_heading;

    private float m_speed;

    /// -1: the Level has not said yet.
    private int m_papers = -1;

    private float m_aimX;

    private float m_aimZ = 1.0f;

    private bool m_hasTarget;

    private Float3 m_target;

    /// Seconds of weak controls left after a crash.
    private float m_recovering;

    /// Degrees, eased toward the steering.
    private float m_lean;

    private readonly List<EntityHandle> m_dots = [];

    private EntityHandle m_ring = EntityHandle.Invalid;

    /// Drives the dots' drift and the ring's spin.
    private float m_clock;

    /// The kid on his bike: the model whose clips play.
    private EntityHandle m_kid = EntityHandle.Invalid;

    /// Seconds of the Throw clip left to play.
    private float m_throwing;

    public Bike()
    {
        Properties.Bind("maxSpeed", () => m_maxSpeed, v => m_maxSpeed = v);
        Properties.Bind("reverseSpeed", () => m_reverseSpeed, v => m_reverseSpeed = v);
        Properties.Bind("acceleration", () => m_acceleration, v => m_acceleration = v);
        Properties.Bind("braking", () => m_braking, v => m_braking = v);
        Properties.Bind("coastDeceleration", () => m_coastDeceleration, v => m_coastDeceleration = v);
        Properties.Bind("turnSpeedDegrees", () => m_turnSpeedDegrees, v => m_turnSpeedDegrees = v);
        Properties.Bind("minSteerFraction", () => m_minSteerFraction, v => m_minSteerFraction = v);
        Properties.Bind("throwSpeed", () => m_throwSpeed, v => m_throwSpeed = v);
        Properties.Bind("throwArc", () => m_throwArc, v => m_throwArc = v);
        Properties.Bind("autoAim", () => m_autoAim, v => m_autoAim = v);
        Properties.Bind("aimRange", () => m_aimRange, v => m_aimRange = v);
        Properties.Bind("zoneGroup", () => m_zoneGroup, v => m_zoneGroup = v);
        Properties.Bind("crashTime", () => m_crashTime, v => m_crashTime = v);
        Properties.Bind("crashControl", () => m_crashControl, v => m_crashControl = v);
        Properties.Bind("knockback", () => m_knockback, v => m_knockback = v);
        Properties.Bind("maxLean", () => m_maxLean, v => m_maxLean = v);

        Messages.Subscribe("PapersLeft", value => m_papers = (int)value.AsInt());
        Messages.Subscribe("Crashed", Crashed);
        Messages.Subscribe("QuotaMet", _ => QuotaMet());
    }

    private RunAudio? Audio => FindService<RunAudio>();

    private RunInput? Input => FindService<RunInput>();

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_kid = scene.FindChildByName(Entity, "KidBike");
        PlayKidClip(RideClip);

        // Start facing the way the scene placed the bike.
        Float3 forward = RotateVector(scene.GetLocalTransform(Entity).Rotation,
            new Float3(0.0f, 0.0f, 1.0f));
        m_heading = Atan2(forward.X, forward.Z);

        // The throw's guides, hidden until there is a throw to show.
        PrefabSpawnSystem? prefabs = scene.GetSystem<PrefabSpawnSystem>();
        Float3 at = scene.GetLocalTransform(Entity).Position;
        for (int i = 0; i < AimDots; i++)
        {
            EntityHandle dot = prefabs?.Spawn(AimDotPrefab, at) ?? EntityHandle.Invalid;
            if (dot.IsAssigned)
            {
                scene.SetActive(dot, false);
                m_dots.Add(dot);
            }
        }

        m_ring = prefabs?.Spawn(TargetRingPrefab, at) ?? EntityHandle.Invalid;
        if (m_ring.IsAssigned)
        {
            scene.SetActive(m_ring, false);
        }
    }

    private void Crashed()
    {
        Scene? scene = Scene;
        if ((scene == null) || (m_recovering > 0.0f))
        {
            return; // still down from the last one
        }

        m_recovering = m_crashTime;

        // Bounce back against the way the bike was going: off whatever it ran into.
        m_speed = (m_speed >= 0.0f) ? -m_knockback : m_knockback;
        _ = Audio?.PlayOneShot(CrashSound, AudioBus.Effects, 1.0f, s_pitch.NextFloat(0.9f, 1.1f));
        Input?.Rumble(0.9f, 0.5f, 0.35f); // the jolt of a crash

        // Road dust off the wheels (the bike's centre is 0.9 above them).
        Float3 at = scene.GetLocalTransform(Entity).Position;
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(FxDust,
            new Float3(at.X, at.Y - 0.8f, at.Z));
        scene.GetSystem<BehaviorSystem>()?.Emit("BikeCrashed", BehaviorValue.FromInt(1));
    }

    /// The block is cleared: confetti bursts over the rider, and hangs in the slow motion after.
    private void QuotaMet()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 at = scene.GetLocalTransform(Entity).Position;
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(FxConfetti,
            new Float3(at.X, at.Y + 1.6f, at.Z));
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || (deltaTime <= 0.0f))
        {
            return;
        }

        RunInput? input = Input;
        Float2 move = input?.Value2D("Move") ?? new Float2(0.0f, 0.0f);
        if (m_recovering > 0.0f)
        {
            m_recovering -= deltaTime;
            move = new Float2(move.X * m_crashControl, move.Y * m_crashControl);
        }

        UpdateSpeed(move.Y, deltaTime);
        UpdateHeading(move.X, deltaTime);

        Float3 forward = Facing();
        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        if ((characters != null) && characters.Has(Entity))
        {
            characters.Get(Entity).Move(forward.X * m_speed, forward.Z * m_speed);
        }

        // Lean into the turn (a positive roll tips the top toward screen right from behind, the
        // way a right turn leans), eased so it settles rather than snaps; wobble while recovering.
        float authority = Clamp(Abs(m_speed) / m_maxSpeed, 0.0f, 1.0f);
        float lean = move.X * m_maxLean * authority;
        m_lean += (lean - m_lean) * Clamp(8.0f * deltaTime, 0.0f, 1.0f);
        float wobble = (m_recovering > 0.0f)
            ? Sin(m_recovering * 24.0f) * 9.0f * (m_recovering / m_crashTime)
            : 0.0f;
        scene.SetLocalRotation(Entity,
            FromYawPitchRoll(m_heading, 0.0f, DegreesToRadians(m_lean + wobble)));

        m_clock += deltaTime;
        if (m_papers == 0)
        {
            HideGuides();
        }
        else
        {
            ComputeAim();
            PlaceGuides();
            if (((input != null) && input.WasPressed("Throw")) && ThrowPaper())
            {
                StartThrowClip();
                _ = Audio?.PlayOneShot(ThrowSound, AudioBus.Effects, 0.8f,
                    s_pitch.NextFloat(0.9f, 1.15f));
                input.Rumble(0.0f, 0.25f, 0.05f); // the flick of a throw
                scene.GetSystem<BehaviorSystem>()?.Emit("PaperThrown", BehaviorValue.FromInt(1));
            }
        }

        AnimateKid(deltaTime);
    }

    /// The kid pedals as fast as the bike goes (and stops pedalling when it stops); a throw plays
    /// at least at walking pace, so it is seen even from a standstill.
    private void AnimateKid(float deltaTime)
    {
        SkeletalAnimationComponentManager? animators = KidAnimators();
        if (animators == null)
        {
            return;
        }

        float pace = Abs(m_speed) / RideMetres;
        if (m_throwing > 0.0f)
        {
            if (pace < 1.0f)
            {
                pace = 1.0f;
            }

            m_throwing -= deltaTime * pace;
            if (m_throwing <= 0.0f)
            {
                PlayKidClip(RideClip);
            }
        }

        animators.Get(m_kid).Speed = pace;
    }

    private void StartThrowClip()
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_kid.IsAssigned)
        {
            return;
        }

        // Which side of the bike the paper goes: the porch it is aimed at, else the aim. The
        // bike's +X is the kid's left (it turns by m_heading about +Y, which takes +X to
        // (cos, 0, -sin)). Straight ahead, he throws right handed.
        float toX = m_aimX;
        float toZ = m_aimZ;
        if (m_hasTarget)
        {
            Float3 at = scene.GetWorldPosition(Entity);
            toX = m_target.X - at.X;
            toZ = m_target.Z - at.Z;
        }

        float across = (toX * Cos(m_heading)) - (toZ * Sin(m_heading));
        PlayKidClip((across > 0.05f) ? ThrowLeftClip : ThrowRightClip);
        m_throwing = 1.0f;
    }

    private void PlayKidClip(Guid clip)
    {
        SkeletalAnimationComponentManager? animators = KidAnimators();
        if ((animators == null) || (clip == Guid.Empty))
        {
            return;
        }

        animators.SetClip(m_kid, clip);
        animators.Play(m_kid);
    }

    private SkeletalAnimationComponentManager? KidAnimators()
    {
        if (!m_kid.IsAssigned)
        {
            return null;
        }

        SkeletalAnimationComponentManager? animators =
            Scene?.GetSystem<SkeletalAnimationComponentManager>();
        return ((animators != null) && animators.Has(m_kid)) ? animators : null;
    }

    private Float3 Facing() => new Float3(Sin(m_heading), 0.0f, Cos(m_heading));

    private void UpdateSpeed(float throttle, float deltaTime)
    {
        if (throttle > 0.0f)
        {
            m_speed += throttle * ((m_speed < 0.0f) ? m_braking : m_acceleration) * deltaTime;
        }
        else if (throttle < 0.0f)
        {
            m_speed += throttle * ((m_speed > 0.0f) ? m_braking : m_acceleration) * deltaTime;
        }
        else if (m_speed > 0.0f)
        {
            m_speed -= m_coastDeceleration * deltaTime;
            if (m_speed < 0.0f)
            {
                m_speed = 0.0f;
            }
        }
        else if (m_speed < 0.0f)
        {
            m_speed += m_coastDeceleration * deltaTime;
            if (m_speed > 0.0f)
            {
                m_speed = 0.0f;
            }
        }

        m_speed = Clamp(m_speed, -m_reverseSpeed, m_maxSpeed);
    }

    /// A positive yaw turns +Z toward +X, which is screen left from behind: right steer lowers it.
    private void UpdateHeading(float steer, float deltaTime)
    {
        if ((steer == 0.0f) || (m_speed == 0.0f))
        {
            return;
        }

        float authority = Clamp(Abs(m_speed) / m_maxSpeed, m_minSteerFraction, 1.0f);
        float direction = (m_speed >= 0.0f) ? 1.0f : -1.0f;
        m_heading -= steer * direction * DegreesToRadians(m_turnSpeedDegrees) * authority
            * deltaTime;
    }

    /// The throw's horizontal aim: forward, pulled toward the nearest zone in front.
    private void ComputeAim()
    {
        Scene? scene = Scene;
        PhysicsSceneSystem? physics = scene?.GetSystem<PhysicsSceneSystem>();
        if ((scene == null) || (physics == null))
        {
            return;
        }

        Float3 position = scene.GetWorldPosition(Entity);
        Float3 facing = Facing();
        float aimX = facing.X;
        float aimZ = facing.Z;
        m_hasTarget = false;

        List<EntityHandle> zones = [];
        physics.OverlapSphere(position, m_aimRange, zones, 1u << m_zoneGroup);
        float best = (m_aimRange * m_aimRange) + 1.0f;
        for (int i = 0; i < zones.Count; i++)
        {
            Float3 zone = scene.GetWorldPosition(zones[i]);
            float dx = zone.X - position.X;
            float dz = zone.Z - position.Z;
            float distanceSquared = (dx * dx) + (dz * dz);
            if (distanceSquared < 0.0001f)
            {
                continue;
            }

            float length = Sqrt(distanceSquared);
            if (((((dx / length) * facing.X) + ((dz / length) * facing.Z)) > 0.1f)
                && (distanceSquared < best))
            {
                best = distanceSquared;
                aimX = facing.X + (((dx / length) - facing.X) * m_autoAim);
                aimZ = facing.Z + (((dz / length) - facing.Z) * m_autoAim);
                m_hasTarget = true;
                m_target = zone;
            }
        }

        float aimLength = Sqrt((aimX * aimX) + (aimZ * aimZ));
        m_aimX = aimX / aimLength;
        m_aimZ = aimZ / aimLength;
    }

    private Float3 LaunchPoint()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return new Float3(0.0f, 0.0f, 0.0f);
        }

        Float3 position = scene.GetWorldPosition(Entity);
        Float3 facing = Facing();

        // Above the rider's head, so the paper never meets the bike's own capsule on the way out.
        return new Float3(position.X + (facing.X * 0.6f), position.Y + 1.6f,
            position.Z + (facing.Z * 0.6f));
    }

    /// The paper's launch velocity: along the aim at the throw speed, plus the bike's own speed.
    /// With a zone locked, the ground part leans (by autoAim) toward the velocity that lands the
    /// paper on the zone in its flight time, so the soft auto aim corrects the range as well as
    /// the direction and a throw at a marked porch from a moving bike usually lands.
    private Float3 LaunchVelocity()
    {
        float magnitude = Sqrt(1.0f + (m_throwArc * m_throwArc));
        Float3 carry = Facing() * m_speed;
        float vx = (m_aimX / magnitude * m_throwSpeed) + carry.X;
        float vy = m_throwArc / magnitude * m_throwSpeed;
        float vz = (m_aimZ / magnitude * m_throwSpeed) + carry.Z;

        PhysicsSceneSystem? physics = Scene?.GetSystem<PhysicsSceneSystem>();
        if (m_hasTarget && (physics != null))
        {
            Float3 from = LaunchPoint();
            float gravity = -physics.Gravity.Y;
            float drop = from.Y - (m_target.Y + 0.4f);
            float flight = (vy + Sqrt((vy * vy) + (2.0f * gravity * drop))) / gravity;
            if (flight > 0.05f)
            {
                vx += (((m_target.X - from.X) / flight) - vx) * m_autoAim;
                vz += (((m_target.Z - from.Z) / flight) - vz) * m_autoAim;
            }
        }

        return new Float3(vx, vy, vz);
    }

    /// The throw's path, under the scene's gravity: a dot every AimStep seconds of flight, the row
    /// drifting forward one step each half second and shrinking toward its end, stopped where the
    /// path meets the ground. The ring sits on the zone the throw is pulled toward. Both show only
    /// while a subscriber is in reach, so the road stays clear between houses.
    private void PlaceGuides()
    {
        Scene? scene = Scene;
        PhysicsSceneSystem? physics = scene?.GetSystem<PhysicsSceneSystem>();
        if ((scene == null) || (physics == null))
        {
            return;
        }

        if (!m_hasTarget)
        {
            HideGuides();
            return;
        }

        Float3 from = LaunchPoint();
        Float3 velocity = LaunchVelocity();
        float gravity = physics.Gravity.Y;
        float drift = (m_clock * 2.0f) - (int)(m_clock * 2.0f);
        bool landed = false;
        for (int i = 0; i < m_dots.Count; i++)
        {
            float t = AimStep * (i + drift + 0.5f);
            float y = from.Y + (velocity.Y * t) + (0.5f * gravity * t * t);
            if (landed || (y < 0.0f))
            {
                landed = true;
                scene.SetActive(m_dots[i], false);
                continue;
            }

            scene.SetActive(m_dots[i], true);
            scene.SetLocalPosition(m_dots[i],
                new Float3(from.X + (velocity.X * t), y, from.Z + (velocity.Z * t)));
            float size = 1.0f - (0.45f * ((float)i / m_dots.Count));
            scene.SetLocalScale(m_dots[i], new Float3(size, size, size));
        }

        if (!m_ring.IsAssigned)
        {
            return;
        }

        scene.SetActive(m_ring, true);
        scene.SetLocalPosition(m_ring, new Float3(m_target.X, 0.02f, m_target.Z));
        scene.SetLocalRotation(m_ring,
            FromYawPitchRoll(DegreesToRadians(m_clock * 70.0f), 0.0f, 0.0f));
        float pulse = 1.0f + (0.08f * Sin(m_clock * 6.0f));
        scene.SetLocalScale(m_ring, new Float3(pulse, 1.0f, pulse));
    }

    private void HideGuides()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        for (int i = 0; i < m_dots.Count; i++)
        {
            scene.SetActive(m_dots[i], false);
        }

        if (m_ring.IsAssigned)
        {
            scene.SetActive(m_ring, false);
        }
    }

    private bool ThrowPaper()
    {
        Scene? scene = Scene;
        PhysicsSceneSystem? physics = scene?.GetSystem<PhysicsSceneSystem>();
        if ((scene == null) || (physics == null))
        {
            return false;
        }

        EntityHandle paper = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(PaperPrefab, LaunchPoint())
            ?? EntityHandle.Invalid;
        if (!paper.IsAssigned)
        {
            return false;
        }

        // An impulse is mass times the change in speed; the paper's mass is its rigid body's.
        RigidBodyComponentManager? bodies = scene.GetSystem<RigidBodyComponentManager>();
        float mass = ((bodies != null) && bodies.Has(paper)) ? bodies.Get(paper).Mass : 1.0f;
        if (mass <= 0.0f)
        {
            mass = 1.0f;
        }

        physics.ApplyImpulse(paper, LaunchVelocity() * mass);
        return true;
    }
}
