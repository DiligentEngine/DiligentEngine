using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Runtime.Client;
using Diligent.Runtime.Web;
using Diligent.Shell.Web;

namespace Diligent.Player.Web;

/// The player in a page: it tells the page when the game is running (its first update, so the
/// loading card can go) and when it has stopped (the card comes back, with a way to play again).
public sealed class WebPlayerApplication : PlayerApplication
{
    private bool m_started;

    public WebPlayerApplication(PlayerOptions options)
        : base(options)
    {
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The player's content binds by reflection; see open question 6.")]
    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        base.OnUpdate(host, deltaTime);
        if (!m_started)
        {
            m_started = true;
            WebPage.GameRunning();
        }
    }

    public override void OnShutdown(IApplicationHost host)
    {
        base.OnShutdown(host);
        WebPage.GameEnded(m_started);
    }
}

/// The BROWSER boot for the player, a library as the desktop's is, so each generated player's
/// Main is one call to Run.
///
/// A separate project from the desktop boot, for the reason stated there: the dependencies differ
/// and a compile time branch cannot drop one. Three things differ in the body too, each for a
/// reason. The shell, because a canvas has no OS window. The backend, because a browser has WebGPU
/// and nothing else. The runner, because a browser cannot be blocked and the loop belongs to
/// requestAnimationFrame.
///
/// Nothing inside wasm can wait on the browser (no suspend mechanism links against this runtime),
/// so the page (wwwroot/main.js) does every wait before Main: it requests the device the backend
/// adopts, mounts the user data directory over the browser's storage and loads it, and fetches the
/// dist into the filesystem, the content pak the adapter can read among it. By the time this runs,
/// the game is simply here.
public static class WebPlayerMain
{
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The player's content binds by reflection; see open question 6.")]
    public static int Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // NOTHING here is scoped to this call: the browser calls the frame after this returns, so
        // anything the frame needs outlives it.
        //
        // A console sink FIRST, because the log drops every record until a logger exists and a
        // failure in the browser otherwise looks like a blank canvas and a silent console.
        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Player"));
        GlobalLogger.Log(LogLevel.Information, $"Player {EngineVersion.BuildIdentity()}");

        WebPage.ApplyInputTrace();
        WebPage.KeepUserData();

        WebShell shell = new WebShell();
        if (shell.MainWindow == null)
        {
            Console.Error.WriteLine("Player: the page has no canvas");
            return 1;
        }

        GraphicsDeviceDesc deviceDesc = new GraphicsDeviceDesc
        {
            // The only backend a browser has.
            Backend = BackendType.WebGPU,

            // Off: wgpu validates unconditionally in a browser, so the wrapper would only
            // duplicate what the console already reports.
            EnableValidation = false,
        };

        if (!GpuGraphics.CreateDevice(deviceDesc).TryGetValue(out GraphicsDevice? graphics))
        {
            Console.Error.WriteLine(
                "Player: no WebGPU device. A recent Chrome or Edge is needed.");

            // No app ran, so no shutdown tells the page: it could not start.
            WebPage.GameEnded(false);
            return 1;
        }

        PlayerOptions options = new PlayerOptions
        {
            // The page fetched the dist into the working directory, so the game is simply here.
            ProjectDir = ".",
        };

        WebPlayerApplication app = new WebPlayerApplication(options);
        app.SetProfilerOverlayAtStart(WebPage.WantsProfilerOverlay);
        return WebRunner.RunApplication(app, shell, graphics);
    }
}
