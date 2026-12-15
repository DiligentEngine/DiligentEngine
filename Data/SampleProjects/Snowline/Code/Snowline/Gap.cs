using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Gap: judges a jump over a crevasse. On an entity at the crevasse's lip, facing down the course
/// (Tools/course.py; a kicker launches the rider off the edge).
///
/// Once the rider passes the lip within `reach` of it, its first touch of the snow is judged:
/// short of `shortOf` metres past the lip (in the crevasse, before its ramp up) is "GapShort",
/// which the board takes as a crash; at or past it is "GapCleared" (the distance flown, in
/// centimetres, at the touch), which the game scores. A rider who rolls in without leaving the
/// snow is short as well, once it is past the crevasse's wall. A rider flying over is judged where
/// it touches down, so the distance is the one flown.
public sealed class Gap : EntityBehavior
{
    private float m_heading;

    /// `short` is a keyword here, where it was a field name there.
    private float m_shortOf = 13.5f;

    private float m_reach = 30.0f;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private float m_lastAlong = -1000.0f;

    /// Past the lip this pass, not judged yet.
    private bool m_armed;

    /// Off the snow since the lip.
    private bool m_flew;

    public Gap()
    {
        Properties.Bind("heading", () => m_heading, v => m_heading = v);
        Properties.Bind("short", () => m_shortOf, v => m_shortOf = v);
        Properties.Bind("reach", () => m_reach, v => m_reach = v);

        // A new run: the gap waits for the rider again.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_lastAlong = -1000.0f;
            m_armed = false;
            m_flew = false;
        });
    }

    public override void OnStart() =>
        m_rider = Scene?.FindEntityByName("Rider") ?? EntityHandle.Invalid;

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || !m_rider.IsAssigned)
        {
            return;
        }

        Float3 rider = scene.GetWorldPosition(m_rider);
        Float3 lip = scene.GetWorldPosition(Entity);
        float dx = rider.X - lip.X;
        float dz = rider.Z - lip.Z;
        float along = (dx * Sin(m_heading)) + (dz * Cos(m_heading));
        float across = (dx * Cos(m_heading)) - (dz * Sin(m_heading));
        if (!m_armed && (m_lastAlong < 0.0f) && (along >= 0.0f) && (Abs(across) <= m_reach))
        {
            m_armed = true;
            m_flew = false;
        }

        m_lastAlong = along;
        if (!m_armed)
        {
            return;
        }

        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        bool grounded = (characters != null) && characters.Has(m_rider)
            && characters.Get(m_rider).Grounded;
        if (!grounded)
        {
            m_flew = true;
        }

        if (grounded && (m_flew || (along > 2.0f)))
        {
            Judge(along); // past the crevasse by now if it flew over it
        }
    }

    private void Judge(float along)
    {
        m_armed = false;
        BehaviorSystem? bus = Scene?.GetSystem<BehaviorSystem>();
        BehaviorValue flown = BehaviorValue.FromInt((int)((along * 100.0f) + 0.5f));
        bus?.Emit((along < m_shortOf) ? "GapShort" : "GapCleared", flown);
    }
}
