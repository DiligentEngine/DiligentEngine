using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Graphics;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Diligent.Shell;

namespace Diligent.Runtime.Client;

/// The generic host that drives exactly ONE application.
///
/// Infrastructure, not a base class: nothing subclasses this, and every behaviour lives
/// in the IApplication it runs. It is deliberately LOOP AGNOSTIC, with no run loop of its
/// own: a shell layer drives Start, Tick and Stop, which is a blocking loop on the desktop
/// and a callback in a browser, and the host is the same either way.
///
/// Multi window is uniform: the main window is windows[0] and every frame renders the
/// whole list. Windows open and close at runtime, with the close deferred to frame end.
public sealed class ApplicationHost : IApplicationHost, IDisposable
{
    /// The device's counts to the profiler, per frame.
    private readonly DeviceCounterPublisher m_deviceCounters = new DeviceCounterPublisher();

    /// windows[0] is the main window. OWNED.
    private readonly List<RenderWindow> m_windows = [];
    private readonly List<RenderWindow> m_pendingClose = [];

    /// Long work off the frame: the resource decodes. Kept until this goes, after the
    /// application has shut down and its managers have ended their tasks.
    private readonly TaskPool m_tasks = new TaskPool(TaskPool.DefaultWorkerCount);

    private ApplicationSettings m_settings = ApplicationSettings.Create();

    /// Borrowed, all three: the entry point owns them.
    private IApplication? m_app;
    private IShell? m_shell;
    private GraphicsDevice? m_graphics;

    /// The last Tick presented a frame to some window.
    private bool m_presented;

    private bool m_started;
    private bool m_running;
    private int m_exitCode;
    private FixedStepper m_stepper = new FixedStepper();
    private bool m_disposed;

    /// Whether the last Tick had windows to draw but presented to none (every one minimised,
    /// or zero sized): nothing paced it, since the present is what waits on the display, so
    /// a desktop loop rests rather than spin. False without graphics or windows, which a
    /// headless host paces itself.
    public bool IdleLastTick =>
        (m_graphics != null) && (m_windows.Count != 0) && !m_presented;

    public SubsystemManager Subsystems { get; } = new SubsystemManager();

    public TaskPool? Tasks => m_tasks;

    public IShell? Shell => m_shell;

    public GraphicsDevice? Graphics => m_graphics;

    public RenderWindow? MainRenderWindow => (m_windows.Count == 0) ? null : m_windows[0];

    public ApplicationSettings Settings => m_settings;

    public bool IsRunning => m_running;

    public int ExitCode => m_exitCode;

    public ReadOnlySpan<RenderWindow> Windows => CollectionsMarshal.AsSpan(m_windows);

    /// The platform tag captures carry, as the export templates name it.
    ///
    /// The Beef chose at compile time on its BF_PLATFORM defines; this asks at run time, as
    /// every other platform branch in the port does. Android is asked BEFORE Linux, because it
    /// answers to both.
    private static string HostPlatformName
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "Win64";
            }

            if (OperatingSystem.IsMacOS())
            {
                return "macOS";
            }

            if (OperatingSystem.IsBrowser())
            {
                return "Web";
            }

            if (OperatingSystem.IsAndroid())
            {
                return "Android64";
            }

            return "Linux64";
        }
    }

    /// Brings the application up: read its settings, let it register subsystems, start the
    /// context, wrap the shell's main window, then enter play. IDEMPOTENT.
    ///
    /// The shell and the device stay null for a headless run, which is a supported way to
    /// run rather than a degraded one.
    public void Start(IApplication app, IShell? shell = null, GraphicsDevice? graphics = null)
    {
        ArgumentNullException.ThrowIfNull(app);

        if (m_started)
        {
            return;
        }

        m_app = app;
        m_shell = shell;
        m_graphics = graphics;
        m_settings = app.Settings;

        // Captures say which build and platform recorded them.
        CaptureRecorder.Process.SetBuild(HostPlatformName, BuildStamp());

        // The thread running the frames: its lane in the profiler, unless the app named it.
        if (ThreadNames.Current.Length == 0)
        {
            ThreadNames.SetCurrent("Main");
        }

        // Running from here on, so a RequestExit raised DURING startup (Configure, OnStartup:
        // no data root, an unreadable dist) is honoured by the run loop instead of being
        // overwritten when Start completes.
        m_running = true;

        // The job system comes up BEFORE any subsystem, so every one of them can use it,
        // and goes down last in Stop, after everything that might still reach for it.
        GlobalJobSystem.Init();

        m_app.Configure(this);
        Subsystems.Startup();

        // The main window already exists on the shell; this gives it a RenderWindow.
        if ((m_shell != null) && (m_graphics != null))
        {
            IWindow? main = m_shell.MainWindow;
            if (main != null)
            {
                Result<RenderWindow> created =
                    m_graphics.CreateRenderWindow(main, app.MainRenderWindow);
                if (created.IsOk)
                {
                    m_windows.Add(created.Value);
                }
                else
                {
                    // LOUD. A host with no render window ticks forever and draws nothing,
                    // which looks like a rendering bug rather than a setup failure.
                    GlobalLogger.Log(LogLevel.Error,
                        $"ApplicationHost: CreateRenderWindow failed for the main window ({main.Width}x{main.Height}), nothing will render");
                }
            }
        }

        // A platform that takes the app out of view says so through the shell, as it happens.
        m_shell?.SetBackgroundHandlers(EnterBackground, EnterForeground);

        m_app.OnStartup(this);

        // A standalone host enters play at once; an editor would call this on Play.
        m_app.OnLaunch(this);
        m_started = true;
    }

    /// Advances exactly one frame with an explicit delta.
    ///
    /// The runner passes wall clock time; a test calls this directly, which is what makes
    /// the whole frame deterministic.
    public void Tick(float deltaTime)
    {
        // In the background nothing ticks or draws: the window may have no surface, and the
        // platform expects the app to rest until it comes back.
        if ((m_shell != null) && m_shell.InBackground)
        {
            m_presented = false;
            return;
        }

        GlobalProfiler.ProfileFrameBegin();

        // Each phase scoped, so nothing in the frame goes unaccounted for in a capture.
        using (GlobalProfiler.ProfileScope("Update.Tasks"))
        {
            // Long work's completions, before this frame's update reads them.
            m_tasks.Pump();
        }

        using (GlobalProfiler.ProfileScope("Update.BeginFrame"))
        {
            Subsystems.BeginFrame(deltaTime);
        }

        using (GlobalProfiler.ProfileScope("Update"))
        {
            // The simulation lanes run on SCALED time, for slow motion and pause; the
            // application hook and the frame bookkeeping keep the raw delta.
            float scaledDelta = deltaTime * Subsystems.TimeScale;

            // The fixed step is CONFIG on the context, which a scene seeds its own stepper
            // from; there is no context level fixed execution lane. This stepper serves the
            // application level hook and nothing else.
            Subsystems.FixedTimeStep = m_settings.FixedTimeStep;
            Subsystems.MaxFixedSteps = m_settings.MaxFixedStepsPerFrame;
            m_stepper.Step = m_settings.FixedTimeStep;
            m_stepper.MaxSteps = m_settings.MaxFixedStepsPerFrame;
            uint fixedSteps = m_stepper.Advance(scaledDelta);
            if (fixedSteps > 0)
            {
                using (GlobalProfiler.ProfileScope("Update.Fixed"))
                {
                    for (uint i = 0; i < fixedSteps; i++)
                    {
                        m_app!.OnFixedUpdate(this, m_settings.FixedTimeStep);
                    }
                }
            }

            using (GlobalProfiler.ProfileScope("Update.Subsystems"))
            {
                Subsystems.Update(scaledDelta);
            }

            using (GlobalProfiler.ProfileScope("Update.App"))
            {
                m_app!.OnUpdate(this, deltaTime);
            }

            using (GlobalProfiler.ProfileScope("Update.PostSubsystems"))
            {
                Subsystems.PostUpdate(scaledDelta);
            }
        }

        // Every window, uniformly. The main window is simply the first.
        m_presented = false;
        if (m_graphics != null)
        {
            using (GlobalProfiler.ProfileScope("Render"))
            {
                foreach (RenderWindow window in m_windows)
                {
                    _ = window.SyncSize();

                    // The acquire BLOCKS until a back buffer is free, so under vsync or on
                    // a GPU bound frame this is where the CPU waits. Scoped separately, so
                    // a healthy present wait reads differently from a real stall.
                    FrameContext frame;
                    using (GlobalProfiler.ProfileScope("Render.Acquire"))
                    {
                        frame = window.BeginFrame();
                    }

                    if (!frame.Valid)
                    {
                        continue;
                    }

                    using (GlobalProfiler.ProfileScope("Render.App"))
                    {
                        m_app!.OnRenderWindow(this, ref frame);
                    }

                    using (GlobalProfiler.ProfileScope("Render.Present"))
                    {
                        window.EndFrame(ref frame);
                    }

                    m_presented = true;
                }

                using (GlobalProfiler.ProfileScope("Render.Advance"))
                {
                    m_graphics.AdvanceFrame();
                }
            }
        }

        Subsystems.EndFrame();
        FlushPendingCloses();

        // The device's counts for this frame (draws, passes, binds, memory) to the profiler.
        //
        // The Beef wrapped this and the capture below in `#if !SHIPPING`. There is no shipping
        // define here, and both are already gated on a profiler being armed, which a shipping
        // host does not do.
        if ((m_graphics?.Raw != null) && GlobalProfiler.Has)
        {
            m_deviceCounters.Publish(m_graphics.Raw, GlobalProfiler.Current!);
        }

        GlobalProfiler.ProfileFrameEnd();

        // A capture running (a key, a flag, a tool) writes its files once its time is up.
        CaptureRecorder recorder = CaptureRecorder.Process;
        if (recorder.Capturing && GlobalProfiler.Has
            && recorder.OnFrameEnd(GlobalProfiler.Current!))
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Profiler: capture written: {recorder.LastCapture}");
        }
    }

    /// The app goes to the background: the app first (what it saves there reaches the
    /// subsystems), then the subsystems (sound stops, saved data is written), then each window
    /// lets go of its surface and swap chain, which the platform may take once this returns.
    /// Coming back, the subsystems and then the app hear it; each window makes its surface again
    /// on its first frame with a native handle.
    public void EnterBackground()
    {
        m_app!.OnEnterBackground(this);
        Subsystems.EnterBackground();
        foreach (RenderWindow window in m_windows)
        {
            window.Suspend();
        }
    }

    public void EnterForeground()
    {
        Subsystems.EnterForeground();
        m_app!.OnEnterForeground(this);
    }

    /// Tears the application down: leave play, stop the context, destroy the windows.
    /// IDEMPOTENT.
    public void Stop()
    {
        if (!m_started)
        {
            return;
        }

        m_shell?.SetBackgroundHandlers(null, null);
        m_app!.OnExit(this);
        Subsystems.Shutdown();
        m_app.OnShutdown(this);

        m_pendingClose.Clear();

        // Each RenderWindow waits the device idle and frees its GPU resources.
        foreach (RenderWindow window in m_windows)
        {
            window.Dispose();
        }

        m_windows.Clear();

        // Last: after every subsystem has stopped and every GPU resource is freed, so
        // nothing can still be reaching for it.
        GlobalJobSystem.Shutdown();

        m_started = false;
        m_running = false;
    }

    public void RequestExit(int code = 0)
    {
        m_running = false;
        m_exitCode = code;
    }

    public RenderWindow? OpenWindow(WindowSettings windowSettings, RenderWindowDesc renderDesc)
    {
        if ((m_shell == null) || (m_graphics == null))
        {
            return null;
        }

        IWindowManager? manager = m_shell.WindowManager;
        if (manager == null)
        {
            return null;
        }

        Result<IWindow> osWindow = manager.CreateWindow(windowSettings);
        if (!osWindow.IsOk)
        {
            return null;
        }

        Result<RenderWindow> window = m_graphics.CreateRenderWindow(osWindow.Value, renderDesc);
        if (!window.IsOk)
        {
            manager.DestroyWindow(osWindow.Value);
            manager.FlushDestroyed();
            return null;
        }

        m_windows.Add(window.Value);
        return window.Value;
    }

    /// Queues a close. DEFERRED, because a window closed from inside a frame is still the
    /// GPU's until the frame ends.
    public void CloseWindow(RenderWindow? window)
    {
        if (window == null)
        {
            return;
        }

        if (m_pendingClose.Contains(window))
        {
            return;
        }

        m_pendingClose.Add(window);
    }

    /// Stops the host and releases the task pool.
    ///
    /// The Beef freed the pool, the subsystem manager and the counter publisher in a destructor,
    /// after the application had shut down. The POOL is the one that needs it: its workers are
    /// threads, and a host let go without this leaves them running.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        Stop();
        m_tasks.Dispose();
        Subsystems.Dispose();
    }

    /// What build recorded a capture: the config, and when the executable was written where it
    /// can be read.
    private static string BuildStamp()
    {
        // The Beef read SHIPPING, DEBUG or neither. DEBUG is the only one the C# build defines,
        // so a build that is neither reads as Release exactly as the Beef's did.
#if DEBUG
        string config = "Debug";
#else
        string config = "Release";
#endif

        if (OperatingSystem.IsBrowser())
        {
            return config;
        }

        string exe = Environment.ProcessPath ?? string.Empty;
        if (exe.Length == 0)
        {
            return config;
        }

        try
        {
            DateTime written = System.IO.File.GetLastWriteTimeUtc(exe);
            return string.Create(CultureInfo.InvariantCulture,
                $"{config} {written:yyyy-MM-ddTHH:mm:ssZ}");
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException
            or ArgumentException)
        {
            // The Beef's `case .Ok` simply skipped the stamp when the time could not be read.
            return config;
        }
    }

    /// Frees what CloseWindow queued: the RenderWindow's GPU resources first, then the OS
    /// window. At frame end, once the GPU has finished the frame.
    ///
    /// Closes the render windows queued this frame, then frees every window the manager was
    /// told to destroy: also those destroyed through the manager directly, which the host
    /// never rendered to (the editor's splash), so the flush runs every frame, not only when
    /// the host queued one of its own.
    private void FlushPendingCloses()
    {
        IWindowManager? manager = m_shell?.WindowManager;
        foreach (RenderWindow dead in m_pendingClose)
        {
            IWindow osWindow = dead.Window;
            if (m_windows.Remove(dead))
            {
                dead.Dispose();
            }

            manager?.DestroyWindow(osWindow);
        }

        m_pendingClose.Clear();
        manager?.FlushDestroyed();
    }
}
