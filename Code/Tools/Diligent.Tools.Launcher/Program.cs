namespace Diligent.Tools.Launcher;

using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Engine.Project;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Runtime.Desktop;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Diligent.VFS;

/// The launcher's startup: the OS shell, the graphics device and LauncherProgram over them.
///
/// Usage: &lt;launcher&gt; [--open &lt;project&gt;] [--page projects|samples|editors|setup]
///   [--release-files &lt;url or folder&gt;] (where the Samples and Editors tabs read the release files
///   instead of GitHub) [--data-root &lt;dir&gt;] [--screenshot &lt;png&gt;]
///   [--screenshot-after &lt;s&gt;] [--screenshot-exit] [--exit-after &lt;s&gt;] [--version]
///   GPU: [--vulkan|--dx12|--webgpu|--null-gpu] [--gpu-validation|--no-gpu-validation]
public static class Program
{
    public static int Main(string[] args) => Diligent.CrashReport.CrashSender.Run(args, Start);

    private static int Start(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // Before any startup work, so --version answers on a machine that cannot bring up a window.
        foreach (string arg in args)
        {
            if (arg == "--version")
            {
                Console.WriteLine($"Launcher {EngineVersion.BuildIdentity()}");
                return 0;
            }
        }

        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Launcher"));
        try
        {
            GlobalLogger.Log(LogLevel.Information, $"Launcher {EngineVersion.BuildIdentity()}");
            LauncherConfig config = new LauncherConfig
            {
                DataRoot = DataRoot.ResolveDataRoot(args),
            };
            if (config.DataRoot.Length == 0)
            {
                Console.Error.WriteLine("Launcher: no data root (put Data/ with its .dataroot "
                    + "marker beside the launcher, or pass --data-root <dir>)");
                return 1;
            }

            if (!ReadCommandLine(args, config))
            {
                return 2;
            }

            WindowSettings windowSettings = WindowSettings.Create();
            windowSettings.Title = "Diligent Launcher";
            windowSettings.Width = 1100;
            windowSettings.Height = 720;
            using SDL3Shell shell = new SDL3Shell(windowSettings);
            if (shell.MainWindow == null)
            {
                Console.Error.WriteLine("Launcher: failed to create the OS shell window");
                return 1;
            }

            Result<GraphicsDevice> device =
                GpuGraphics.CreateDevice(GraphicsDeviceDesc.FromArguments(args));
            if (device.IsError)
            {
                Console.Error.WriteLine("Launcher: the graphics device could not be created");
                return 1;
            }

            using GraphicsDevice graphics = device.Value;
            using LauncherProgram launcher = new LauncherProgram(config);
            return DesktopRunner.RunApplication(launcher, shell, graphics);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// The flags into `config`; false (said on stderr) for a page it does not have.
    private static bool ReadCommandLine(string[] args, LauncherConfig config)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string value = (i + 1) < args.Length ? args[i + 1] : string.Empty;
            switch (args[i])
            {
                case "--open":
                    config.OpenProject = value;
                    break;

                case "--page":
                    if (!Enum.TryParse(value, true, out LauncherPage page))
                    {
                        Console.Error.WriteLine($"Launcher: no page '{value}' (projects, samples, editors, setup)");
                        return false;
                    }

                    config.Page = page;
                    break;

                case "--release-files":
                    config.ReleaseFiles = value;
                    break;

                case "--screenshot":
                    config.ScreenshotPath = value;
                    break;

                case "--screenshot-after":
                    config.ScreenshotAfterSeconds = float.TryParse(value,
                        CultureInfo.InvariantCulture, out float after) ? after : 0.0f;
                    break;

                case "--screenshot-exit":
                    config.ScreenshotExit = true;
                    break;

                case "--exit-after":
                    config.ExitAfterSeconds = float.TryParse(value, CultureInfo.InvariantCulture,
                        out float seconds) ? seconds : 0.0f;
                    break;

                default:
                    break;
            }
        }

        return true;
    }
}
