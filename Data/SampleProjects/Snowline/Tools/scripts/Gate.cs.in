using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Gate: a slalom gate, two poles (each with its flag on a hinge) the rider passes between. When
/// the rider crosses the gate's line down the course it reports "GatePassed" (between the poles)
/// or "GateMissed" (round the outside: the game adds the penalty), with the gate's index. Placed
/// by Tools/course.py, which gives each gate its index and the course's heading at it.
///
/// The flags do not collide with the rider (a flag at its hinge's limit would stop it dead; see
/// Tools/gates.py), so the gate swings one the rider brushes past: a push along the rider's
/// motion, once each time the rider comes within reach of it. Each flag springs back to hang
/// straight (its hinge has no spring, and on an upright hinge gravity does not swing it back, so a
/// flag once brushed stayed turned, into the next run): the gate pushes it toward its rest angle,
/// damped.
public sealed class Gate : EntityBehavior
{
    private int m_index;

    private float m_halfWidth = 4.0f;

    private float m_heading;

    private float m_brushAlong = 0.9f;

    private float m_brushOut = 0.8f;

    private float m_brushIn = 0.4f;

    private float m_brushPush = 0.05f;

    private float m_flagSpring = 0.9f;

    private float m_flagDamping = 0.15f;

    private float m_flagReach = 0.3f;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private bool m_crossed;

    private bool m_seen;

    private float m_lastAlong;

    private EntityHandle m_flagLeft = EntityHandle.Invalid;

    private EntityHandle m_flagRight = EntityHandle.Invalid;

    private bool m_brushingLeft;

    private bool m_brushingRight;

    /// Each flag at rest, in its gate's frame: the way its panel points out, and its angle last
    /// frame.
    private Float3 m_restLeft;

    private Float3 m_restRight;

    private float m_angleLeft;

    private float m_angleRight;

    public Gate()
    {
        Properties.Bind("index", () => m_index, v => m_index = v);
        Properties.Bind("halfWidth", () => m_halfWidth, v => m_halfWidth = v);
        Properties.Bind("heading", () => m_heading, v => m_heading = v);
        Properties.Bind("brushAlong", () => m_brushAlong, v => m_brushAlong = v);
        Properties.Bind("brushOut", () => m_brushOut, v => m_brushOut = v);
        Properties.Bind("brushIn", () => m_brushIn, v => m_brushIn = v);
        Properties.Bind("brushPush", () => m_brushPush, v => m_brushPush = v);
        Properties.Bind("flagSpring", () => m_flagSpring, v => m_flagSpring = v);
        Properties.Bind("flagDamping", () => m_flagDamping, v => m_flagDamping = v);
        Properties.Bind("flagReach", () => m_flagReach, v => m_flagReach = v);

        // A new run: the gate waits for the rider again.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_crossed = false;
            m_seen = false;
        });
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_rider = scene.FindEntityByName("Rider");
        scene.GetSystem<BehaviorSystem>()?.Emit("GateRegistered", BehaviorValue.FromInt(m_index));

        EntityHandle gate = scene.GetFirstChild(Entity); // the GateRed or GateBlue prefab's root
        if (!gate.IsAssigned)
        {
            return;
        }

        m_flagLeft = scene.FindChildByName(gate, "FlagL");
        m_flagRight = scene.FindChildByName(gate, "FlagR");
        m_restLeft = Outward(m_flagLeft);
        m_restRight = Outward(m_flagRight);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_rider.IsAssigned)
        {
            return;
        }

        // The rider in the gate's frame: along the course, and across it (+ toward the right pole).
        Float3 rider = scene.GetWorldPosition(m_rider);
        Float3 here = scene.GetWorldPosition(Entity);
        float dx = rider.X - here.X;
        float dz = rider.Z - here.Z;
        float fx = Sin(m_heading);
        float fz = Cos(m_heading);
        float along = (dx * fx) + (dz * fz);
        float across = (dx * fz) - (dz * fx);

        m_brushingLeft = Brush(m_flagLeft, m_brushingLeft, along, -across);
        m_brushingRight = Brush(m_flagRight, m_brushingRight, along, across);
        if (deltaTime > 0.0f)
        {
            m_angleLeft = SpringBack(m_flagLeft, m_restLeft, m_angleLeft, deltaTime);
            m_angleRight = SpringBack(m_flagRight, m_restRight, m_angleRight, deltaTime);
        }

        if (m_crossed)
        {
            return;
        }

        if (m_seen && (m_lastAlong < 0.0f) && (along >= 0.0f))
        {
            m_crossed = true;
            bool between = (across >= -m_halfWidth) && (across <= m_halfWidth);
            scene.GetSystem<BehaviorSystem>()?.Emit(between ? "GatePassed" : "GateMissed",
                BehaviorValue.FromInt(m_index));
        }

        m_lastAlong = along;
        m_seen = true;
    }

    /// Swings `flag` as the rider comes within its reach (`outward`: the rider's distance across
    /// the gate toward the flag's side): once per pass, along the rider's motion. Whether in reach.
    private bool Brush(EntityHandle flag, bool wasInReach, float along, float outward)
    {
        Scene? scene = Scene;
        float fromPole = outward - m_halfWidth;
        bool inReach = (along > -m_brushAlong) && (along < m_brushAlong)
            && (fromPole > -m_brushIn) && (fromPole < m_brushOut);
        if (!inReach || wasInReach || !flag.IsAssigned || (scene == null))
        {
            return inReach;
        }

        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        if ((characters != null) && characters.Has(m_rider))
        {
            Float3 v = characters.Get(m_rider).Velocity;
            scene.GetSystem<PhysicsSceneSystem>()?.ApplyImpulse(flag,
                new Float3(v.X * m_brushPush, 0.0f, v.Z * m_brushPush));
        }

        return inReach;
    }

    /// The way a flag's panel points out from its hinge, flat, in its gate's frame (its local +X).
    private Float3 Outward(EntityHandle flag)
    {
        Scene? scene = Scene;
        if ((scene == null) || !flag.IsAssigned)
        {
            return new Float3(1.0f, 0.0f, 0.0f);
        }

        Float3 o = RotateVector(scene.GetLocalTransform(flag).Rotation,
            new Float3(1.0f, 0.0f, 0.0f));
        float flat = Sqrt((o.X * o.X) + (o.Z * o.Z));
        return (flat > 0.001f)
            ? new Float3(o.X / flat, 0.0f, o.Z / flat)
            : new Float3(1.0f, 0.0f, 0.0f);
    }

    /// Pushes a flag back toward its rest angle about its upright hinge, as a damped spring: a
    /// push at its centre along its swing, of (spring x angle + damping x its turn rate) over its
    /// reach. Returns the angle now (for the next frame's turn rate).
    private float SpringBack(EntityHandle flag, Float3 rest, float lastAngle, float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || !flag.IsAssigned)
        {
            return 0.0f;
        }

        Float3 now = Outward(flag);

        // The angle from rest about up (+ turns +X toward -Z, as a turn about +Y does).
        float angle = Atan2((rest.Z * now.X) - (rest.X * now.Z),
            (rest.X * now.X) + (rest.Z * now.Z));
        float rate = (angle - lastAngle) / deltaTime;
        float torque = -((m_flagSpring * angle) + (m_flagDamping * rate));

        // Along the swing: up x outward, the way the angle grows; into the world by the gate's
        // turn.
        Float3 swing = RotateVector(scene.GetLocalTransform(Entity).Rotation,
            new Float3(now.Z, 0.0f, -now.X));
        float push = torque * deltaTime / m_flagReach;
        scene.GetSystem<PhysicsSceneSystem>()?.ApplyImpulse(flag,
            new Float3(swing.X * push, 0.0f, swing.Z * push));
        return angle;
    }
}
