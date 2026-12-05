using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Core.Tests;

/// The fixed stepper: exact cadence, alpha, and the hitch clamp.
public class FixedStepperTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) =>
        MathF.Abs(a - b) <= tolerance;

    /// Sixty frames of a sixtieth each is sixty steps, and the leftover never grows.
    [Fact]
    public void ExactCadenceHoldsWithoutDrift()
    {
        FixedStepper stepper = new FixedStepper(1.0f / 60.0f, 4);

        uint total = 0;
        for (int i = 0; i < 60; i++)
        {
            total += stepper.Advance(1.0f / 60.0f);
        }

        // Float accumulation can defer one step to the next frame, which is why this is a range
        // rather than an equality.
        Assert.True(total >= 59 && total <= 60, $"got {total}");
        Assert.True(stepper.Alpha >= 0.0f);
        Assert.True(stepper.Alpha < 1.0f);
    }

    [Fact]
    public void SubStepFramesAccumulate()
    {
        FixedStepper half = new FixedStepper();
        half.Step = 0.02f;

        Assert.True(half.Advance(0.01f) == 0, "half a step is not a step");
        Assert.True(Near(half.Alpha, 0.5f), "but it is half way there");
        Assert.Equal(1u, half.Advance(0.01f));
        Assert.True(Near(half.Alpha, 0.0f, 0.01f));
    }

    /// A hitch is clamped, never a step storm. The excess time is DROPPED: carrying it would make
    /// the next frame longer still, which is the spiral of death.
    [Fact]
    public void AHitchIsClampedAndTheExcessIsDropped()
    {
        FixedStepper hitch = new FixedStepper(1.0f / 60.0f, 4);

        Assert.True(hitch.Advance(1.0f) == 4, "a whole second yields exactly the clamp");
        Assert.True(hitch.Alpha >= 0.0f);
        Assert.True(hitch.Alpha < 1.0f);

        // No debt carried into the next frame.
        Assert.True(hitch.Advance(1.0f / 60.0f) <= 1);
    }

    [Fact]
    public void DegenerateInputsNeitherStepNorSpin()
    {
        FixedStepper degenerate = new FixedStepper();
        Assert.True(degenerate.Advance(-1.0f) == 0, "negative time is not a thing");
        Assert.Equal(0u, degenerate.Advance(0.0f));

        degenerate.Step = 0.0f;
        Assert.True(degenerate.Alpha == 0.0f, "and no divide by zero");
        Assert.True(degenerate.Advance(1.0f) == 0, "a zero step must not spin");
    }

    /// The time scale clamps at zero and defaults to realtime: the half speed half of it, which
    /// is the stepper's side of that contract.
    [Fact]
    public void ScaledTimeYieldsProportionallyFewerSteps()
    {
        FixedStepper stepper = new FixedStepper();
        uint steps = 0;
        for (int i = 0; i < 60; i++)
        {
            steps += stepper.Advance(1.0f / 60.0f * 0.5f);
        }

        Assert.True(steps >= 29 && steps <= 30, $"got {steps}");
    }

    /// An infinite, NaN or huge delta runs at most MaxSteps and returns at once: the drain added
    /// any positive delta and went a step at a time, which never ended once the accumulator was
    /// infinite or a step fell below its precision.
    [Fact]
    public void AnInfiniteNaNOrHugeDeltaRunsAtMostTheClampAndReturns()
    {
        FixedStepper stepper = new FixedStepper(1.0f / 60.0f, 4);

        Assert.True(stepper.Advance(float.PositiveInfinity) == 0, "no time at all");
        Assert.Equal(0.0f, stepper.Accumulator);
        Assert.Equal(0u, stepper.Advance(float.NaN));
        Assert.True(stepper.Advance(1.0e9f) == 4, "a stall of decades: the step drains no more");
        Assert.True(stepper.Accumulator >= 0.0f);
        Assert.True(stepper.Accumulator < stepper.Step);

        // Ordinary deltas step as before: two and a half steps run two and keep the half.
        FixedStepper plain = new FixedStepper(0.1f, 4);
        Assert.Equal(2u, plain.Advance(0.25f));
        Assert.True(Near(plain.Alpha, 0.5f));

        // Five and a half steps due: four run, one is dropped, the half kept.
        Assert.Equal(4u, plain.Advance(0.5f));
        Assert.True(Near(plain.Alpha, 0.5f, 0.01f));
    }

    /// The per-thread current step. Beef and C# both hand out a pointer to the caller's own
    /// frame, so what this pins is that Enter and Exit nest.
    [Fact]
    public unsafe void TheCurrentStepNestsAndRestores()
    {
        Assert.True(FixedStepFrames.Current == null);

        FixedStepFrame outer = new FixedStepFrame(0, 1);
        FixedStepFrame* beforeOuter = FixedStepFrames.Enter(&outer);
        Assert.True(beforeOuter == null);
        Assert.Equal(0u, FixedStepFrames.Current->Index);

        FixedStepFrame inner = new FixedStepFrame(3, 7);
        FixedStepFrame* beforeInner = FixedStepFrames.Enter(&inner);
        Assert.Equal(3u, FixedStepFrames.Current->Index);
        Assert.Equal(7UL, FixedStepFrames.Current->FramesSinceLastStep);

        FixedStepFrames.Exit(beforeInner);
        Assert.Equal(0u, FixedStepFrames.Current->Index);

        FixedStepFrames.Exit(beforeOuter);
        Assert.True(FixedStepFrames.Current == null);
    }
}
