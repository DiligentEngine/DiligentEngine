namespace Diligent.GUI.Tests;

using System;
using Xunit;
using Action = Diligent.GUI.Action;

/// An action with nothing of its own, to exercise what the base class does: the target hook, the
/// done callback, and the overridable answers.
internal sealed class ProbeAction : Action
{
    public int TargetChanges { get; set; }

    public bool Started { get; set; }

    public bool Stopped { get; set; }

    public override bool IsDone => Stopped;

    public override float CurrentProgress => 0.25f;

    public override TimeSpan TotalTime => TimeSpan.FromSeconds(2.0);

    public override bool CanMoveTarget => false;

    public override bool AsksForFrames => false;

    public override TimeSpan Overrun => TimeSpan.FromSeconds(0.5);

    public override void Start() => Started = true;

    public override void Stop() => Stopped = true;

    public override void Update(TimeSpan elapsed)
    {
    }

    /// FireDone is protected, so a caller outside the class needs this to reach it.
    public void Finish() => FireDone();

    protected override void OnTargetChange() => TargetChanges++;
}

/// Actions on a GUI's clock: TickAction's lifecycle, and the base class's target, tag, id, done
/// callback and weak hold.
///
/// NOT THE BEEF'S CASES. All six of its ActionTests cases tween a plain node through a SceneRoot,
/// and its one TickAction case, in EventsTests, builds one too; those seven are ported now, in
/// TweenActionTests. Three of the Beef's TickAction assertions had no counterpart at all: they read
/// RefCount, which the collector removed.
///
/// THE MANAGER ITSELF HAS LANDED since this was written, with Node's third stage, and has its own
/// suite in ActionManagerTests. What waits on the root is the SCENE those seven cases build, not
/// the manager.
public class ActionTests
{
    private static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);

    [Fact]
    public void ATickActionRunsUntilItsFunctionSaysStop()
    {
        int ticks = 0;
        double seconds = 0.0;
        int done = 0;

        TickAction tick = new TickAction(elapsed =>
        {
            ticks++;
            seconds += elapsed.TotalSeconds;
            return ticks < 3;
        });
        tick.SetOnDone(action => done++);

        tick.Update(Sec(0.25));
        tick.Update(Sec(0.25));
        Assert.False(tick.IsDone);
        Assert.Equal(0, done);
        Assert.Equal(0.0f, tick.CurrentProgress);

        // Its function says stop.
        tick.Update(Sec(0.25));
        Assert.True(tick.IsDone);
        Assert.Equal(1, done);
        Assert.Equal(1.0f, tick.CurrentProgress);

        // Done: not called again, and the callback fires once only.
        tick.Update(Sec(0.25));
        Assert.Equal(3, ticks);
        Assert.Equal(1, done);
        Assert.True(Math.Abs(seconds - 0.75) < 1.0e-6);

        Assert.Equal(default, tick.TotalTime);
        Assert.Equal(default, tick.Overrun);
        Assert.True(tick.CanMoveTarget);
    }

    [Fact]
    public void StopEndsItAndStartTakesItBack()
    {
        int ticks = 0;
        TickAction tick = new TickAction(elapsed =>
        {
            ticks++;
            return true;
        });

        tick.Stop();
        Assert.True(tick.IsDone);

        // Stopped, its function is not called again.
        tick.Update(Sec(0.1));
        Assert.Equal(0, ticks);

        // Started, it runs once more. This is what the manager does when it takes an action on.
        tick.Start();
        Assert.False(tick.IsDone);
        tick.Update(Sec(0.1));
        Assert.Equal(1, ticks);
    }

    [Fact]
    public void OneWithNoFunctionIsDoneAtOnce()
    {
        int done = 0;
        TickAction bare = new TickAction(null);
        bare.SetOnDone(action => done++);

        Assert.False(bare.IsDone);
        bare.Update(Sec(0.1));
        Assert.True(bare.IsDone);
        Assert.Equal(1, done);
    }

    [Fact]
    public void AClockAsksForNoFramesOfItsOwn()
    {
        Assert.True(new TickAction(elapsed => true).AsksForFrames);
        Assert.False(new TickAction(elapsed => true, false).AsksForFrames);

        // Either way it still runs, which is the point: a clock keeps time without a frame.
        int ticks = 0;
        TickAction clock = new TickAction(
            elapsed =>
            {
                ticks++;
                return true;
            },
            false);
        clock.Update(Sec(0.1));
        Assert.Equal(1, ticks);
    }

    [Fact]
    public void AnIdAndATagAreKeptAndTheTargetHookFires()
    {
        ProbeAction probe = new ProbeAction
        {
            Id = 42,
            Tag = 7,
        };
        Assert.Equal(42u, probe.Id);
        Assert.Equal(7u, probe.Tag);
        Assert.Equal(0, probe.TargetChanges);

        // Setting the target calls the hook, every time, including back to null.
        probe.Target = null;
        Assert.Equal(1, probe.TargetChanges);
        probe.Target = null;
        Assert.Equal(2, probe.TargetChanges);
    }

    [Fact]
    public void TheDoneCallbackIsTheLastOneSetAndMayBeCleared()
    {
        ProbeAction probe = new ProbeAction();
        int first = 0;
        int second = 0;

        probe.SetOnDone(action => first++);
        probe.Finish();
        Assert.Equal(1, first);

        // The Beef deleted the callback it held when a new one was set; here the old one is simply
        // let go of, and either way only the latest runs.
        probe.SetOnDone(action => second++);
        probe.Finish();
        Assert.Equal(1, first);
        Assert.Equal(1, second);

        // Cleared, finishing does nothing rather than throwing.
        probe.SetOnDone(null);
        probe.Finish();
        Assert.Equal(1, second);

        // The callback is handed the action that finished.
        Action? got = null;
        probe.SetOnDone(action => got = action);
        probe.Finish();
        Assert.Same(probe, got);
    }

    [Fact]
    public void WithNoWeakHoldResolveTargetIsTheTargetAndWithOneItIsTheResolversAnswer()
    {
        ProbeAction probe = new ProbeAction();

        // No hold: the plain target, which is null here because a Node cannot be made yet.
        Assert.Null(probe.ResolveTarget());

        // A hold whose resolver says the node is gone.
        int asked = 0;
        probe.SetWeakTarget(new Action.WeakTarget(null, 3, 9, weak =>
        {
            asked++;
            Assert.Equal(3u, weak.Slot);
            Assert.Equal(9u, weak.Generation);
            return null;
        }));

        Assert.Null(probe.ResolveTarget());
        Assert.Equal(1, asked);

        // The hold is asked each time, not cached: a node can go between frames.
        Assert.Null(probe.ResolveTarget());
        Assert.Equal(2, asked);

        // Replacing the hold with an empty one goes back to the plain target. The Beef released a
        // reference on the old table here; the collector does that.
        probe.SetWeakTarget(new Action.WeakTarget());
        Assert.Null(probe.ResolveTarget());
        Assert.Equal(2, asked);
    }

    [Fact]
    public void TheBaseAnswersAreOverridableAndTickActionTakesTheDefaults()
    {
        ProbeAction probe = new ProbeAction();
        Assert.False(probe.CanMoveTarget);
        Assert.False(probe.AsksForFrames);
        Assert.Equal(Sec(0.5), probe.Overrun);
        Assert.Equal(Sec(2.0), probe.TotalTime);
        Assert.Equal(0.25f, probe.CurrentProgress);

        // TickAction leaves CanMoveTarget and Overrun as the base has them: it animates nothing,
        // so it cannot move its target in the sense the manager cares about, yet it says true,
        // which is the Beef's answer and the safe one.
        TickAction tick = new TickAction(elapsed => true);
        Assert.True(tick.CanMoveTarget);
        Assert.Equal(default, tick.Overrun);
    }
}
