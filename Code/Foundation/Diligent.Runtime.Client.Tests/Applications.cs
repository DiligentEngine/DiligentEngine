using System.Collections.Generic;
using Diligent.Graphics;
using Diligent.Shell;

namespace Diligent.Runtime.Client.Tests;

/// Counts the frame phases the host drives into the context.
///
/// No fixed update: there is no context level fixed lane. The host's accumulator drives
/// ONLY the application's OnFixedUpdate hook, which the test applications count, and fixed
/// rate engine work belongs to a scene.
internal sealed class CountingSubsystem : Subsystem
{
    public int Begin;
    public int Updates;
    public int Post;
    public int End;
    public int Inits;
    public int Shutdowns;

    public override void BeginFrame(float deltaTime) => Begin++;

    public override void Update(float deltaTime) => Updates++;

    public override void PostUpdate(float deltaTime) => Post++;

    public override void EndFrame() => End++;

    protected override void OnInit() => Inits++;

    protected override void OnShutdown() => Shutdowns++;
}

/// Records the shell it can see during Configure, which is the earliest an application
/// runs at all.
internal sealed class ShellApp : IApplication
{
    public IShell? SeenShell;

    public void Configure(IApplicationHost host) => SeenShell = host.Shell;
}

/// Opens a second window at startup and counts how often it is asked to render.
internal sealed class RenderApp : IApplication
{
    public RenderWindow? Second;
    public int Renders;

    public void OnStartup(IApplicationHost host) =>
        Second = host.OpenWindow(WindowSettings.Create(), RenderWindowDesc.Create());

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame) => Renders++;
}

/// A tenth of a second per fixed step, with the runner's frame clamp at a quarter second:
/// enough to tell a clamped delta from an unclamped one by the step count alone.
internal sealed class ClampApp : IApplication
{
    public CountingSubsystem? Subsystem;
    public int FixedUpdates;

    public ApplicationSettings Settings
    {
        get
        {
            ApplicationSettings settings = ApplicationSettings.Create();
            settings.FixedTimeStep = 0.1f;
            settings.MaxFrameTime = 0.25f;
            return settings;
        }
    }

    public void Configure(IApplicationHost host) =>
        Subsystem = host.Subsystems.AddSubsystem<CountingSubsystem>();

    public void OnFixedUpdate(IApplicationHost host, float fixedDeltaTime) => FixedUpdates++;
}

/// Hears the app go to the background and back, and keeps the order the host tells it in.
internal sealed class BackgroundSubsystem : Subsystem
{
    /// Borrowed: the application's.
    public List<int>? Order;
    public int Updates;

    public override void Update(float deltaTime) => Updates++;

    public override void OnEnterBackground() => Order!.Add(2);

    public override void OnEnterForeground() => Order!.Add(3);
}

/// 1, 2: the app then the subsystem going; 3, 4: the subsystem then the app coming back.
internal sealed class BackgroundApp : IApplication
{
    public BackgroundSubsystem? Subsystem;
    public int Renders;
    public bool SwapGoneWhenAppHeard;
    public RenderWindow? Window;

    public List<int> Order { get; } = [];

    public void Configure(IApplicationHost host)
    {
        Subsystem = host.Subsystems.AddSubsystem<BackgroundSubsystem>();
        Subsystem.Order = Order;
    }

    public void OnEnterBackground(IApplicationHost host)
    {
        Order.Add(1);
        SwapGoneWhenAppHeard = Window!.IsSuspended;
    }

    public void OnEnterForeground(IApplicationHost host) => Order.Add(4);

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame) => Renders++;
}

/// Records the order the lifecycle hooks fire in, and registers its subsystem in
/// Configure, which is where an application's subsystems belong.
///
/// The fixed step is half a second so the accumulator arithmetic is exact rather than
/// approximately sixty hertz.
internal sealed class LifecycleApp : IApplication
{
    public enum Hook
    {
        Configure = 1,
        Startup,
        Launch,
        Update,
        Exit,
        Shutdown,
    }

    public CountingSubsystem? Subsystem;
    public int FixedUpdates;
    public bool SubsystemLiveAtStartup;

    /// When set, OnStartup asks the host to exit with this code, as an application that
    /// cannot start (no data root) does.
    public int? ExitDuringStartup;

    public List<Hook> Order { get; } = [];

    public ApplicationSettings Settings
    {
        get
        {
            ApplicationSettings settings = ApplicationSettings.Create();
            settings.FixedTimeStep = 0.5f;
            return settings;
        }
    }

    public void Configure(IApplicationHost host)
    {
        Order.Add(Hook.Configure);
        Subsystem = host.Subsystems.AddSubsystem<CountingSubsystem>();
    }

    public void OnStartup(IApplicationHost host)
    {
        Order.Add(Hook.Startup);

        // Configure ran BEFORE Context.Startup, so by now the subsystem is initialised.
        SubsystemLiveAtStartup = Subsystem!.IsInitialized;
        if (ExitDuringStartup != null)
        {
            host.RequestExit(ExitDuringStartup.Value);
        }
    }

    public void OnLaunch(IApplicationHost host) => Order.Add(Hook.Launch);

    public void OnFixedUpdate(IApplicationHost host, float fixedDeltaTime) => FixedUpdates++;

    public void OnUpdate(IApplicationHost host, float deltaTime) => Order.Add(Hook.Update);

    public void OnExit(IApplicationHost host) => Order.Add(Hook.Exit);

    public void OnShutdown(IApplicationHost host) => Order.Add(Hook.Shutdown);

    public int CountOf(Hook hook)
    {
        int count = 0;
        foreach (Hook entry in Order)
        {
            if (entry == hook)
            {
                count++;
            }
        }

        return count;
    }
}
