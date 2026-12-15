using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Behavior;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Finish: the finish line. When the rider crosses it down the course, "RunFinished". It holds the
/// course's medal times too, and announces them at the start ("MedalGold", "MedalSilver",
/// "MedalBronze", each in hundredths of a second) for the game to judge a run by. Placed by
/// Tools/course.py at the course line's end, facing up the course, with its course's times.
public sealed class Finish : EntityBehavior
{
    private float m_heading;

    private float m_gold = 50.0f;

    private float m_silver = 56.0f;

    private float m_bronze = 64.0f;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private bool m_crossed;

    private bool m_seen;

    private float m_lastAlong;

    public Finish()
    {
        Properties.Bind("heading", () => m_heading, v => m_heading = v);
        Properties.Bind("gold", () => m_gold, v => m_gold = v);
        Properties.Bind("silver", () => m_silver, v => m_silver = v);
        Properties.Bind("bronze", () => m_bronze, v => m_bronze = v);

        // A new run: the line waits for the rider again.
        Messages.Subscribe("RunRestart", _ =>
        {
            m_crossed = false;
            m_seen = false;
        });
    }

    private BehaviorSystem? Bus => Scene?.GetSystem<BehaviorSystem>();

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_rider = scene.FindEntityByName("Rider");
        Bus?.Emit("MedalGold", BehaviorValue.FromInt((int)((m_gold * 100.0f) + 0.5f)));
        Bus?.Emit("MedalSilver", BehaviorValue.FromInt((int)((m_silver * 100.0f) + 0.5f)));
        Bus?.Emit("MedalBronze", BehaviorValue.FromInt((int)((m_bronze * 100.0f) + 0.5f)));
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (m_crossed || (scene == null) || !m_rider.IsAssigned)
        {
            return;
        }

        Float3 rider = scene.GetWorldPosition(m_rider);
        Float3 line = scene.GetWorldPosition(Entity);
        Float3 d = new Float3(rider.X - line.X, rider.Y - line.Y, rider.Z - line.Z);
        float along = (d.X * Sin(m_heading)) + (d.Z * Cos(m_heading));
        if (m_seen && (m_lastAlong < 0.0f) && (along >= 0.0f))
        {
            m_crossed = true;
            Bus?.Emit("RunFinished", BehaviorValue.FromInt(0));
        }

        m_lastAlong = along;
        m_seen = true;
    }
}
