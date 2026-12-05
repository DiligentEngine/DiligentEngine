using System;

namespace Diligent.Core;

/// The fixed timestep accumulator.
///
/// Pure: it has no clock and the caller feeds it the frame time, which is what lets a scene scale
/// its own time independently and lets a test drive it exactly.
///
/// Advance drains whole steps and CLAMPS how many it reports. The excess time is DROPPED, not
/// carried: carrying it means a frame that ran long asks for more steps next frame, which makes
/// the next frame longer still. That is the spiral of death, and dropping time is the only way
/// out of it. A simulation that falls behind runs in slow motion, which is survivable; one that
/// spirals stops responding.
[NoAlloc]
public struct FixedStepper
{
    /// Sixty hertz.
    public float Step;

    /// The hitch clamp.
    public uint MaxSteps;

    public float Accumulator;

    public FixedStepper()
    {
        Step = 1.0f / 60.0f;
        MaxSteps = 4;
        Accumulator = 0.0f;
    }

    public FixedStepper(float step, uint maxSteps)
    {
        Step = step;
        MaxSteps = maxSteps;
        Accumulator = 0.0f;
    }

    /// How many fixed steps this frame's time earns.
    public uint Advance(float deltaTime)
    {
        // A zero or negative step would loop forever on any positive time at all.
        if (Step <= 0.0f)
        {
            Accumulator = 0.0f;
            return 0;
        }

        // Negative time is not a thing, and adding it would wind the accumulator backwards. A
        // delta that is not a number of seconds (infinite, NaN) is no time at all: added, it would
        // make the accumulator infinite and the drain below never end.
        if (deltaTime > 0.0f && float.IsFinite(deltaTime))
        {
            Accumulator += deltaTime;
        }

        // More whole steps due than one call runs (a long stall, a huge delta): the excess is
        // dropped at once, keeping the fraction, rather than drained a step at a time, which never
        // ends once a step is below the accumulator's precision.
        float due = Accumulator / Step;
        if (due >= MaxSteps + 1.0f)
        {
            Accumulator -= MathF.Floor(due) * Step;

            // What is left of a huge value is no fraction worth keeping.
            if (!(Accumulator >= 0.0f && Accumulator < Step))
            {
                Accumulator = 0.0f;
            }

            return MaxSteps;
        }

        uint steps = 0;
        while (Accumulator >= Step) // at most MaxSteps + 1 times, from the guard above
        {
            Accumulator -= Step;
            steps++;
        }

        // Clamped AFTER the drain, so the time beyond the clamp is gone rather than owed.
        if (steps > MaxSteps)
        {
            steps = MaxSteps;
        }

        return steps;
    }

    /// How far into the next step the leftover time reaches, in [0, 1).
    ///
    /// The interpolation weight for anything blending fixed rate state into a variable rate
    /// frame: without it, physics at sixty hertz rendered at a hundred and forty four visibly
    /// stutters.
    public float Alpha => Step > 0.0f ? Accumulator / Step : 0.0f;
}

/// The fixed step running on this thread: which of its frame's steps it is (0 for the first) and
/// how many frames have gone by since its stepper last ran one (1 when it stepped the frame
/// before). What happens once a frame (an action pressed) belongs to the first step of a frame
/// only, and what happened in frames that ran no step belongs to the next one that does: so a
/// fixed step sees each such edge once, never twice in a frame of two steps and never not at all
/// in a frame of none.
public struct FixedStepFrame
{
    public uint Index;
    public ulong FramesSinceLastStep;

    public FixedStepFrame()
    {
        Index = 0;
        FramesSinceLastStep = 1;
    }

    public FixedStepFrame(uint index, ulong framesSinceLastStep)
    {
        Index = index;
        FramesSinceLastStep = framesSinceLastStep;
    }
}

/// The running fixed step, per thread. A step sets it around itself (Enter, then Exit with what
/// Enter returned), so a step that steps another restores it.
///
/// The pointer is the Beef's, and it is kept: the frame lives in the caller's own stack frame for
/// exactly as long as the step runs, so there is nothing to allocate and nothing to copy. A
/// caller that passes a pointer to anything shorter lived than its Exit is a defect this cannot
/// catch.
public static unsafe class FixedStepFrames
{
    [ThreadStatic]
    private static FixedStepFrame* s_current;

    /// Null outside every fixed step.
    public static FixedStepFrame* Current => s_current;

    /// Makes <paramref name="frame"/> the running step until Exit; answers the one it replaced.
    public static FixedStepFrame* Enter(FixedStepFrame* frame)
    {
        FixedStepFrame* previous = s_current;
        s_current = frame;
        return previous;
    }

    public static void Exit(FixedStepFrame* previous) => s_current = previous;
}
