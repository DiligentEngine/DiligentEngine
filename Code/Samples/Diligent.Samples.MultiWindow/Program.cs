using System;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Runtime.Desktop;
using Diligent.Shell;
using Diligent.Shell.SDL3;

namespace Diligent.Samples.MultiWindow;

/// The composition root: the shell, the graphics device, the runner.
public static class Program
{
    public static int Main(string[] args)
    {
        WindowSettings windowSettings = WindowSettings.Create() with
        {
            Title = "MultiWindow - Main",
            Width = 800,
            Height = 600,
        };

        using SDL3Shell shell = new SDL3Shell(windowSettings);
        if (shell.MainWindow == null)
        {
            Console.Error.WriteLine("MultiWindow: the shell has no main window");
            return 1;
        }

        // The backend comes from the command line, so ONE built binary runs against whichever one
        // a machine has.
        // VALIDATION ON, as the Beef's did: two windows on one device is where a presentation
        // mistake shows, and the layers name it.
        GraphicsDeviceDesc deviceDesc = GraphicsDeviceDesc.FromArguments(args);
        deviceDesc.EnableValidation = true;
        Result<GraphicsDevice> graphics = GpuGraphics.CreateDevice(deviceDesc);
        if (!graphics.IsOk)
        {
            Console.Error.WriteLine("MultiWindow: the graphics device could not be created");
            return 1;
        }

        using GraphicsDevice device = graphics.Value;
        return DesktopRunner.RunApplication(new MultiWindowApp(), shell, device);
    }
}
