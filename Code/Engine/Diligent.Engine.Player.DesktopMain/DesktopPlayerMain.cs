using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Project;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Profiling.Capture;
using Diligent.Runtime;
using Diligent.Runtime.Desktop;
using Diligent.RHI.Capture;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;


namespace Diligent.Engine.Player.DesktopMain;

/// The DESKTOP entry for the player.
///
/// A SEPARATE PROJECT from the browser entry rather than one project with a platform switch,
/// because what differs is not code: the dependencies differ, and a compile time branch cannot drop
/// one, so a single project would link the desktop shell into a web build.
///
/// The APPLICATION is Diligent.Engine.Player and is shared. This is only the boot: read the command
/// line, find the project, bring up a shell and a device, and run. A library rather than the
/// executable's own, so the stock player and a project's own build (which links the project's
/// packages) boot the same way: each executable's entry point is one call to Run.
public static class DesktopPlayerMain
{
    private const string DevProjectFallback = "EditorProject";

    [RequiresUnreferencedCode(
        "The player's content binds by reflection; see open question 6.")]
    public static int Run(string[] args) => Run(args, new PlayerMounts());

    /// Runs the player over the mounts the host made (BORROWED: the run takes the ones it uses, and
    /// leaves the rest to the caller). Each one given replaces finding it by path.
    [RequiresUnreferencedCode(
        "The player's content binds by reflection; see open question 6.")]
    public static int Run(string[] args, PlayerMounts mounts)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this player links, before the run reads the registry.
        LinkedPlugins.Link();
        ArgumentNullException.ThrowIfNull(mounts);

        // Before ANY startup work, so --version answers on a machine that cannot bring up a window
        // at all.
        foreach (string arg in args)
        {
            if (arg == "--version")
            {
                Console.WriteLine($"Player {EngineVersion.BuildIdentity()}");
                return 0;
            }

            // The plugins this player links, one `id|version` line each: what an export template
            // made from it records it carries.
            if (arg == "--plugins")
            {
                Console.Write(PluginRegistry.Linked());
                return 0;
            }
        }

        GlobalLogger.Init(new ConsoleLogger(LogLevel.Information, "Player"));
        try
        {
            GlobalLogger.Log(LogLevel.Information, $"Player {EngineVersion.BuildIdentity()}");

            PlayerOptions options = new PlayerOptions();
            ReadCommandLine(args, mounts.Game != null, options);

            // The window the game asked for, read before the window exists: the dist's player.xml,
            // or a dev tree's Project.xml. Neither, and the defaults stand.
            ProjectSettings manifest = new ProjectSettings();
            {
                IFileSystem root = mounts.Game ?? new NativeFileSystem(options.ProjectDir);
                if (ProjectManifest.Load(root, manifest, ProjectLayout.DistManifestFile).IsError
                    && ProjectManifest.Load(root, manifest, ProjectLayout.ManifestFile).IsError)
                {
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Player: no manifest in '{options.ProjectDir}', the default window");
                }
            }

            // The window is made in the mode it starts in, so the run's start has nothing to
            // switch, unless the player saved another choice.
            options.PresentMode = DisplayModes.PresentModeOf(manifest.PresentMode);
            if (PresentModes.Find(options.PresentModeOverride, out RHI.PresentMode asked))
            {
                options.PresentMode = asked;
            }

            // The application takes the game's mounts from the options at startup.
            options.GameRoot = mounts.Game;
            mounts.Game = null;
            options.ContentPak = mounts.Content;
            mounts.Content = null;
            WindowSettings windowSettings = new WindowSettings
            {
                Title = string.IsNullOrEmpty(manifest.Name) ? "Player" : manifest.Name,
                Width = System.Math.Max(manifest.WindowWidth, 1u),
                Height = System.Math.Max(manifest.WindowHeight, 1u),
                Resizable = manifest.WindowResizable,
            };
            windowSettings.Fullscreen = manifest.WindowMode switch
            {
                WindowMode.Fullscreen => WindowFullscreen.Exclusive,
                WindowMode.Borderless => WindowFullscreen.Desktop,
                _ => WindowFullscreen.None,
            };

            using SDL3Shell shell = new SDL3Shell(windowSettings);
            if (shell.MainWindow == null)
            {
                Console.Error.WriteLine("Player: failed to create the OS shell window");
                return 1;
            }

            // From the command line, so ONE binary runs against whichever backend a machine has,
            // and --no-gpu-validation measures a debug player as the editor's flag measures the
            // editor. --webgpu is what lets the desktop player drive the same backend the browser
            // does, with the runtime shader compiler and hot reload a web build lacks: a web render
            // bug becomes reproducible without the export loop.
            GraphicsDeviceDesc deviceDesc = GraphicsDeviceDesc.FromArguments(args);
            if (!GpuGraphics.CreateDevice(deviceDesc).TryGetValue(out GraphicsDevice? graphics))
            {
                Console.Error.WriteLine("Player: the graphics device could not be created");
                return 1;
            }

            using (graphics)
            {
                using PlayerApplication app = new PlayerApplication(options);

                // Captures are named after the game.
                CaptureRecorder.Process.SetApplication(
                    string.IsNullOrEmpty(manifest.Name) ? "Player" : manifest.Name);

                // --profile-capture <seconds>: a capture from the start, to <user-data>/profiles.
                app.SetProfileCaptureSeconds(ProfileCaptureSeconds(args));

                // --profile-overlay: the profiler overlay from the start (F3 toggles it either
                // way).
                app.SetProfilerOverlayAtStart(HasFlag(args, "--profile-overlay"));

                // --screenshot <png> [--screenshot-frame N | --screenshot-after S]
                // [--screenshot-count N] [--screenshot-exit]: a capture with no hand on F11, which
                // is how a run proves what it drew; with a count, that many consecutive frames as
                // <png stem>-<i>.png.
                app.SetScreenshotOptions(ScreenshotOptions.FromArguments(args));

                // --measure <frames> [--measure-out <file>]: average that many frames after a warm
                // up, report them and exit; the report names the project and the scene.
                // [--mesh-scene | --no-mesh-scene]: camera views draw plain meshes from retained
                // mesh scenes, the default, or from the frame's extraction.
                app.SetMeasureArguments(args);
                string measureLabel = options.ProjectDir;
                if (!string.IsNullOrEmpty(options.SceneOverride))
                {
                    measureLabel += $", scene {options.SceneOverride}";
                }

                app.SetMeasureLabel(measureLabel);

                // The engine data: the host's mount when it gave one, else --data-root when given,
                // else the discovery walk.
                if (mounts.Data != null)
                {
                    app.SetDataFileSystem(mounts.Data);
                    mounts.Data = null;
                }
                else
                {
                    app.SetDataRoot(DataRoot.DataRootFromArguments(args));
                }

                return DesktopRunner.RunApplication(app, shell, graphics);
            }
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    private static bool HasFlag(string[] args, string flag)
    {
        foreach (string arg in args)
        {
            if (arg == flag)
            {
                return true;
            }
        }

        return false;
    }

    /// --profile-capture's seconds, nought without it.
    private static double ProfileCaptureSeconds(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--profile-capture")
            {
                return double.TryParse(args[i + 1], CultureInfo.InvariantCulture,
                    out double seconds) ? seconds : 0.0;
            }
        }

        return 0.0;
    }

    /// The positional project directory, then the flags. With a game mount from the host there is
    /// no directory to find, and the one named is for the log alone.
    private static void ReadCommandLine(string[] args, bool hostGame, PlayerOptions options)
    {
        if (hostGame)
        {
            options.ProjectDir = "(the host's mount)";
        }
        else if ((args.Length > 0) && !args[0].StartsWith('-'))
        {
            options.ProjectDir = args[0];
        }
        else
        {
            options.ProjectDir = ResolveProjectDir();
        }

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--scene")
            {
                options.SceneOverride = args[i + 1];
            }
            else if (args[i] == "--quality")
            {
                // Start at that quality level; the choice is not kept.
                options.QualityOverride = args[i + 1];
            }
            else if (args[i] == "--present-mode")
            {
                // vsync, mailbox or immediate; the choice is not kept.
                options.PresentModeOverride = args[i + 1];
            }
            else if (args[i] == "--exit-after")
            {
                options.ExitAfterSeconds = float.TryParse(args[i + 1],
                    CultureInfo.InvariantCulture, out float seconds) ? seconds : 0.0f;
            }
        }
    }

    /// Where the game is when nobody said.
    ///
    /// A DISTRIBUTED binary is sitting in its own game's directory, so the working directory comes
    /// first and the executable's own directory second, which is what makes a double click or a run
    /// from anywhere behave the same. The dev fallback is last and is the only baked name here.
    private static string ResolveProjectDir()
    {
        string working = CurrentDirectory;
        if (HasGame(working))
        {
            return working;
        }

        string exeDir = ExecutableDirectory;
        if (HasGame(exeDir))
        {
            return exeDir;
        }

        return DevProjectFallback;
    }

    /// A directory holds a game if it carries either half of one: the cooked pak a shipped build
    /// has, or the manifest a dev tree has.
    private static bool HasGame(string dir)
    {
        if (FileExists(Path.Join(dir, ProjectLayout.DistContentPak)))
        {
            return true;
        }

        return FileExists(Path.Join(dir, ProjectLayout.ManifestFile));
    }
}
