using System;
using System.Diagnostics;
using System.Threading;
using Diligent.Graphics;
using Diligent.Runtime.Client;
using Diligent.Shell;

namespace Diligent.Runtime.Desktop;

/// The DESKTOP execution model: a blocking wall clock loop driving an application against a
/// shell until either stops.
///
/// It lives apart from the shell backend and from the execution model agnostic client PRECISELY
/// because the loop is what differs between platforms: a desktop blocks in a while loop, and a
/// browser has to yield to the page through a callback instead. Its web sibling is the same
/// application, the same host, and a different runner.
///
/// The loop works only through the abstract shell interface, so it is windowing backend
/// agnostic; the concrete shell is built by the entry point and handed in.
///
/// NAMED `Runtime.Desktop`, where the Beef called it `Runtime.SDL3`. It names no backend and
/// references none: SDL3 was simply the shell the desktop entry point happened to build, and
/// the Beef's own comment said the loop is backend agnostic. The name now says what the module
/// is, which is the execution model.
public static class DesktopRunner
{
    /// How long the loop rests after a tick that presented nothing.
    public const int IdleRestMilliseconds = 10;

    /// Runs until the shell or the host stops, and returns the application's exit code.
    public static int RunApplication(IApplication app, IShell shell,
        GraphicsDevice? graphics = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(shell);

        // The process composition root.
        using ApplicationHost host = new ApplicationHost();
        host.Start(app, shell, graphics);

        Stopwatch clock = Stopwatch.StartNew();
        double lastSeconds = 0.0;

        while (shell.IsRunning && host.IsRunning)
        {
            shell.ProcessEvents();

            double nowSeconds = clock.Elapsed.TotalSeconds;
            float deltaTime = (float)(nowSeconds - lastSeconds);
            lastSeconds = nowSeconds;

            // CLAMPED, because a frame that took a second (a breakpoint, a window drag, a
            // swap chain rebuild) must not be handed to the simulation as a real second.
            if (deltaTime > host.Settings.MaxFrameTime)
            {
                deltaTime = host.Settings.MaxFrameTime;
            }

            host.Tick(deltaTime);

            // Nothing presented (every window minimised): the present is what paces the loop,
            // so without one it would spin a core flat out. Rest instead.
            if (host.IdleLastTick)
            {
                Thread.Sleep(IdleRestMilliseconds);
            }
        }

        host.Stop();
        return host.ExitCode;
    }
}
