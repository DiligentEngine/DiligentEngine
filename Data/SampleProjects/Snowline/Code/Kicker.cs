using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Kicker: launches the rider off the lip. On the kicker's entity, whose origin is where its ramp
/// comes out of the snow and whose +Z runs up the ramp (Tools/course.py, blender/props.py).
///
/// The ramp is solid to the rider, but a character's contacts over a curve at speed are uneven:
/// one run left the lip at 16 m/s, the next hopped on the curve, lost half its speed and barely
/// left the snow. So the kicker sets the launch itself: it notes the rider's speed as it reaches
/// the foot, and when the rider crosses the lip within the kicker's width it announces the launch
/// to the board ("KickerLaunch", the speed in cm/s, after "KickerAngle", the lip's angle above
/// level in tenths of a degree): the entry speed less what the climb takes (v^2 = v0^2 - 2 g h),
/// off the lip's angle.
public sealed class Kicker : EntityBehavior
{
    private float m_run = 3.88f;

    private float m_lipHeight = 1.4f;

    private float m_lipAngle = 29.0f;

    private float m_width = 5.0f;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private float m_lastAlong = -1000.0f;

    /// The rider's speed at the foot this pass; -1 for none.
    private float m_entrySpeed = -1.0f;

    public Kicker()
    {
        Properties.Bind("run", () => m_run, v => m_run = v);
        Properties.Bind("lipHeight", () => m_lipHeight, v => m_lipHeight = v);
        Properties.Bind("lipAngle", () => m_lipAngle, v => m_lipAngle = v);
        Properties.Bind("width", () => m_width, v => m_width = v);

        // A new run: the kicker waits for the rider again.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_lastAlong = -1000.0f;
            m_entrySpeed = -1.0f;
        });
    }

    public override void OnStart() =>
        m_rider = Scene?.FindEntityByName("Rider") ?? EntityHandle.Invalid;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        CharacterComponentManager? characters = scene?.GetSystem<CharacterComponentManager>();
        if ((scene == null) || (characters == null) || !m_rider.IsAssigned)
        {
            return;
        }

        // The rider in the kicker's frame: along its ramp (level), across it.
        Float3 forward = RotateVector(scene.GetLocalTransform(Entity).Rotation,
            new Float3(0.0f, 0.0f, 1.0f));
        float flat = Sqrt((forward.X * forward.X) + (forward.Z * forward.Z));
        float fx = forward.X / flat;
        float fz = forward.Z / flat;
        Float3 rider = scene.GetWorldPosition(m_rider);
        Float3 here = scene.GetWorldPosition(Entity);
        float dx = rider.X - here.X;
        float dz = rider.Z - here.Z;
        float along = (dx * fx) + (dz * fz);
        float across = (dx * fz) - (dz * fx);
        bool within = Abs(across) <= (m_width * 0.5f);

        if (within && (m_lastAlong < 0.0f) && (along >= 0.0f) && characters.Has(m_rider))
        {
            m_entrySpeed = Length(characters.Get(m_rider).Velocity);
        }

        float lip = m_run * flat; // the lip's distance along, level
        if (within && (m_entrySpeed > 0.0f) && (m_lastAlong < lip) && (along >= lip))
        {
            float squared = (m_entrySpeed * m_entrySpeed) - (2.0f * 9.81f * m_lipHeight);
            float speed = (squared > 1.0f) ? Sqrt(squared) : 1.0f;

            // The lip's angle above level: its angle on the ramp less how far the kicker tips down
            // the slope it stands on.
            float tilt = RadiansToDegrees(Atan2(-forward.Y, flat));
            BehaviorSystem? bus = scene.GetSystem<BehaviorSystem>();
            bus?.Emit("KickerAngle",
                BehaviorValue.FromInt((int)(((m_lipAngle - tilt) * 10.0f) + 0.5f)));
            bus?.Emit("KickerLaunch", BehaviorValue.FromInt((int)((speed * 100.0f) + 0.5f)));
            m_entrySpeed = -1.0f;
        }

        if (along > (lip + 2.0f))
        {
            m_entrySpeed = -1.0f; // past the kicker (round its side): this pass is over
        }

        m_lastAlong = along;
    }
}
