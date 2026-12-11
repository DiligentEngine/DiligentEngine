using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// Steps run as one: tweens of any nodes, waits, calls and other groups, one after another or
// together, repeated as a whole, calling back at the end.
//
// A GROUP RUNS ON ONE CLOCK AND EACH STEP KEEPS ITS OWN TARGET. The group is run on a node, whose
// GUI gives the time; the steps may move other nodes entirely.
//
// THE OVERRUN IS WHAT MAKES CHAINING EXACT. A step that ends mid-frame says how much of the frame
// it did not need, and the next step starts with that time rather than with the whole frame or
// with none. Without it a sequence of ten short tweens would drift by up to ten frames.
//
// A PARALLEL GROUP'S OVERRUN IS THE LEAST OF ITS STEPS', which is the time past the end of the
// step that finished LAST, since the run is not over until every step is.
//
// THE REPEAT LOOP IS GUARDED AT 64 TURNS. A group of zero-length steps repeating without end would
// otherwise spin inside one frame; the guard lets a frame's worth of runs through and leaves the
// rest for the next one.
//
// ForEachRunning IS WHAT LETS A TWEEN BE REPLACED INSIDE A GROUP. A tween started on a property
// has to find the tween already moving it even where that one is a step of a sequence, which is why
// the group reports which steps are running rather than keeping that private.
//
// A SEQUENCE'S RUNNING STEP IS THE ONE AT ITS INDEX; A PARALLEL GROUP'S IS ANY THAT IS NOT DONE.
// That difference is the whole of what the two subclasses add.

/// A step of a group that waits.
public partial class TweenWait : Action
{
    private readonly float m_seconds;
    private float m_elapsed;
    private bool m_done;

    public TweenWait(float seconds) => m_seconds = Diligent.Core.Math.Max(0.0f, seconds);

    public override bool IsDone => m_done;

    public override float CurrentProgress =>
        (m_seconds > 0.0f) ? Diligent.Core.Math.Min(1.0f, m_elapsed / m_seconds) : 1.0f;

    public override TimeSpan TotalTime => TweenDetail.SecondsSpan(m_seconds);

    public override bool CanMoveTarget => false;

    public override TimeSpan Overrun =>
        TweenDetail.SecondsSpan(Diligent.Core.Math.Max(0.0f, m_elapsed - m_seconds));

    public override void Start()
    {
        m_elapsed = 0.0f;
        m_done = false;
    }

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed)
    {
        if (m_done)
        {
            return;
        }

        m_elapsed += (float)elapsed.TotalSeconds;
        m_done = m_elapsed >= m_seconds;
    }
}

/// A step of a group that calls back, taking no time.
public partial class TweenCall : Action
{
    private readonly System.Action? m_callback;
    private float m_overrun;
    private bool m_done;

    public TweenCall(System.Action? callback) => m_callback = callback;

    public override bool IsDone => m_done;

    public override float CurrentProgress => m_done ? 1.0f : 0.0f;

    public override TimeSpan TotalTime => default;

    public override bool CanMoveTarget => false;

    public override TimeSpan Overrun => TweenDetail.SecondsSpan(m_overrun);

    public override void Start()
    {
        m_done = false;
        m_overrun = 0.0f;
    }

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed)
    {
        if (m_done)
        {
            return;
        }

        m_done = true;

        // It takes no time, so the whole frame is left for the next step.
        m_overrun = (float)elapsed.TotalSeconds;
        m_callback?.Invoke();
    }
}

public abstract partial class TweenGroup : Action
{
    protected List<Action> Steps { get; } = [];

    private int m_iterations = 1;
    private uint m_run;
    private float m_overrun;
    private bool m_done;
    private System.Action? m_onFinished;

    public int StepCount => Steps.Count;

    public override bool IsDone => m_done;

    public override float CurrentProgress => 0.0f;

    public override TimeSpan TotalTime => default;

    public override bool CanMoveTarget
    {
        get
        {
            foreach (Action step in Steps)
            {
                if (step.CanMoveTarget)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public override TimeSpan Overrun => TweenDetail.SecondsSpan(m_overrun);

    /// Adds a step.
    public TweenGroup Add(Action? step)
    {
        if (step != null)
        {
            Steps.Add(step);
        }

        return this;
    }

    public TweenGroup Wait(float seconds) => Add(new TweenWait(seconds));

    public TweenGroup Call(System.Action? callback) => Add(new TweenCall(callback));

    /// How many times it runs; a negative count runs until stopped.
    public TweenGroup Repeat(int count)
    {
        m_iterations = count;
        return this;
    }

    public TweenGroup OnFinished(System.Action? callback)
    {
        m_onFinished = callback;
        return this;
    }

    /// Calls `f(step)` for each step running now. See the file comment on replacement.
    public void ForEachRunning(ActionVisitor f)
    {
        ArgumentNullException.ThrowIfNull(f);

        foreach (Action step in Steps)
        {
            if (IsRunning(step))
            {
                f(step);
            }
        }
    }

    public override void Start()
    {
        m_run = 0;
        m_done = false;
        m_overrun = 0.0f;
        StartRun();
    }

    public override void Stop()
    {
        foreach (Action step in Steps)
        {
            step.Stop();
        }

        m_done = true;
    }

    public override void Update(TimeSpan elapsed)
    {
        float seconds = (float)elapsed.TotalSeconds;

        // Guarded at 64 turns. See the file comment.
        for (uint guard = 0; !m_done && (guard < 64); guard++)
        {
            float over = 0.0f;
            if (!Advance(seconds, ref over))
            {
                return;
            }

            m_run++;
            if ((m_iterations >= 0) && (m_run >= (uint)Diligent.Core.Math.Max(m_iterations, 1)))
            {
                m_done = true;
                m_overrun = over;
                m_onFinished?.Invoke();
                FireDone();
                return;
            }

            StartRun();
            if (over <= 0.0f)
            {
                return;
            }

            // The next run takes what this one left.
            seconds = over;
        }
    }

    protected abstract void StartRun();

    /// Runs the steps `seconds` on; true when this run has ended, with what it left over.
    protected abstract bool Advance(float seconds, ref float overrun);

    protected abstract bool IsRunning(Action step);
}

/// Steps one after another: each starts as the last ends, with the time it left.
public partial class TweenSequence : TweenGroup
{
    private int m_index;

    protected override void StartRun()
    {
        m_index = 0;
        if (Steps.Count != 0)
        {
            Steps[0].Start();
        }
    }

    protected override bool Advance(float seconds, ref float overrun)
    {
        float left = seconds;
        while (m_index < Steps.Count)
        {
            Action step = Steps[m_index];
            step.Update(TweenDetail.SecondsSpan(left));
            if (!step.IsDone)
            {
                return false;
            }

            // See the file comment: the next step starts with what this one did not need.
            left = (float)step.Overrun.TotalSeconds;
            if (++m_index < Steps.Count)
            {
                Steps[m_index].Start();
            }
        }

        overrun = left;
        return true;
    }

    protected override bool IsRunning(Action step) =>
        (m_index < Steps.Count) && ReferenceEquals(Steps[m_index], step);
}

/// Steps together: the run ends with the last of them.
public partial class TweenParallel : TweenGroup
{
    protected override void StartRun()
    {
        foreach (Action step in Steps)
        {
            step.Start();
        }
    }

    protected override bool Advance(float seconds, ref float overrun)
    {
        bool all = true;
        float least = seconds;

        foreach (Action step in Steps)
        {
            if (step.IsDone)
            {
                continue;
            }

            step.Update(TweenDetail.SecondsSpan(seconds));
            if (step.IsDone)
            {
                least = Diligent.Core.Math.Min(least, (float)step.Overrun.TotalSeconds);
            }
            else
            {
                all = false;
            }
        }

        // The time past the end of the step that ended last. See the file comment.
        overrun = least;
        return all;
    }

    protected override bool IsRunning(Action step) => !step.IsDone;
}
