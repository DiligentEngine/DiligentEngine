using System;
using Xunit;

namespace Diligent.GUI.Tests;

// Actions on a SceneRoot's clock: tweens of a plain node's reflected properties (x, y, opacity), a
// sequence of them, waits and calls, a run on a node in no GUI, and a target destroyed before its
// action ends.

/// Actions on a GUI's clock: tweens of a plain node, sequences, waits, calls.
///
/// ALL SIX CASES OF THE BEEF'S ActionTests, which needed a SceneRoot, plus the TickAction and
/// manager case that EventsTests held. [ActionTests] has the base class's own cases, which need no
/// scene. The Beef's reference-count assertions have no counterpart here, since nothing is
/// reference counted; where one carried the whole point of a step, the comment says what it read.
public class TweenActionTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static TimeSpan Sec(double seconds) => SceneFixtures.Seconds(seconds);

    [Fact]
    public void ATweenMovesAPlainNodesPositionAndIsDroppedOnceDone()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = new Node();
        root.AddChild(node);

        Tween tween = node.Animate("x", "100", 1.0f, "linear");
        Assert.NotNull(tween);
        Assert.Equal(1, root.ActionManager!.Count);
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(node.Position.X, 50.0f));
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(node.Position.X, 100.0f));

        // Finished: dropped (a reflected property keeps its value).
        Assert.True(root.ActionManager.IsEmpty);
    }

    [Fact]
    public void APlainNodesOpacityIsItsReflectedOne()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = new Node();
        root.AddChild(node);

        Tween tween = node.Animate("opacity", "0", 1.0f, "linear");
        _ = tween.From("1");
        root.Context.Update(SceneFixtures.Seconds(0.25));
        Assert.True(Near(node.Alpha, 0.75f));
        root.Context.Update(SceneFixtures.Seconds(0.75));
        Assert.True(Near(node.Alpha, 0.0f));
    }

    [Fact]
    public void ACallAfterAWaitFiresOnce()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = new Node();
        root.AddChild(node);

        int calls = 0;
        TweenSequence sequence = new TweenSequence();
        _ = sequence.Wait(0.5f).Call(() => calls++);
        node.RunAction(sequence);
        root.Context.Update(SceneFixtures.Seconds(0.25));
        Assert.Equal(0, calls);
        root.Context.Update(SceneFixtures.Seconds(0.25));
        Assert.Equal(1, calls);
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.Equal(1, calls);
        Assert.True(root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void ASequenceOfMovesRunsThemInOrder()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = new Node();
        root.AddChild(node);

        TweenSequence sequence = new TweenSequence();
        Tween across = node.CreateTween("x", "100", 1.0f, "linear");
        Tween down = node.CreateTween("y", "50", 1.0f, "linear");
        _ = sequence.Add(across).Add(down);
        node.RunAction(sequence);
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Assert.True(Near(node.Position.X, 100.0f));
        Assert.True(Near(node.Position.Y, 0.0f));
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Assert.True(Near(node.Position.Y, 50.0f));
        Assert.True(root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void ARunOnANodeInNoGUIDoesNothing()
    {
        Node node = new Node();
        Tween tween = node.Animate("x", "100", 1.0f);

        // Shaped like any, inert.
        Assert.NotNull(tween);
        Assert.Null(node.ActionManager);
        Assert.True(Near(node.Position.X, 0.0f));
    }

    [Fact]
    public void OneWhoseTargetIsEndedIsDroppedNotRunOnANodeOutOfPlay()
    {
        SceneRoot root = SceneFixtures.NewScene();
        int ticks = 0;
        Node node = new Node();
        root.AddChild(node);
        TweenWait wait = new TweenWait(10.0f);
        wait.SetOnDone(action => ticks++);
        node.RunAction(wait);
        Assert.Equal(1, root.ActionManager!.Count);

        // WHERE THE BEEF DROPPED THE NODE'S LAST REFERENCE, the port disposes it: the manager
        // holds its target weakly either way, so the action goes with it rather than running on
        // over a node out of play.
        node.Dispose();
        root.Context.Update(SceneFixtures.Seconds(0.1));
        Assert.Equal(0, root.ActionManager!.Count);
        Assert.Equal(0, ticks);
    }

    [Fact]
    public void ATickActionRunsUntilItsFunctionSaysStopAndTheManagerHoldsIt()
    {
        ActionManager manager = new ActionManager();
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
        tick.Tag = 7;
        tick.Id = 42;
        tick.Stop();
        Assert.True(tick.IsDone);

        // Started. WHERE THE BEEF READ RefCount == 2 HERE, and 1 after the clear, the port has no
        // reference count: the manager simply holds the action, which Count says.
        manager.AddAction(tick);
        Assert.False(tick.IsDone);
        Assert.Equal(1, manager.Count);
        Assert.False(manager.IsEmpty);
        Assert.Same(tick, manager.GetActionByTag(7));
        Assert.Null(manager.GetActionByTag(8));
        int visited = 0;
        manager.ForEachAction(action => visited++);
        Assert.Equal(1, visited);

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

        // Done: not called again.
        tick.Update(Sec(0.25));
        Assert.Equal(3, ticks);
        Assert.Equal(1, done);
        Assert.True(System.Math.Abs(seconds - 0.75) < 1e-6);
        Assert.Equal(default, tick.TotalTime);
        Assert.Equal(default, tick.Overrun);
        Assert.True(tick.CanMoveTarget);
        Assert.Equal(42ul, tick.Id);

        manager.Clear();
        Assert.True(manager.IsEmpty);

        // One with no function is done at once.
        TickAction bare = new TickAction(null);
        manager.AddAction(bare);
        bare.Update(Sec(0.1));
        Assert.True(bare.IsDone);
    }
}
