using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Run.Tests;

/// A run's services (owned, borrowed, replaced, per session), its sessions and their hooks, its id
/// never reused, and the registry announcing each transition once to every listener, clearing the
/// focus with a destroyed run, and letting a late listener catch up.
///
/// The Beef logged a service's DESTRUCTOR to pin when an owned one went. C# has none, so an owned
/// service is disposed by the run and logs that: the same moment, stated by the same line.
///
/// Not in a parallel collection: the log is one list, as the Beef's static was.
[Collection("Runs")]
public class RunTests
{
    /// What happened, in order, across services and listeners.
    private static readonly List<string> Log = [];

    private static void Note(string line) => Log.Add(line);

    /// The log matches, and is cleared either way.
    private static void AssertLogged(params string[] expected)
    {
        string[] actual = Log.ToArray();
        Log.Clear();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ServicesByTypeOwnedDisposedLastFirstBorrowedLeftAloneASecondOfATypeReplaces()
    {
        Log.Clear();

        Plain borrowed = new Plain();
        {
            using TestRun run = new TestRun("Game 1");
            _ = run.Add(new First());
            _ = run.Add(new Second());
            Assert.Same(borrowed, run.Register(borrowed));
            Assert.True(run.Has<First>());
            Assert.Equal(7, run.Get<Plain>()!.Value);
            Assert.Same(borrowed, RunServices.Get<Plain>(run)); // through IRun too
            Assert.Null(run.Get<Session>());

            _ = run.Add(new First()); // replaces: the old one goes now
            AssertLogged("~first");

            run.Remove<Plain>();
            Assert.False(run.Has<Plain>());
        }

        // Reverse order of registration: the replacement First was registered after Second.
        AssertLogged("~first", "~second");
        Assert.Equal(7, borrowed.Value);
    }

    [Fact]
    public void ServicesStepWithTheRunsFrameInOrderOfRegistrationAndOneIsRemovedByItsType()
    {
        Log.Clear();

        {
            using TestRun run = new TestRun("Game 1");
            _ = run.Add(new First());
            _ = run.Register(new Plain()); // no hooks: not stepped
            _ = run.Add(new Second());

            run.UpdateServices(0.5f);
            AssertLogged("first update 0.5", "second update 0.5");

            run.RemoveService(typeof(First));
            AssertLogged("~first");
            Assert.False(run.Has<First>());

            run.UpdateServices(0.25f);
            AssertLogged("second update 0.25");
        }

        AssertLogged("~second");
    }

    [Fact]
    public void SessionsStartPauseOncePerChangeStopWithHooksLastFirstAndPerSessionServicesGo()
    {
        Log.Clear();

        TestRun run = new TestRun("Game 1");
        _ = run.Add(new First());
        _ = run.AddForSession(new Session());
        _ = run.Add(new Second());

        Assert.Equal(RunState.Idle, run.State);
        run.SetPaused(true); // no session: nothing
        run.Stop();
        AssertLogged();

        run.Start();
        Assert.Equal(RunState.Running, run.State);

        run.SetPaused(true);
        run.SetPaused(true); // the same value again: nothing
        Assert.Equal(RunState.Paused, run.State);
        run.SetPaused(false);
        AssertLogged("second paused True", "session paused True", "first paused True",
            "second paused False", "session paused False", "first paused False");

        run.Stop();
        Assert.Equal(RunState.Idle, run.State);
        AssertLogged("second stopping", "session stopping", "first stopping", "~session");
        Assert.False(run.Has<Session>());
        Assert.True(run.Has<First>());

        // Play again: session-long services are the same objects, per-session ones come back
        // fresh.
        First? first = run.Get<First>();
        run.Start();
        _ = run.AddForSession(new Session());
        Assert.Same(first, run.Get<First>());

        // Stops the session under way first (this session's Session came after Second).
        run.Dispose();
        Assert.Equal(RunState.Disposed, run.State);
        AssertLogged("session stopping", "second stopping", "first stopping", "~session",
            "~second", "~first");

        run.Dispose(); // idempotent
        AssertLogged();
    }

    [Fact]
    public void IdsAreNeverReusedAndEachRunHasItsOwnBus()
    {
        RunId first;
        {
            using TestRun a = new TestRun("a");
            first = a.Id;
            Assert.NotEqual(0UL, first);
        }

        using TestRun b = new TestRun("b");
        using TestRun c = new TestRun("c");
        Assert.True(b.Id > first);
        Assert.True(c.Id > b.Id);
        Assert.NotSame(b.Events, c.Events);

        int heard = 0;
        _ = b.Events.Subscribe(new StringHash("ping"), payload => heard++);
        b.Events.Publish(new StringHash("ping"), null);

        c.Events.Drain();
        Assert.Equal(0, heard);

        b.Events.Drain();
        Assert.Equal(1, heard);
    }

    [Fact]
    public void EveryTransitionAnnouncedOnceInOrderToEveryListenerDestroyedRunsLeave()
    {
        Log.Clear();

        using RunRegistry registry = new RunRegistry();
        Recorder audio = new Recorder("audio");
        Recorder gui = new Recorder("gui");
        registry.Subscribe(audio);
        registry.Subscribe(gui);
        registry.Subscribe(audio); // once only

        {
            using TestRun run = new TestRun("Game 1");
            registry.Add(run);
            Assert.Equal(1, registry.Count);
            Assert.Same(run, registry.Find(run.Id));

            run.Start();
            run.SetPaused(true);
            run.Stop();
            AssertLogged("audio created Game 1", "gui created Game 1", "audio started Game 1",
                "gui started Game 1", "audio paused Game 1 True", "gui paused Game 1 True",
                "audio stopping Game 1", "gui stopping Game 1");

            registry.SetFocused(run);
            registry.SetFocused(run); // unchanged: nothing
            AssertLogged("audio focus Game 1", "gui focus Game 1");
        }

        // The run's end took it out, the focus with it.
        AssertLogged("audio focus none", "gui focus none", "audio destroyed Game 1",
            "gui destroyed Game 1");
        Assert.Equal(0, registry.Count);
        Assert.Null(registry.Focused);

        registry.Unsubscribe(gui);

        TestRun next = new TestRun("Game 2");
        registry.Add(next);
        AssertLogged("audio created Game 2");

        next.Dispose();
        Log.Clear();
    }

    [Fact]
    public void ALateListenerCatchesUpByListingTheRunsARegistryGoneLeavesItsRunsAlone()
    {
        Log.Clear();

        TestRun a = new TestRun("A");
        TestRun b = new TestRun("B");
        {
            using RunRegistry registry = new RunRegistry();
            registry.Add(a);
            b.Start();
            registry.Add(b); // added running: announced as created and started

            Recorder late = new Recorder("late");
            registry.Subscribe(late);

            List<string> seen = [];
            registry.ForEachRun(run => seen.Add(run.Name));
            Assert.Equal(["A", "B"], seen);

            registry.Unsubscribe(late);
        }

        Log.Clear();
        b.Stop(); // the registry is gone: nothing tells it
        a.Dispose();
        AssertLogged();

        b.Dispose();
        Log.Clear();
    }

    /// Work waits while an Enter is open (they nest), runs in order at the flush, work queued by
    /// work runs in the same flush, and an owner gone cancels its own, even during the flush.
    [Fact]
    public void MutationsWaitForTheFlushRunInOrderAndAnOwnerGoneCancelsItsOwn()
    {
        RunMutations queue = new RunMutations();
        object a = new object();
        object b = new object();
        System.Text.StringBuilder done = new System.Text.StringBuilder();

        Assert.False(queue.IsDeferring);
        queue.Enter();
        queue.Enter(); // they nest
        queue.Enqueue(a, () => done.Append('1'));
        queue.Leave();
        Assert.True(queue.IsDeferring);

        queue.Flush(); // one is still open: nothing runs
        Assert.Equal(0, done.Length);

        queue.Enqueue(b, () => done.Append('2'));
        queue.Enqueue(a, () =>
        {
            _ = done.Append('3');
            queue.Enqueue(a, () => done.Append('4')); // work queued by work
        });

        queue.Cancel(b); // b went away
        queue.Leave();
        Assert.Equal(2, queue.PendingCount);

        queue.Flush();
        Assert.Equal("134", done.ToString());
        Assert.Equal(0, queue.PendingCount);

        // An owner going away during the flush cancels its work still waiting.
        queue.Enter();
        queue.Enqueue(a, () => queue.Cancel(b));
        queue.Enqueue(b, () => done.Append('X'));
        queue.Leave();
        queue.Flush();
        Assert.Equal("134", done.ToString());
    }

    /// A Leave with no Enter is a mistake rather than something a release build drops: the next
    /// flush would run work inside the walk it was deferred out of.
    [Fact]
    public void AnUnbalancedLeaveThrows()
    {
        RunMutations queue = new RunMutations();
        _ = Assert.Throws<InvalidOperationException>(queue.Leave);

        queue.Enter();
        queue.Leave();
        _ = Assert.Throws<InvalidOperationException>(queue.Leave);
    }

    /// The run bus is drained with the run's mutations deferred: a handler's work waits until it
    /// has returned, and runs before DrainEvents does.
    [Fact]
    public void TheBusIsDrainedWithTheMutationsDeferredAndFlushedAfter()
    {
        using TestRun run = new TestRun("drained");
        bool ran = false;
        bool ranInHandler = false;
        bool deferring = false;

        _ = run.Events.Subscribe(new StringHash("go"), payload =>
        {
            run.Mutations.Enqueue(run, () => ran = true);
            deferring = run.Mutations.IsDeferring;
            ranInHandler = ran;
        });

        run.Events.Publish(new StringHash("go"), null);
        run.DrainEvents();

        Assert.True(deferring, "the handler ran with the mutations deferred");
        Assert.False(ranInHandler, "not inside the handler");
        Assert.True(ran, "the work ran once the drain was done");
        Assert.False(run.Mutations.IsDeferring);
    }

    /// The bus kept its queue through Stop, so the next Start's first drain delivered events about
    /// the game that had ended.
    [Fact]
    public void WhatASessionPostedAndNobodyDrainedDoesNotReachTheNextSession()
    {
        using TestRun run = new TestRun("run");
        int heard = 0;
        _ = run.Events.Subscribe(new StringHash("over"), payload => heard++);

        run.Start();
        run.Events.Publish(new StringHash("over"), null);
        run.Stop();

        run.Start();
        run.Events.Drain();
        Assert.Equal(0, heard); // the ended session's event was dropped

        // The subscriber still hears this session.
        run.Events.Publish(new StringHash("over"), null);
        run.Events.Drain();
        Assert.Equal(1, heard);

        run.Stop();
    }

    /// A service with hooks, which logs what it is told. Disposable because the run OWNS an added
    /// one, and disposing is where the Beef's destructor note belongs.
    private class Hooked : IRunService, IDisposable
    {
        private readonly string m_name;
        private bool m_disposed;

        protected Hooked(string name) => m_name = name;

        public void OnRunPaused(IRun run, bool paused) => Note($"{m_name} paused {paused}");

        public void OnRunStopping(IRun run) => Note($"{m_name} stopping");

        public void OnRunUpdate(IRun run, float deltaTime) => Note($"{m_name} update {deltaTime}");

        public void Dispose()
        {
            if (!m_disposed)
            {
                m_disposed = true;
                Note($"~{m_name}");
            }

            GC.SuppressFinalize(this);
        }
    }

    private sealed class First : Hooked
    {
        public First()
            : base("first")
        {
        }
    }

    private sealed class Second : Hooked
    {
        public Second()
            : base("second")
        {
        }
    }

    private sealed class Session : Hooked
    {
        public Session()
            : base("session")
        {
        }
    }

    private sealed class Plain
    {
        public int Value = 7;
    }

    private sealed class Recorder : IRunListener
    {
        private readonly string m_name;

        public Recorder(string name) => m_name = name;

        public void OnRunCreated(IRun r) => Note($"{m_name} created {r.Name}");

        public void OnRunStarted(IRun r) => Note($"{m_name} started {r.Name}");

        public void OnRunPaused(IRun r, bool p) => Note($"{m_name} paused {r.Name} {p}");

        public void OnRunStopping(IRun r) => Note($"{m_name} stopping {r.Name}");

        public void OnRunDestroyed(IRun r) => Note($"{m_name} destroyed {r.Name}");

        public void OnFocusChanged(IRun? r) => Note($"{m_name} focus {r?.Name ?? "none"}");
    }

    private sealed class TestRun : RunBase
    {
        public TestRun(string name)
            : base(name)
        {
        }
    }
}
