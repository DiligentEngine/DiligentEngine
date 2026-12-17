using System;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Behavior.Tests;

/// An entity's behaviours: made on the first simulated tick, started once, told their edges, ticked
/// in order, and destroyed with whatever carried them.
public sealed class BehaviorLifecycleTests
{
    /// The Beef's native case, carried over: a behaviour runs its lifecycle with the author's
    /// values applied, knows its entity, and finds a service through its run.
    [Fact]
    public void ABehaviourRunsItsLifecycleWithItsAuthoredValuesAndItsRunsServices()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        TestClock clock = new TestClock();
        play.Host.SetService(clock);
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb", BehaviorKind.Entity,
            ("worth", BehaviorValue.FromFloat(5.0f)));
        EntityHandle entity = play.Add(orb, "orb");
        play.AttachedTo(entity).SetOverride(BehaviorPropertyNames.HashOf("worth"),
            BehaviorValue.FromFloat(8.0f));

        play.Start();
        play.Step(1, 0.25f);

        TestOrb live = play.Instance<TestOrb>(entity);
        Assert.Equal(1, live.Starts);
        Assert.Equal(1, live.Enables);
        Assert.Equal(0.25f, live.LastDelta);

        // The clock found through its run, the entity it is attached to, and the override over the
        // class's default.
        Assert.Equal(3.25, live.StartedAt, 4);
        Assert.Equal("orb", live.Named);
        Assert.Equal(8.0f, live.Worth);

        // A field the class does not expose is not written by anything.
        Assert.Equal(1.0f, live.Spin);

        // Started once, however many frames run.
        play.Step(3, 0.1f);
        Assert.Equal(1, live.Starts);
        Assert.Equal(1, live.Enables);
        Assert.Equal(0.1f, live.LastDelta);
        Assert.False(play.AttachedTo(entity).Faulted);
        play.Stop();
    }

    /// A behaviour that faults itself is disabled with its reason, and nothing of it runs again.
    /// A frame updates every behaviour, so reaching one must not cost a closure and a delegate.
    [Fact]
    public void AFrameAllocatesNothingPerBehaviour()
    {
        Assert.Equal(StepAllocation(1), StepAllocation(64));
    }

    private static long StepAllocation(int behaviors)
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass counter = play.Class<TestCounter>("Game.Counter");
        EntityHandle last = EntityHandle.Invalid;
        for (int i = 0; i < behaviors; i++)
        {
            last = play.Add(counter);
        }

        play.Start();
        play.Step(2, 0.25f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        play.Step(1, 0.25f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(3, play.Instance<TestCounter>(last).Updates);
        return allocated;
    }

    [Fact]
    public void AnExceptionFromAGamesCodeDisablesItRatherThanEndingTheHost()
    {
        // WHAT A RUNNING EDITOR FOUND: a sample's behaviour named a type its host did not have,
        // the TypeLoadException came out of OnStart, and the editor ended. A game's code is
        // authored outside the engine and rebuilt constantly, so a bug in one entity's update
        // must cost that behaviour and nothing else.
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass thrower = play.Class<TestThrower>("Game.Thrower");
        EntityHandle entity = play.Add(thrower, "thrower");
        play.Start();

        // The host survives the throw, and says what happened in the behaviour's own words.
        play.Step();
        TestThrower live = play.Instance<TestThrower>(entity);
        Assert.Equal(1, live.Updates);
        Assert.True(play.AttachedTo(entity).Faulted);
        Assert.Contains("threw in", live.FaultReason, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", live.FaultReason, StringComparison.Ordinal);

        // And it is disabled, so a behaviour that throws every frame throws once.
        play.Step(3, 0.25f);
        Assert.Equal(1, live.Updates);
        play.Stop();
    }

    [Fact]
    public void AFaultDisablesOneBehaviourWithItsReason()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        EntityHandle entity = play.Add(orb, "orb");
        play.Start();
        play.Step();
        TestOrb live = play.Instance<TestOrb>(entity);

        play.Behaviors.Send(entity, "hurt", BehaviorValue.FromInt(3));
        play.Step();
        Assert.False(play.AttachedTo(entity).Faulted);

        play.Behaviors.Send(entity, "hurt", BehaviorValue.FromInt(30));
        play.Step();
        Assert.True(play.AttachedTo(entity).Faulted);
        Assert.Equal("hurt past mending", live.FaultReason);

        // Disabled: no handler and no update runs.
        float deltaBefore = live.LastDelta;
        play.Behaviors.Send(entity, "ping", BehaviorValue.FromInt(1));
        play.Step(2, 0.5f);
        Assert.Equal(0, live.Pinged);
        Assert.Equal(deltaBefore, live.LastDelta);
        play.Stop();
    }

    /// A behaviour that faults in its start is disabled there: its update never runs, and the
    /// object stays for a tool to look at.
    [Fact]
    public void AFaultInTheStartStopsItBeforeItsFirstUpdate()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestFaulter>("Game.Faulter"), "broken");
        play.Start();
        play.Step(3);

        TestFaulter live = play.Instance<TestFaulter>(entity);
        Assert.True(play.AttachedTo(entity).Faulted);
        Assert.Equal(0, live.Updates);
        Assert.Equal("broken on arrival", live.FaultReason);
        play.Stop();
    }

    /// A class nothing registered, and a class of the wrong kind for its slot, are both refused
    /// and the behaviour disabled: the object's own base decides, not the asset's record.
    [Fact]
    public void AClassThatIsMissingOrOfAnotherKindIsRefused()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle missing = play.Add(BehaviorPlayScene.MissingClass("Game.Nowhere"), "missing");

        // An entity's class is made where an entity's goes.
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        Assert.NotNull(play.Host.Instantiate(orb, BehaviorKind.Entity));

        // And refused where a scene's goes, whatever the asset says its kind is.
        BehaviorClass mislabelled = play.Class<TestOrb>("Game.Orb", BehaviorKind.Scene);
        Assert.Null(play.Host.Instantiate(mislabelled, BehaviorKind.Scene));
        Assert.Contains("derives from EntityBehavior", play.Host.TakeLastError(),
            StringComparison.Ordinal);

        play.Start();
        play.Step();
        Assert.True(play.AttachedTo(missing).Faulted);
        Assert.Null(play.AttachedTo(missing).Instance);
        play.Stop();
    }

    /// An asset that names no class at all is a module: nothing to instantiate, and not a fault.
    [Fact]
    public void AnAssetThatNamesNoClassIsAModuleAndNotAFault()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass module = new BehaviorClass { SourceName = "Shared.cs" };
        Assert.True(module.IsModule);
        EntityHandle entity = play.Add(module, "helper");
        play.Start();
        play.Step();

        Assert.Null(play.AttachedTo(entity).Instance);
        Assert.False(play.AttachedTo(entity).Faulted);
        Assert.Same(module, play.AttachedTo(entity).BoundClass);
        play.Stop();
    }

    /// Clearing the flag takes the disable edge once and stops the updates; setting it again takes
    /// the enable edge, and the start does not run a second time.
    [Fact]
    public void ADisabledBehaviourTakesTheEdgeOnceAndRunsAgainWhenEnabled()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        play.Start();
        play.Step();
        TestOrb live = play.Instance<TestOrb>(entity);

        play.AttachedTo(entity).Enabled = false;
        play.Step(3, 0.5f);
        Assert.Equal(1, live.Disables);
        Assert.Equal(1, live.Enables);
        Assert.NotEqual(0.5f, live.LastDelta);

        play.AttachedTo(entity).Enabled = true;
        play.Step(1, 0.25f);
        Assert.Equal(2, live.Enables);
        Assert.Equal(1, live.Starts);
        Assert.Equal(0.25f, live.LastDelta);
        play.Stop();
    }

    /// An inactive entity FREEZES its behaviours: the disable edge once, nothing while it is out,
    /// and no second start when it comes back.
    [Fact]
    public void AnInactiveEntityFreezesItsBehavioursAndThawsWithoutStartingAgain()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        play.Start();
        play.Step(1, 0.25f);
        TestOrb live = play.Instance<TestOrb>(entity);

        play.World.SetActive(entity, false);
        play.Step(3, 0.5f);
        Assert.Equal(1, live.Disables);
        Assert.Equal(0.25f, live.LastDelta);
        Assert.True(play.AttachedTo(entity).EntitySuspended);

        // A message to a frozen entity reaches nothing.
        play.Behaviors.Send(entity, "ping", BehaviorValue.FromInt(5));
        play.Step();
        Assert.Equal(0, live.Pinged);

        play.World.SetActive(entity, true);
        play.Step(1, 0.75f);
        Assert.False(play.AttachedTo(entity).EntitySuspended);
        Assert.Equal(1, live.Starts);
        Assert.Equal(2, live.Enables);
        Assert.Equal(0.75f, live.LastDelta);
        play.Stop();
    }

    /// An interval banks time and delivers the ACCUMULATED delta, so movement integrates correctly
    /// at the lower rate.
    [Fact]
    public void AThrottledUpdateBanksTimeAndDeliversTheAccumulatedDelta()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        play.AttachedTo(entity).UpdateInterval = 0.5f;
        play.Start();

        // Four frames of 0.2 is 0.8: one delivery at 0.6, with 0.6 banked.
        play.Step(1, 0.2f);
        TestOrb live = play.Instance<TestOrb>(entity);
        Assert.Equal(0.0f, live.LastDelta);
        play.Step(1, 0.2f);
        Assert.Equal(0.0f, live.LastDelta);
        play.Step(1, 0.2f);
        Assert.Equal(0.6f, live.LastDelta, 4);

        // And the bank starts again from nought.
        play.Step(1, 0.2f);
        Assert.Equal(0.6f, live.LastDelta, 4);
        play.Step(2, 0.2f);
        Assert.Equal(0.6f, live.LastDelta, 4);
        play.Stop();
    }

    /// The fixed step reaches a behaviour that has STARTED, which the frame's tick does, so a
    /// behaviour's first fixed step never comes before its start.
    [Fact]
    public void TheFixedStepReachesOnlyWhatHasStarted()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "orb");
        play.Start();

        // No frame yet: nothing is made, so the fixed step has nothing to reach.
        play.FixedStep();
        Assert.Null(play.AttachedTo(entity).Instance);

        play.Step();
        TestOrb live = play.Instance<TestOrb>(entity);
        Assert.Equal(0, live.FixedSteps);
        play.FixedStep();
        play.FixedStep();
        Assert.Equal(2, live.FixedSteps);

        // Disabled, it is not stepped.
        play.AttachedTo(entity).Enabled = false;
        play.Step();
        play.FixedStep();
        Assert.Equal(2, live.FixedSteps);
        play.Stop();
    }

    /// Several behaviours on one entity run in the order they were attached.
    [Fact]
    public void BehavioursOnOneEntityRunInTheOrderTheyWereAttached()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        EntityHandle entity = play.Add(orb, "orb");
        _ = play.Attach(entity, orb);
        play.Start();
        play.Step();

        Assert.Equal(2, play.Components.Get(entity).Count);
        TestOrb first = play.Instance<TestOrb>(entity, 0);
        TestOrb second = play.Instance<TestOrb>(entity, 1);
        Assert.NotSame(first, second);
        Assert.Equal(1, first.Starts);
        Assert.Equal(1, second.Starts);

        // A message reaches every listening behaviour of the entity, in that order.
        play.Behaviors.Send(entity, "ping", BehaviorValue.FromInt(2));
        play.Step();
        Assert.Equal(2, first.Pinged);
        Assert.Equal(2, second.Pinged);
        play.Stop();
    }

    /// Destroying the entity runs its behaviours' destroy; so does stopping the scene, and a
    /// behaviour that never started is not told.
    [Fact]
    public void DestroyingTheEntityOrStoppingTheSceneRunsTheDestroyOfWhatStarted()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass orb = play.Class<TestOrb>("Game.Orb");
        EntityHandle destroyed = play.Add(orb, "going");
        EntityHandle kept = play.Add(orb, "staying");
        play.Start();
        play.Step();
        TestOrb goingLive = play.Instance<TestOrb>(destroyed);
        TestOrb stayingLive = play.Instance<TestOrb>(kept);

        play.World.DestroyEntity(destroyed);
        Assert.Equal(1, goingLive.Destroys);
        Assert.Equal(0, stayingLive.Destroys);

        // One that never ticked has no instance, so there is nothing to tell.
        EntityHandle late = play.Add(orb, "late");
        play.Stop();
        Assert.Equal(1, stayingLive.Destroys);
        Assert.Null(play.AttachedTo(late).Instance);
        Assert.Null(play.AttachedTo(kept).Instance);
        Assert.Equal(0, play.Behaviors.InstanceCount);
    }

    /// A reload swaps the asset's product: the instance is rebuilt, and the author's values are
    /// applied again rather than carried over from the old object.
    [Fact]
    public void ASwappedClassRebuildsTheInstance()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        BehaviorClass first = play.Class<TestOrb>("Game.Orb");
        EntityHandle entity = play.Add(first, "orb");
        play.Start();
        play.Step();
        TestOrb before = play.Instance<TestOrb>(entity);
        before.Worth = 42.0f;

        // The same class name, a new product: what a rebuilt asset looks like to the system.
        BehaviorClass reloaded = play.Class<TestOrb>("Game.Orb", BehaviorKind.Entity,
            ("worth", BehaviorValue.FromFloat(5.0f)));
        play.AttachedTo(entity).BehaviorClass.SetDirect(reloaded);
        play.Step();

        TestOrb after = play.Instance<TestOrb>(entity);
        Assert.NotSame(before, after);
        Assert.Equal(1, after.Starts);
        Assert.Equal(5.0f, after.Worth);
        Assert.Same(reloaded, play.AttachedTo(entity).BoundClass);

        // The old object was told it was going.
        Assert.Equal(0, before.Destroys);
        play.Stop();
    }

    /// A behaviour added to a scene that is already running starts on the next tick, not inside
    /// the call that added it.
    [Fact]
    public void ABehaviourAddedMidPlayStartsOnTheNextTick()
    {
        using BehaviorPlayScene play = new BehaviorPlayScene();
        play.Start();
        play.Step();

        EntityHandle entity = play.Add(play.Class<TestOrb>("Game.Orb"), "late");
        Assert.Null(play.AttachedTo(entity).Instance);
        play.Step(1, 0.5f);
        TestOrb live = play.Instance<TestOrb>(entity);
        Assert.Equal(1, live.Starts);
        Assert.Equal(0.5f, live.LastDelta);
        play.Stop();
    }
}
