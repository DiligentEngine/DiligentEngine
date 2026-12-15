using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Physics;
using Diligent.Engine.Spline;
using Diligent.Scenes;

/// Ghost: a medal's ghost rider. It rides the course line at the pace that crosses the finish at
/// its medal's time, so a rider racing it knows where that medal stands. On the ghost's entity,
/// which follows the line (a path follow on the Course spline); its first child is the rider
/// model, tinted and see through. Placed by Tools/course.py, one per medal.
///
/// Its time comes from the finish line ("MedalGold", "MedalSilver", "MedalBronze", in hundredths).
/// The pace eases in over `rampSeconds`, as a rider gathers speed off the start, then holds: the
/// distance at time t is v t^2 / 2r while ramping, then v (t - r/2), and v is chosen so that the
/// distance reaches `finishDistance` at the medal's time. It sets off with the rider
/// ("RunStarted"), and a new run ("RunRestart") starts it over.
public sealed class Ghost : EntityBehavior
{
    private int m_medal;

    private float m_finishDistance;

    private float m_rampSeconds = 3.0f;

    /// The medal's time.
    private float m_seconds;

    /// Run time.
    private float m_time;

    /// The rider has set off.
    private bool m_started;

    private EntityHandle m_model = EntityHandle.Invalid;

    public Ghost()
    {
        Properties.Bind("medal", () => m_medal, v => m_medal = v);
        Properties.Bind("finishDistance", () => m_finishDistance, v => m_finishDistance = v);
        Properties.Bind("rampSeconds", () => m_rampSeconds, v => m_rampSeconds = v);

        Messages.Subscribe("MedalGold", value => Take(0, (int)value.AsInt()));
        Messages.Subscribe("MedalSilver", value => Take(1, (int)value.AsInt()));
        Messages.Subscribe("MedalBronze", value => Take(2, (int)value.AsInt()));
        Messages.Subscribe("RunStarted", _ => m_started = true);

        // A new run: back to the top, off again.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_time = 0.0f;
            PathFollowComponentManager? follows = Follows();
            if (follows != null)
            {
                ref PathFollowComponent follow = ref follows.Get(Entity);
                follow.Distance = 0.0f;
                follow.Speed = 0.0f;
                follow.Playing = true;
            }
        });
    }

    public override void OnStart() =>
        m_model = Scene?.GetFirstChild(Entity) ?? EntityHandle.Invalid;

    public override void OnUpdate(float deltaTime)
    {
        PathFollowComponentManager? follows = Follows();
        if ((m_seconds <= 0.0f) || !m_started || (follows == null))
        {
            return;
        }

        m_time += deltaTime;
        float cruise = m_finishDistance / (m_seconds - (m_rampSeconds * 0.5f));
        follows.Get(Entity).Speed = (m_time < m_rampSeconds)
            ? (cruise * m_time / m_rampSeconds)
            : cruise;
        Settle();
    }

    private PathFollowComponentManager? Follows()
    {
        PathFollowComponentManager? follows = Scene?.GetSystem<PathFollowComponentManager>();
        return ((follows != null) && follows.Has(Entity)) ? follows : null;
    }

    private void Take(int which, int hundredths)
    {
        if (which == m_medal)
        {
            m_seconds = hundredths / 100.0f;
        }
    }

    /// The line is a smooth curve through points on the snow, so between them it can run above or
    /// below it: the model sits on the snow found under the line, not on the line.
    private void Settle()
    {
        Scene? scene = Scene;
        PhysicsSceneSystem? physics = scene?.GetSystem<PhysicsSceneSystem>();
        if ((scene == null) || (physics == null) || !m_model.IsAssigned)
        {
            return;
        }

        Float3 at = scene.GetWorldPosition(Entity);
        PhysicsHit hit = physics.RayCast(new Float3(at.X, at.Y + 4.0f, at.Z),
            new Float3(0.0f, -1.0f, 0.0f), 10.0f, 1);
        float y = hit.Hit ? (hit.Position.Y - at.Y) : 0.0f;
        scene.SetLocalPosition(m_model, new Float3(0.0f, y, 0.0f));
    }
}
