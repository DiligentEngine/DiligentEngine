using System;
using System.Diagnostics;
using Diligent.Graphics;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.Shell.Web;

namespace Diligent.Runtime.Web;

/// The BROWSER execution model: one frame per requestAnimationFrame, driven by the page.
///
/// Same job as DesktopRunner, and deliberately its sibling rather than a flag on it, because the
/// loop is the thing that differs. A browser cannot own a blocking loop: it has to return to the
/// event loop to paint, to run timers, and to resolve the promises WebGPU is built on. A while
/// loop there paints nothing and resolves nothing, and the tab hangs.
///
/// So this registers a callback and RETURNS. The browser then calls back until the shell or the
/// application stops, which means the loop runs after the entry point has already unwound:
/// everything it touches has to outlive that, which is why the state below is static rather than
/// living on the returning frame.
public static class WebRunner
{
    /// One page hosts one application, so one set of these.
    private static ApplicationHost? s_host;
    private static IShell? s_shell;
    private static Stopwatch? s_clock;
    private static double s_lastSeconds;
    private static int s_exitCode;
    private static bool s_stopped;

    /// The exit code, once the run has actually finished. Meaningless before then, which is most
    /// of the time: the browser is still calling Frame.
    public static int ExitCode => s_exitCode;

    /// Starts the application and hands the cadence to the browser.
    ///
    /// Returns 0 IMMEDIATELY, and not the exit code: the run has barely begun at that point. The
    /// real exit happens inside Frame, which cancels the callback and tears down.
    public static int RunApplication(IApplication app, IShell shell,
        GraphicsDevice? graphics = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(shell);

        // REFUSED BEFORE ANYTHING IS STARTED, where the Beef checked after starting the host.
        // Off the web this is a programming error rather than a fallback: silently running a
        // desktop loop here would hide a wiring mistake until someone wondered why the page never
        // painted. Checking first means the refusal leaves nothing half started, which matters
        // more here than in the Beef because the host owns a graphics device by then.
        if (!OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException(
                "WebRunner requires a browser target; use DesktopRunner elsewhere.");
        }

        s_host = new ApplicationHost();
        s_host.Start(app, shell, graphics);

        s_shell = shell;
        s_clock = Stopwatch.StartNew();
        s_lastSeconds = 0.0;
        s_stopped = false;

        // Asks for requestAnimationFrame, which matches the display rather than a timer, and
        // returns control here rather than unwinding the stack, so the caller's own teardown is
        // never skipped. WebFrameLoop is where those two emscripten entry points are declared,
        // beside the shell's other imports; the POLICY of what a frame does is here.
        _ = WebFrameLoop.Run(Frame);
        return 0;
    }

    /// One frame, driven by the browser. The body of the desktop while loop, once.
    private static void Frame()
    {
        if (s_stopped)
        {
            return;
        }

        if (!s_shell!.IsRunning || !s_host!.IsRunning)
        {
            Shutdown();
            return;
        }

        s_shell.ProcessEvents();

        double nowSeconds = s_clock!.Elapsed.TotalSeconds;
        float deltaTime = (float)(nowSeconds - s_lastSeconds);
        s_lastSeconds = nowSeconds;

        // CLAMPED for the same reason the desktop clamps: a tab in the background stops being
        // called at all, and the first frame after it returns would otherwise hand the simulation
        // however many seconds the user spent elsewhere.
        if (deltaTime > s_host.Settings.MaxFrameTime)
        {
            deltaTime = s_host.Settings.MaxFrameTime;
        }

        s_host.Tick(deltaTime);

        // NO IDLE REST, unlike the desktop runner. There the present paces the loop and a tick
        // that presented nothing would spin a core; here the browser decides when to call again,
        // and a hidden tab simply stops being called at all.
    }

    private static void Shutdown()
    {
        s_stopped = true;
        s_host!.Stop();
        s_exitCode = s_host.ExitCode;

        WebFrameLoop.Cancel();

        s_clock = null;

        // Disposed rather than deleted, and the host owns what it was given.
        s_host.Dispose();
        s_host = null;
        s_shell = null;
    }
}
