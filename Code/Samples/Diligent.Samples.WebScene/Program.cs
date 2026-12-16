using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Runtime.Desktop;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Diligent.VFS;

namespace Diligent.Samples.WebScene.Desktop;

/// The DESKTOP entry for WebScene. The scene itself is Diligent.Samples.WebScene.App, shared
/// verbatim with the browser entry beside it.
///
/// Worth keeping rather than treating the browser as the only target: `WebScene --webgpu`
/// runs the SAME scene through the same backend on a desktop, where it can be debugged and
/// captured, and with a WGSL pack beside it the exact browser shader path as well. A web
/// render bug is then reproducible without opening a browser.
public static class Program
{
    public static int Main(string[] args)
    {
        // See the web entry: GlobalLogger.Log is a no-op until a logger exists, so a console
        // sink goes in first on both bodies.
        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "WebScene"));
        try
        {
            WindowSettings windowSettings = WindowSettings.Create() with
            {
                Title = "WebScene",
                Width = 1280,
                Height = 720,
            };

            using SDL3Shell shell = new SDL3Shell(windowSettings);
            if (shell.MainWindow == null)
            {
                Console.Error.WriteLine("WebScene: the shell has no main window");
                return 1;
            }

            // From the command line, so ONE built binary runs against whichever backend a
            // machine has, and --webgpu is the browser comparison.
            Result<GraphicsDevice> graphics = GpuGraphics.CreateDevice(
                GraphicsDeviceDesc.FromArguments(args));
            if (!graphics.IsOk)
            {
                Console.Error.WriteLine("WebScene: the graphics device could not be created");
                return 1;
            }

            using GraphicsDevice device = graphics.Value;
            using WebSceneApp app = new WebSceneApp();
            app.SetDataRoot(DataRoot.DataRootFromArguments(args));
            return DesktopRunner.RunApplication(app, shell, device);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }
}
