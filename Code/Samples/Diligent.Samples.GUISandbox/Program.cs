using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.RHI.Capture;
using Diligent.Runtime.Desktop;
using Diligent.Shell;
using Diligent.Shell.SDL3;

namespace Diligent.Samples.GUISandbox;

/// The sandbox's composition root: its flags, the shell, the graphics device and the desktop
/// runner. What Main returns is the run's code, or a check's verdict: 0 passed, 1 failed, 77
/// skipped (no device to test on), as the image tests, the sweep and the mirror audit report it.
///
/// --page &lt;id&gt;: open on that page (controls, text, layout, data-views, menus, viewport,
/// docking, toolkit, code, styling, effects, pictures, motion, themes, binding, input, navigation,
/// language, stress). --light: the light scheme from the start. --keys "&lt;keys&gt;": type
/// keystrokes into what is shown, one every 15 frames ("down down return", "pad-east"; pointer
/// steps too, in logical units: click:x,y rclick:x,y move:x,y down:x,y up:x,y pinch:x,y turn:x,y
/// pan2:x,y, or at what a selector or a text finds: click:#ok, click:text=Show, move:text~=Sett).
/// --always-redraw: draw every frame. --frame-stats: print, each second, how many frames drew.
/// --sweep: hover, click and right-click every widget of every page, walk each by keys and the
/// pad, printing each step, and exit, failing when anything warned. --soak &lt;minutes&gt;
/// [--soak-csv &lt;path&gt;]: the sweep over and over, a CSV row every ten seconds. --mirror-audit:
/// every page laid out both ways, each widget where the mirror of its place puts it. --scroll
/// &lt;px&gt;: scroll the page down that far once it is up. --layout-overlay (F9), --input-overlay
/// (F8): start with that half of the debug overlay on. --inspector: start with the inspector's
/// pane open (Ctrl+Shift+I toggles it). --inspect &lt;selector&gt;: open it with the first widget
/// the selector matches selected. --image-tests: draw each page offscreen at 960x720 on a fixed
/// clock and compare it with its reference in Data/Tests/GUI/Images (the pictures go to
/// --image-out &lt;dir&gt;, build/gui-images by default). --approve-images [backend]: write them as
/// the references instead (the backends' shared one, or with "backend" this backend's own), after
/// looking at them. --bench &lt;page&gt; [frames]: a page's frame cost by stage. --lang
/// &lt;locale&gt;: start in that language (en, ar, or pseudo: English pseudolocalized). --narrate:
/// print what a screen reader would say. --stress &lt;n&gt;: start on the Stress page, built at
/// load n (1 to 20; measure in Release). The backend: --vulkan (the default), --webgpu, --dx12.
/// With the framework's --screenshot flags, a picture of any of it.
///
/// --showcase: start with the game menu up. --menu-call &lt;name&gt;: run one of its own actions
/// once it is up (onPlay, onSettings, onControls, onQuit, onLeave), as a click would, for a picture
/// of a panel.
///
/// THE EDITOR MOCK IS GONE: --editor-mock and its --mock-* flags showed it, and the user has said
/// it is not wanted. The game menu's SCRIPT is gone too, but the menu is not: this host drives it
/// in C#. GUISandboxApp's header says what that leaves out.
public static class Program
{
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        GUISandboxApp app = new GUISandboxApp();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            bool hasNext = (i + 1) < args.Length;
            if ((arg == "--page") && hasNext)
            {
                app.SetStartPage(args[++i]);
            }
            else if (arg == "--light")
            {
                app.SetLightAtStart(true);
            }
            else if (arg == "--showcase")
            {
                app.SetOpenMenu(true);
            }
            else if ((arg == "--menu-call") && hasNext)
            {
                // A call implies the menu: the Beef's did too.
                app.SetOpenMenu(true);
                app.SetMenuCall(args[++i]);
            }
            else if ((arg == "--keys") && hasNext)
            {
                app.SetKeys(args[++i]);
            }
            else if (arg == "--always-redraw")
            {
                app.SetAlwaysRedraw(true);
            }
            else if (arg == "--frame-stats")
            {
                app.SetFrameStats(true);
            }
            else if (arg == "--sweep")
            {
                app.SetSweep(true);
            }
            else if (arg == "--mirror-audit")
            {
                app.SetMirrorAudit(true);
            }
            else if ((arg == "--soak") && hasNext)
            {
                _ = float.TryParse(
                    args[++i], CultureInfo.InvariantCulture, out float minutes);
                app.SetSoak(minutes);
            }
            else if ((arg == "--soak-csv") && hasNext)
            {
                app.SetSoakCsv(args[++i]);
            }
            else if (arg == "--layout-overlay")
            {
                app.SetLayoutOverlay(true);
            }
            else if (arg == "--input-overlay")
            {
                app.SetInputOverlay(true);
            }
            else if (arg == "--inspector")
            {
                app.SetOpenInspector(true);
            }
            else if (arg == "--image-tests")
            {
                app.SetImageTests(true);
            }
            else if ((arg == "--bench") && hasNext)
            {
                string page = args[++i];
                uint frames = 300;

                // A count after the page is the bench's; anything else is the next flag.
                if (((i + 1) < args.Length)
                    && uint.TryParse(
                        args[i + 1], CultureInfo.InvariantCulture, out uint count))
                {
                    frames = count;
                    i++;
                }

                app.SetBench(page, frames);
            }
            else if (arg == "--approve-images")
            {
                if (hasNext && (args[i + 1] == "backend"))
                {
                    app.SetApproveImages(args[++i]);
                }
                else
                {
                    app.SetApproveImages("shared");
                }
            }
            else if ((arg == "--image-out") && hasNext)
            {
                app.SetImageOut(args[++i]);
            }
            else if ((arg == "--inspect") && hasNext)
            {
                app.SetInspectSelector(args[++i]);
            }
            else if ((arg == "--lang") && hasNext)
            {
                app.SetStartLanguage(args[++i]);
            }
            else if (arg == "--narrate")
            {
                app.SetNarrate(true);
            }
            else if ((arg == "--stress") && hasNext)
            {
                // A load that does not parse builds the first.
                app.SetStress(
                    int.TryParse(args[++i], CultureInfo.InvariantCulture, out int load)
                        ? load
                        : 1);
            }
            else if ((arg == "--scroll") && hasNext)
            {
                _ = float.TryParse(args[++i], CultureInfo.InvariantCulture, out float pixels);
                app.SetScroll(pixels);
            }
        }

        // The backend the device is made on names the image tests' pictures and references
        // (--vulkan, --webgpu, --dx12, read where the device's are).
        app.SetBackendName(BackendSelection.FromArguments(args) switch
        {
            BackendType.WebGPU => "webgpu",
            BackendType.DX12 => "dx12",
            BackendType.Null => "null",
            _ => "vulkan",
        });

        app.SetScreenshots(ScreenshotOptions.FromArguments(args));

        WindowSettings windowSettings = WindowSettings.Create() with
        {
            Title = "GUI Sandbox",
            Width = 960,
            Height = 820,

            // Its fields show an IME's composition in place.
            DrawsTextComposition = true,
        };

        using SDL3Shell shell = new SDL3Shell(windowSettings);
        if (shell.MainWindow == null)
        {
            Console.Error.WriteLine("GUISandbox: the shell has no main window");
            return app.ImageExitCode(1);
        }

        Result<GraphicsDevice> graphics = GpuGraphics.CreateDevice(
            GraphicsDeviceDesc.FromArguments(args));
        if (!graphics.IsOk)
        {
            Console.Error.WriteLine("GUISandbox: the graphics device could not be created");

            // 77 for the checks: no device to test on.
            return app.ImageExitCode(1);
        }

        using GraphicsDevice device = graphics.Value;
        return app.ImageExitCode(DesktopRunner.RunApplication(app, shell, device));
    }
}
