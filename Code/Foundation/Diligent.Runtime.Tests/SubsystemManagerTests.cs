using System.Collections.Generic;
using Xunit;

namespace Diligent.Runtime.Tests;

/// The subsystem manager that owns the engine's subsystems and drives them.
///
/// One collection with the other tests that read the shared Trace, so no two run at once.
[Collection("Runtime")]
public class SubsystemManagerTests
{
    [Fact]
    public void ASubsystemIsFoundByItsType()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        Assert.False(context.HasSubsystem<Middle>());
        Assert.Null(context.GetSubsystem<Middle>());

        Middle added = context.AddSubsystem<Middle>();
        Assert.NotNull(added);
        Assert.True(context.HasSubsystem<Middle>());
        Assert.Same(added, context.GetSubsystem<Middle>());
        Assert.Equal(1, context.SubsystemCount);

        // A different type is a different subsystem, not this one under another name.
        Assert.Null(context.GetSubsystem<Late>());
    }

    /// Startup runs Init for EVERY subsystem before any Ready. A subsystem looking for its peers
    /// in Ready must find them initialised, which a single interleaved pass would not guarantee.
    [Fact]
    public void StartupInitialisesEverythingBeforeAnythingIsReady()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        _ = context.AddSubsystem<Early>();
        _ = context.AddSubsystem<Late>();
        context.Startup();

        Assert.Equal("early.init,late.init,early.ready,late.ready", Trace.Join());
        Assert.True(context.IsRunning);
    }

    /// Frame phases and startup run in ascending UpdateOrder; teardown runs in reverse, so a
    /// subsystem comes down before whatever it was built on.
    [Fact]
    public void OrderIsAscendingForStartupAndReverseForShutdown()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        // Registered out of order on purpose.
        _ = context.AddSubsystem<Late>();
        _ = context.AddSubsystem<Early>();
        _ = context.AddSubsystem<Middle>();
        context.Startup();

        Assert.True(Trace.Before("early.init", "middle.init"));
        Assert.True(Trace.Before("middle.init", "late.init"));

        Trace.Clear();
        context.Update(0.016f);
        Assert.Equal("early.update,middle.update,late.update", Trace.Join());

        Trace.Clear();
        context.Shutdown();
        Assert.True(Trace.Before("late.prepare", "early.prepare")); // reverse order
        Assert.True(Trace.Before("late.shutdown", "early.shutdown"));

        // Every prepare runs before any shutdown, so peers are still alive while they let go of
        // each other.
        Assert.True(Trace.Before("early.prepare", "late.shutdown"));
        Assert.False(context.IsRunning);
    }

    /// Two subsystems sharing an order keep the sequence they were registered in.
    [Fact]
    public void EqualOrdersKeepRegistrationSequence()
    {
        Trace.Clear();

        Recording first = new Recording("first", 5);
        Recording second = new Recording("second", 5);
        {
            using SubsystemManager context = new SubsystemManager();
            _ = context.RegisterSubsystem(first);
            _ = context.RegisterSubsystem(second);
            context.Update(0.0f);
        }

        Assert.True(Trace.Before("first.update", "second.update")); // stable sort
    }

    /// Every frame phase reaches every subsystem.
    [Fact]
    public void EveryFramePhaseReachesEverySubsystem()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        Middle subsystem = context.AddSubsystem<Middle>();
        context.Startup();

        Trace.Clear();
        context.BeginFrame(0.016f);
        context.Update(0.016f);
        context.PostUpdate(0.016f);
        context.EndFrame();

        Assert.Equal("middle.begin,middle.update,middle.post,middle.end", Trace.Join());
        Assert.Equal(1, subsystem.Updates);
    }

    /// A subsystem added to a RUNNING context is brought up immediately, rather than sitting
    /// uninitialised waiting for a Startup that has already happened.
    [Fact]
    public void AddingToARunningContextBringsItUpAtOnce()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        context.Startup();
        Assert.True(context.IsRunning);

        Middle late = context.AddSubsystem<Middle>();
        Assert.True(late.IsInitialized); // it did not wait for a Startup already past
        Assert.Equal(1, late.Inits);
        Assert.Equal(1, late.Readies);
    }

    /// Init and Shutdown are guarded, so a subsystem brought up on registration is not brought up
    /// a second time by the Startup that follows.
    [Fact]
    public void BringingUpTwiceDoesNothingTheSecondTime()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        context.Startup();
        Middle subsystem = context.AddSubsystem<Middle>();
        Assert.Equal(1, subsystem.Inits);

        context.Startup(); // again
        Assert.Equal(1, subsystem.Inits); // Init is guarded

        context.Shutdown();
        Assert.Equal(1, subsystem.Shutdowns);
        context.Shutdown();
        Assert.Equal(1, subsystem.Shutdowns); // and so is Shutdown
    }

    /// Removing shuts the subsystem down and unhooks it from the frame phases.
    [Fact]
    public void RemovingShutsDownAndDetaches()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        _ = context.AddSubsystem<Middle>();
        context.Startup();

        Trace.Clear();
        context.RemoveSubsystem<Middle>();
        Assert.True(Trace.Has("middle.prepare"));
        Assert.True(Trace.Has("middle.shutdown"));
        Assert.False(context.HasSubsystem<Middle>());
        Assert.Equal(0, context.SubsystemCount);

        Trace.Clear();
        context.Update(0.0f);
        Assert.Empty(Trace.Lines); // it no longer runs in a frame

        // Removing something that is not there is not an error.
        context.RemoveSubsystem<Middle>();
        context.RemoveSubsystem<Late>();
    }

    /// A registered subsystem is the CALLER's, and removing it must not dispose it.
    [Fact]
    public void ARegisteredSubsystemIsNotDisposedByTheContext()
    {
        Recording borrowed = new Recording("borrowed", 0);
        {
            using SubsystemManager context = new SubsystemManager();
            Trace.Clear();
            _ = context.RegisterSubsystem(borrowed);
            context.Startup();
            context.RemoveSubsystem<Recording>();
            Assert.False(context.HasSubsystem<Recording>());
        }

        // Still usable after the context is gone, which is what the Beef's "not a double free"
        // assertion was stating.
        borrowed.Label = "still here";
        Assert.Equal("still here", borrowed.Label);
    }

    /// A disposed context unregisters each subsystem once, in reverse UpdateOrder, as removing
    /// one does, so a subsystem it does not own can undo what it installed on registration.
    [Fact]
    public void ADisposedContextUnregistersEachSubsystemOnceInReverseOrder()
    {
        Unregistering.Order.Clear();

        Lower lower = new Lower();
        Upper upper = new Upper();
        {
            using SubsystemManager context = new SubsystemManager();
            _ = context.RegisterSubsystem(upper);
            _ = context.RegisterSubsystem(lower);
            context.Startup();

            // The context disposes here: it shuts both down and unregisters them, disposing
            // neither.
        }

        Assert.Equal(1, lower.Unregisters);
        Assert.Equal(1, upper.Unregisters);
        Assert.Equal(["upper", "lower"], Unregistering.Order); // the later in UpdateOrder first
        Assert.Null(lower.Manager); // it no longer names the context

        Unregistering.Order.Clear();
    }

    /// Disposing tears down what the context owns and is idempotent, so a second call and the
    /// `using` at the end of the block do not both do it.
    [Fact]
    public void DisposeIsIdempotent()
    {
        using SubsystemManager context = new SubsystemManager();
        Trace.Clear();

        _ = context.AddSubsystem<Middle>();
        context.Startup();

        Trace.Clear();
        context.Dispose();

        Assert.True(Trace.IndexOf("middle.shutdown") >= 0);
        Assert.Equal(0, context.SubsystemCount);

        Trace.Clear();
        context.Dispose();
        context.Dispose();
        Assert.Empty(Trace.Lines); // the second and third calls did nothing at all
        Assert.Equal(0, context.SubsystemCount);
    }

    /// Time scale is clamped at zero. A negative would run every accumulator backwards, which is
    /// never what a caller pausing the game means.
    [Fact]
    public void TimeScaleClampsAtZero()
    {
        using SubsystemManager context = new SubsystemManager();

        Assert.Equal(1.0f, context.TimeScale); // realtime by default
        context.TimeScale = 0.5f;
        Assert.Equal(0.5f, context.TimeScale);
        context.TimeScale = 0.0f;
        Assert.Equal(0.0f, context.TimeScale); // paused
        context.TimeScale = -2.0f;
        Assert.Equal(0.0f, context.TimeScale); // not run backwards
    }

    [Fact]
    public void TheFixedStepIsPlainConfiguration()
    {
        using SubsystemManager context = new SubsystemManager();

        Assert.True(context.FixedTimeStep > 0.0f); // sixty hertz by default
        context.FixedTimeStep = 1.0f / 30.0f;
        Assert.Equal(1.0f / 30.0f, context.FixedTimeStep);

        Assert.Equal(4u, context.MaxFixedSteps);
        context.MaxFixedSteps = 2;
        Assert.Equal(2u, context.MaxFixedSteps);
    }

    /// The application's services: found by exact type, one per type (a second replaces), gone
    /// when removed.
    [Fact]
    public void AServiceIsFoundByItsTypeOnePerTypeAndGoneWhenRemoved()
    {
        using SubsystemManager context = new SubsystemManager();

        ServiceA a = new ServiceA();
        ServiceA other = new ServiceA();
        ServiceB b = new ServiceB();

        Assert.Null(context.FindService(typeof(ServiceA)));
        context.RegisterService(a);
        context.RegisterService(b);
        Assert.Same(a, context.GetService<ServiceA>());
        Assert.Same(b, context.FindService(typeof(ServiceB)));

        context.RegisterService(other);
        Assert.Same(other, context.GetService<ServiceA>()); // a second replaces

        context.UnregisterService<ServiceA>();
        Assert.Null(context.FindService(typeof(ServiceA)));
        Assert.Same(b, context.FindService(typeof(ServiceB))); // another type stays
    }

    /// Counts its unregistrations, into a shared order.
    private class Unregistering : Subsystem
    {
        private readonly int m_order;

        protected Unregistering(string label, int order)
        {
            Label = label;
            m_order = order;
        }

        public static List<string> Order { get; } = [];

        public string Label { get; }

        public int Unregisters { get; private set; }

        public override int UpdateOrder => m_order;

        public override void OnUnregister()
        {
            Unregisters++;
            Order.Add(Label);
            base.OnUnregister();
        }
    }

    private sealed class Lower : Unregistering
    {
        public Lower()
            : base("lower", 0)
        {
        }
    }

    private sealed class Upper : Unregistering
    {
        public Upper()
            : base("upper", 10)
        {
        }
    }

    private sealed class ServiceA
    {
    }

    private sealed class ServiceB
    {
    }
}
