using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Null;
using Diligent.Shell;
using Diligent.Shell.Null;
using Xunit;

namespace Diligent.Runtime.Client.Tests;

/// The host driving one application, headless and step by step.
///
/// Tick takes an EXPLICIT delta, which is the whole reason a frame is testable at all: no
/// clock, no loop, and the accumulator arithmetic comes out exact.
public class ApplicationHostTests
{
    /// Configure first, so the application's subsystems exist before the context starts
    /// them; then startup, then play. Anything else and a subsystem would be running
    /// before its owner had asked for it.
    [Fact]
    public void StartConfiguresThenStartsThenLaunches()
    {
        LifecycleApp app = new LifecycleApp();
        using ApplicationHost host = new ApplicationHost();

        host.Start(app);

        Assert.Equal(3, app.Order.Count);
        Assert.Equal(LifecycleApp.Hook.Configure, app.Order[0]);
        Assert.Equal(LifecycleApp.Hook.Startup, app.Order[1]);
        Assert.Equal(LifecycleApp.Hook.Launch, app.Order[2]);
        Assert.True(app.SubsystemLiveAtStartup, "Configure ran before the context started");
        Assert.True(host.IsRunning);

        host.Stop();
        Assert.False(host.IsRunning);
        Assert.Equal(1, app.Subsystem!.Shutdowns);
        Assert.Equal(LifecycleApp.Hook.Shutdown, app.Order[^1]);
    }

    /// Starting twice is a no op rather than a second bring up: a host that configured the
    /// application again would register every subsystem twice.
    [Fact]
    public void StartAndStopAreIdempotent()
    {
        LifecycleApp app = new LifecycleApp();
        using ApplicationHost host = new ApplicationHost();

        host.Start(app);
        host.Start(app);
        Assert.Equal(1, app.CountOf(LifecycleApp.Hook.Configure));
        Assert.Equal(1, app.CountOf(LifecycleApp.Hook.Launch));

        host.Stop();
        host.Stop();
        Assert.Equal(1, app.CountOf(LifecycleApp.Hook.Exit));
        Assert.Equal(1, app.CountOf(LifecycleApp.Hook.Shutdown));
    }

    [Fact]
    public void TickDrivesTheContextPhasesAndTheAccumulator()
    {
        LifecycleApp app = new LifecycleApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app);

        // Under one step's worth: the phases all run, the fixed hook does not.
        host.Tick(0.25f);
        Assert.Equal(1, app.Subsystem!.Begin);
        Assert.Equal(1, app.Subsystem.Updates);
        Assert.Equal(1, app.Subsystem.Post);
        Assert.Equal(1, app.Subsystem.End);
        Assert.Equal(0, app.FixedUpdates);

        // Reaching half a second buys exactly one step, since the leftover carried over.
        host.Tick(0.25f);
        Assert.Equal(1, app.FixedUpdates);
        Assert.Equal(2, app.Subsystem.Updates);

        host.Tick(0.5f);
        Assert.Equal(2, app.FixedUpdates);

        // OnUpdate fires once per Tick regardless of how many fixed steps ran.
        Assert.Equal(3, app.CountOf(LifecycleApp.Hook.Update));
        host.Stop();
    }

    /// The frame clamp lives on the RUNNER, not in Tick: the host takes whatever delta it
    /// is given, and Settings is where a runner reads the ceiling from.
    [Fact]
    public void TheFrameClampBoundsTheStepCount()
    {
        ClampApp app = new ClampApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app);

        float deltaTime = 10.0f;
        if (deltaTime > host.Settings.MaxFrameTime)
        {
            deltaTime = host.Settings.MaxFrameTime;
        }

        host.Tick(deltaTime);
        Assert.Equal(2, app.FixedUpdates);
        host.Stop();
    }

    /// Even unclamped, the accumulator's own cap holds: a hitch drops the excess time
    /// rather than owing it, which is what keeps the next frame from being worse.
    [Fact]
    public void AHugeDeltaIsCappedByTheAccumulatorToo()
    {
        ClampApp app = new ClampApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app);

        host.Tick(10.0f);
        Assert.Equal((int)ApplicationSettings.Create().MaxFixedStepsPerFrame, app.FixedUpdates);
        host.Stop();
    }

    /// An exit asked for during startup (an application that cannot start: no data root, an
    /// unreadable dist) ends the run before its first frame, rather than being overwritten
    /// when Start completes.
    [Fact]
    public void AnExitRequestedDuringStartupEndsTheRunBeforeTheFirstFrame()
    {
        LifecycleApp app = new LifecycleApp
        {
            ExitDuringStartup = 3,
        };
        using ApplicationHost host = new ApplicationHost();
        host.Start(app);

        Assert.False(host.IsRunning);
        Assert.Equal(3, host.ExitCode);
        Assert.Equal(0, app.CountOf(LifecycleApp.Hook.Update));
        host.Stop();
    }

    [Fact]
    public void RequestExitStopsAManualRunLoop()
    {
        LifecycleApp app = new LifecycleApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app);

        int frames = 0;
        while (host.IsRunning)
        {
            host.Tick(0.5f);
            if (++frames == 3)
            {
                host.RequestExit(7);
            }
        }

        host.Stop();

        Assert.Equal(3, frames);
        Assert.Equal(7, host.ExitCode);
        Assert.Equal(3, app.Subsystem!.Updates);
    }

    /// The shell is BORROWED and visible from the earliest hook, so an application can
    /// wire against it in Configure rather than waiting for startup.
    [Fact]
    public void TheHostBorrowsTheShellAndShowsItToTheApp()
    {
        NullShell shell = new NullShell();
        ShellApp app = new ShellApp();
        using ApplicationHost host = new ApplicationHost();

        host.Start(app, shell);
        Assert.Same(shell, app.SeenShell);
        Assert.Same(shell, host.Shell);
        host.Stop();
    }

    /// Headless is a supported way to run, not a degraded one: with no shell and no
    /// device there is no main window, and a frame still ticks.
    [Fact]
    public void AHeadlessRunHasNoWindowsAndStillTicks()
    {
        LifecycleApp app = new LifecycleApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app);

        Assert.Null(host.MainRenderWindow);
        Assert.True(host.Windows.IsEmpty);
        host.Tick(0.5f);
        Assert.Equal(1, app.Subsystem!.Updates);
        host.Stop();
    }

    /// Every window renders each frame, and a close is DEFERRED to frame end: the frame a
    /// window is closed in still renders it, because the GPU is not done with it until
    /// the frame is.
    [Fact]
    public void EveryWindowRendersEachTickAndClosingIsDeferred()
    {
        NullShell shell = new NullShell();
        Result<GraphicsDevice> created = NullGraphics.CreateDevice(2);
        Assert.True(created.IsOk);
        using GraphicsDevice device = created.Value;

        RenderApp app = new RenderApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app, shell, device);

        // The main window came from Start; the second from the application's OnStartup.
        Assert.Equal(2, host.Windows.Length);
        Assert.NotNull(app.Second);
        Assert.Same(host.Windows[0], host.MainRenderWindow);

        host.Tick(0.016f);
        Assert.Equal(2, app.Renders);
        Assert.False(host.IdleLastTick, "it presented");

        // Every window minimised: nothing renders, and the tick is idle, so a desktop loop
        // rests rather than spin; restored, it presents again.
        NullWindow main = Assert.IsType<NullWindow>(host.Windows[0].Window);
        NullWindow second = Assert.IsType<NullWindow>(host.Windows[1].Window);
        main.SetMinimized(true);
        second.SetMinimized(true);
        host.Tick(0.016f);
        Assert.Equal(2, app.Renders);
        Assert.True(host.IdleLastTick);
        main.SetMinimized(false);
        second.SetMinimized(false);
        host.Tick(0.016f);
        Assert.Equal(4, app.Renders);
        Assert.False(host.IdleLastTick);

        host.CloseWindow(app.Second);
        host.Tick(0.016f);
        Assert.Equal(1, host.Windows.Length);
        Assert.Equal(6, app.Renders);

        host.Tick(0.016f);
        Assert.Equal(7, app.Renders);

        host.Stop();
        Assert.True(host.Windows.IsEmpty);
    }

    /// In the background nothing ticks or draws, and the window's surface is made again after.
    [Fact]
    public void InTheBackgroundNothingTicksOrDrawsAndTheSurfaceIsMadeAgainAfter()
    {
        NullShell shell = new NullShell();
        Result<GraphicsDevice> created = NullGraphics.CreateDevice(2);
        Assert.True(created.IsOk);
        using GraphicsDevice device = created.Value;

        BackgroundApp app = new BackgroundApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app, shell, device);
        Assert.Equal(1, host.Windows.Length);
        app.Window = host.Windows[0];
        host.Tick(0.016f);
        Assert.Equal(1, app.Renders);
        Assert.Equal(1, app.Subsystem!.Updates);

        // Going: the app, then the subsystems, then the windows let go of their surfaces (the
        // app still has its window's surface while it saves).
        shell.EnterBackground();
        Assert.Equal(2, app.Order.Count);
        Assert.Equal(1, app.Order[0]);
        Assert.Equal(2, app.Order[1]);
        Assert.False(app.SwapGoneWhenAppHeard);
        Assert.True(app.Window.IsSuspended);
        Assert.Null(app.Window.Swap);

        // In the background no frame runs, and the runner rests.
        host.Tick(0.016f);
        Assert.Equal(1, app.Renders);
        Assert.Equal(1, app.Subsystem.Updates);
        Assert.True(host.IdleLastTick);

        // Back, but the platform has not given the window its surface yet: the app ticks and
        // the window waits; once the surface is there, its first frame makes the swap chain
        // again and draws.
        NullWindow window = Assert.IsType<NullWindow>(app.Window.Window);
        window.SetSurfaceGone(true);
        shell.EnterForeground();
        Assert.Equal(4, app.Order.Count);
        Assert.Equal(3, app.Order[2]);
        Assert.Equal(4, app.Order[3]);
        host.Tick(0.016f);
        Assert.Equal(2, app.Subsystem.Updates);
        Assert.Equal(1, app.Renders);
        Assert.True(app.Window.IsSuspended);
        window.SetSurfaceGone(false);
        host.Tick(0.016f);
        Assert.False(app.Window.IsSuspended);
        Assert.Equal(2, app.Renders);
        Assert.False(host.IdleLastTick);

        host.Stop();

        // The host let go of the shell's callbacks: the shell going now reaches nothing.
        shell.EnterBackground();
        Assert.Equal(4, app.Order.Count);
    }

    /// Closing the same window twice queues it once. The second call names a window that
    /// is already gone, and freeing it again would be a double free.
    [Fact]
    public void ClosingTheSameWindowTwiceQueuesItOnce()
    {
        NullShell shell = new NullShell();
        Result<GraphicsDevice> created = NullGraphics.CreateDevice(2);
        Assert.True(created.IsOk);
        using GraphicsDevice device = created.Value;

        RenderApp app = new RenderApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app, shell, device);

        host.CloseWindow(app.Second);
        host.CloseWindow(app.Second);
        host.Tick(0.016f);

        Assert.Equal(1, host.Windows.Length);
        host.Stop();
    }

    /// A window created and destroyed through the window manager directly, which the host
    /// never rendered to (the editor's splash), is gone after the next Tick: the manager's
    /// queue is flushed every frame, not only when the host closed a window of its own.
    [Fact]
    public void AWindowDestroyedThroughTheManagerIsGoneAfterTheNextTick()
    {
        NullShell shell = new NullShell();
        RenderApp app = new RenderApp();
        using ApplicationHost host = new ApplicationHost();
        host.Start(app, shell, null);

        IWindowManager manager = shell.WindowManager;
        int before = manager.Windows.Length;
        WindowSettings settings = WindowSettings.Create();
        settings.SoftwareSurface = true;
        Result<IWindow> splash = manager.CreateWindow(settings);
        Assert.True(splash.IsOk);
        Assert.Equal(before + 1, manager.Windows.Length);
        manager.DestroyWindow(splash.Value);
        host.Tick(0.016f);
        Assert.Equal(before, manager.Windows.Length);
        host.Stop();
    }
}
