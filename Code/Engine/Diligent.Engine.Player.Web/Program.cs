using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.RHI;
using Diligent.RHI.WebGPU;
using Diligent.Runtime.Client;
using Diligent.Runtime.Web;
using Diligent.Shell.Web;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Player.Web;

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

/// The BROWSER entry for the player.
///
/// A separate project from the desktop entry, for the reason stated there: the dependencies differ
/// and a compile time branch cannot drop one. Three things differ in the body too, each for a
/// reason. The shell, because a canvas has no OS window. The backend, because a browser has WebGPU
/// and nothing else. The runner, because a browser cannot be blocked and the loop belongs to
/// requestAnimationFrame.
///
/// The fourth difference is the dist, and it is this file's real work: a desktop player is launched
/// inside a game's directory, while a browser starts with an empty filesystem and has to pull the
/// game in before the app boots.
public static class Program
{
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The player's content binds by reflection; see open question 6.")]
    public static int Main(string[] args)
    {
        // NOTHING here is scoped to this call in the Beef's sense: the browser calls the frame
        // after this returns, so anything the frame needs outlives it.
        //
        // A console sink FIRST, because the log drops every record until a logger exists and a
        // failure in the browser otherwise looks like a blank canvas and a silent console.
        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Player"));
        GlobalLogger.Log(LogLevel.Information, $"Player {EngineVersion.BuildIdentity()}");

        // The plugins this player links, before the run reads the registry.
        LinkedPlugins.Link();

        WebPage.ApplyInputTrace();

        // Before the player reads the user's settings or a game its save.
        WebPage.MountUserData();
        StageDist();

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
            // The dist is fetched into the root of the browser's filesystem, so the game is simply
            // here.
            ProjectDir = ".",
        };

        WebPlayerApplication app = new WebPlayerApplication(options);
        app.SetProfilerOverlayAtStart(WebPage.WantsProfilerOverlay);
        return WebRunner.RunApplication(app, shell, graphics);
    }

    /// Pulls the game in BEFORE the app boots.
    ///
    /// The order is forced by what reads what: the project loader opens player.xml and Content.pak
    /// during startup, the app resolves its data root at Data/.dataroot in Configure, and the
    /// render subsystem opens the shader pack when the device comes up. All of that happens inside
    /// RunApplication, so every file has to be present before it is called.
    private static void StageDist()
    {
        WebDist.Fetch("player.xml");
        ContentVariant.SelectAndFetch();

        // The SAME layout a desktop dist stages beside the player, so the one discovery walk finds
        // Data/.dataroot in a browser exactly as it does on disk. See the data root rule: one
        // mechanism, never a baked or probed path.
        _ = CreateDirectory("Data");
        _ = CreateDirectory("Data/Engine");
        _ = CreateDirectory("Data/Engine/Shaders");
        WebDist.Fetch("Data/.dataroot");
        WebDist.Fetch("Data/Engine/Shaders/shaders.dpak");
    }
}

/// Choosing which content pak this browser should be served.
///
/// A web dist built by this engine ships Content-bc.pak for desktop browsers and Content-astc.pak
/// for mobile ones, because the two families of compressed texture do not overlap and shipping both
/// to everyone doubles the download. The chosen one is fetched AS Content.pak, so the project
/// loader opens the name it always opens and knows nothing about variants. An older or single pak
/// bundle falls back to Content.pak outright.
internal static class ContentVariant
{
    private const string BlockCompressed = "Content-bc.pak";
    private const string AdaptiveScalable = "Content-astc.pak";
    private const string SinglePak = "Content.pak";

    /// Probes the adapter, picks the family and mounts it as Content.pak.
    public static void SelectAndFetch()
    {
        // Already there means a build preloaded a single pak, and there is nothing to choose.
        if (FileExists(SinglePak))
        {
            return;
        }

        Probe(out bool blockCompressed, out bool adaptiveScalable);

        // BC first: it is the desktop family, and a device reporting both is unusual enough that
        // the order only has to be decided, not agonised over.
        string? variant = blockCompressed
            ? BlockCompressed
            : (adaptiveScalable ? AdaptiveScalable : null);

        GlobalLogger.Log(LogLevel.Information,
            $"Player: content variant probe, bc={blockCompressed} astc={adaptiveScalable} -> {variant ?? SinglePak}");

        if ((variant != null) && WebDist.FetchAs(variant, SinglePak))
        {
            return;
        }

        // No variant on the server, or a device reporting neither family, which the spec says
        // cannot happen: serve the single pak rather than render nothing.
        WebDist.Fetch(SinglePak);
    }

    /// A THROWAWAY backend, just to read the adapter's feature flags.
    ///
    /// Torn down before the app boots and makes its own device. Two adapter requests per page is
    /// unremarkable, and the alternative is threading a probe result through a boot that has not
    /// started yet.
    private static void Probe(out bool blockCompressed, out bool adaptiveScalable)
    {
        blockCompressed = false;
        adaptiveScalable = false;
        if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? backend))
        {
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.Length == 0)
            {
                return;
            }

            AdapterInfo info = new AdapterInfo();
            adapters[0].GetInfo(info);
            blockCompressed = info.SupportedFeatures.TextureCompressionBC;
            adaptiveScalable = info.SupportedFeatures.TextureCompressionASTC;
        }
        finally
        {
            backend.Destroy();
            (backend as IDisposable)?.Dispose();
        }
    }
}
