using System;

namespace Diligent.GUI;

// The action a widget times itself with: TickAction, a function called each frame on its target's
// clock. What moves properties is the tweens', which took the place of the older engine's Move,
// Fade, Scale, Delay, Runnable and Sequence actions.

/// Called with each frame's elapsed time; false ends the action.
public delegate bool ActionTick(TimeSpan elapsed);

/// Calls a function with each frame's elapsed time on its target's clock until the function
/// returns false, or the action is stopped: a widget's own timing with nothing to animate, such as
/// a caret's blink.
public partial class TickAction : Action
{
    private readonly ActionTick? m_tick;
    private readonly bool m_asksForFrames;

    private bool m_done;

    /// A clock, with `asksForFrames` false, runs every GUI update but asks for no frames itself,
    /// as for a timer whose effects invalidate what they change.
    ///
    /// The Beef said OWNERSHIP of `tick` transfers, and deleted it with the action; a delegate is
    /// collected like anything else here.
    public TickAction(ActionTick? tick, bool asksForFrames = true)
    {
        m_tick = tick;
        m_asksForFrames = asksForFrames;
    }

    public override bool IsDone => m_done;

    public override float CurrentProgress => m_done ? 1.0f : 0.0f;

    public override TimeSpan TotalTime => default;

    public override bool AsksForFrames => m_asksForFrames;

    public override void Start() => m_done = false;

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed)
    {
        if (!m_done && ((m_tick == null) || !m_tick(elapsed)))
        {
            m_done = true;
            FireDone();
        }
    }
}
