using System;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.RHI.Capture;
using Diligent.Runtime.Desktop;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Diligent.VFS;

namespace Diligent.Samples.AnimStressTest;

/// The composition root: the shell, the graphics device, the runner.
public static class Program
{
    public static int Main(string[] args)
    {
        WindowSettings windowSettings = WindowSettings.Create() with
        {
            Title = "Anim Stress Test",
            Width = 1600,
            Height = 900,
        };

        using SDL3Shell shell = new SDL3Shell(windowSettings);
        if (shell.MainWindow == null)
        {
            Console.Error.WriteLine("AnimStressTest: the shell has no main window");
            return 1;
        }

        // The backend comes from the command line, so ONE built binary runs against whichever
        // one a machine has.
        Result<GraphicsDevice> graphics = GpuGraphics.CreateDevice(
            GraphicsDeviceDesc.FromArguments(args));
        if (!graphics.IsOk)
        {
            Console.Error.WriteLine("AnimStressTest: the graphics device could not be created");
            return 1;
        }

        using GraphicsDevice device = graphics.Value;
        using AnimStressTestApp app = new AnimStressTestApp();

        // --characters N: the crowd a measure starts with.
        app.ReadSceneArguments(args);

        // --screenshot <png> [--screenshot-frame N | --screenshot-after S] [--screenshot-exit].
        app.SetScreenshotOptions(ScreenshotOptions.FromArguments(args));

        // --measure <frames> [--measure-out <file>].
        app.SetMeasureArguments(args);
        app.SetDataRoot(DataRoot.DataRootFromArguments(args));
        return DesktopRunner.RunApplication(app, shell, device);
    }
}
