using System;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Diligent.Runtime.Desktop;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Diligent.VFS;

namespace Diligent.Editor.Main;

/// The editor's whole startup: creates the OS shell and the graphics device and runs
/// EditorApplication, with every per subsystem editor module assembled through
/// EditorRegistration. A library rather than the executable's own, so the stock editor
/// (Diligent.Tools.Editor) and a project's own build (&lt;Game&gt;Editor, which links the project's
/// packages) run the same editor: each executable's Main is one call to Run.
///
/// Usage: &lt;editor&gt; [projectDirectory] [--project &lt;dir&gt;] [--data-root &lt;dir&gt;]
///   [--exit-after &lt;s&gt;] [--rebuild-after &lt;s&gt;] [--screenshot &lt;png&gt;
///   [--screenshot-after &lt;s&gt;] [--screenshot-exit]] (the main window as a PNG;
///   --screenshot-exit quits once it is written)
///   [--mcp] [--mcp-port &lt;n&gt;] (the MCP host for this run: agent access to the open project
///   over 127.0.0.1; the persisted preference is in Preferences)
///   [--mcp-allow-path &lt;dir&gt;]... (each lets the MCP tools reach a folder outside the project
///   for this run, beside the folders Preferences allows)
///   [--launcher &lt;path&gt;] (the launcher that started it, which Close Project hands back to)
///   [--restamp] (the project is stamped with this engine as it opens: the launcher's open gate
///   moved it here)
///   [--mesh-scene | --no-mesh-scene] (scene views and the Game tab draw plain meshes from
///   retained mesh scenes, the default, or from the frame's extraction)
///   [--project-name &lt;name&gt;] [--seed] (a bare folder's new project: its name and the starter
///   content) [--version]
///   GPU: [--vulkan|--dx12|--webgpu|--null-gpu] [--gpu-validation|--no-gpu-validation]
///   (validation defaults on for a dev build, off for an optimized one).
///   With a project (positional or --project): opens it directly, scaffolding the manifest and the
///   content tree on first run; the single project lifecycle.
///   With NO project: the launcher starts in its place (the one --launcher names, else the one that
///   ran last, else the one beside this install), since the editor always has a project.
public static class EditorMain
{
    /// The splash's last resort face, read beside the executable, so a relocated editor's splash
    /// never comes up textless (the editor's own faces are its sheet's, through its resources).
    ///
    /// THE BEEF BAKED THE FACE INTO THE EXECUTABLE with `Compiler.ReadBinary`, a compile time read
    /// C# has no counterpart for. The file is read at startup instead, from the data root beside
    /// the splash's own, and an empty span means the splash falls back to no text rather than to a
    /// baked face.
    private const string EmbeddedFontPath = "Engine/Fonts/roboto/Roboto-Regular.ttf";

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The editor's parts read types by reflection; the editor is not trimmed.")]
    public static int Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this host links, before anything reads the registry.
        LinkedPlugins.Link();

        // Before ANY startup work, so --version answers on a machine that cannot bring up a window
        // at all.
        foreach (string arg in args)
        {
            if (arg == "--version")
            {
                Console.WriteLine($"Editor {EngineVersion.BuildIdentity()}");
                return 0;
            }
        }

        // The log capture FIRST, before anything logs, so early startup reaches the Console panel;
        // the console mirror second. Debug, because the panel has a Debug filter.
        EditorLogBuffer logBuffer = new EditorLogBuffer();
        CompositeLogger logger = new CompositeLogger(LogLevel.Debug, "Editor");
        logger.Add(logBuffer);
        logger.Add(new ConsoleLogger(LogLevel.Debug, "Editor"));
        GlobalLogger.Init(logger);
        try
        {
            GlobalLogger.Log(LogLevel.Information, $"Editor {EngineVersion.BuildIdentity()}");

            string dataRoot = DataRoot.ResolveDataRoot(args);
            if (dataRoot.Length == 0)
            {
                Console.Error.WriteLine("Editor: no data root (put Data/ with its .dataroot "
                    + "marker beside the editor, or pass --data-root <dir>)");
                return 1;
            }

            EditorSeed.DataRoot = dataRoot;

            // The app takes it.
            EditorAppConfig config = new EditorAppConfig
            {
                DataRoot = dataRoot,
                LogBuffer = logBuffer,
            };

            ReadCommandLine(args, config);
            config.Launch = Diligent.Core.Process.Start;
            if (config.ProjectDirectory.Length == 0)
            {
                // No window comes up for it: the launcher lists the projects, and opens one in
                // the editor of its version.
                return StartLauncher(config);
            }

            config.SeedNewProject = EditorSeed.SeedNewProject;

            bool meshScenes = config.MeshScenes;
            config.RegisterEditors = (app, host) =>
                EditorRegistration.RegisterEditors(app, host, meshScenes);

            GlobalLogger.Log(LogLevel.Information,
                $"Editor: starting (project: {config.ProjectDirectory})");

            WindowSettings windowSettings = WindowSettings.Create();
            windowSettings.Title = "DiligentEngine";
            windowSettings.Width = 1600;
            windowSettings.Height = 900;

            // Hidden until the editor is ready: the splash shows until then (StartupFinished).
            windowSettings.Hidden = true;

            using SDL3Shell shell = new SDL3Shell(windowSettings);
            IWindow? mainWindow = shell.MainWindow;
            if (mainWindow == null)
            {
                Console.Error.WriteLine("Editor: failed to create the OS shell window");
                return 1;
            }

            _ = EditorSplash.ApplyWindowIcon(mainWindow, dataRoot);

            // The splash, from now until the editor is ready: startup holds the main thread with
            // nothing drawn (the device, the shader compiles, the fonts, the project).
            string splashFontPath = DataRoot.DataPath(dataRoot, EmbeddedFontPath);
            EditorSplash? splash = EditorSplash.Open(shell, dataRoot, splashFontPath, default,
                $"Version {EngineVersion.Display}");
            if (splash != null)
            {
                splash.Step("Starting the graphics device", 0.05f);
            }
            else
            {
                // No splash: show the window now.
                mainWindow.Show();
            }

            config.StartupProgress = (status, progress) => splash?.Step(status, progress);
            config.StartupFinished = () =>
            {
                mainWindow.Show();
                splash?.Close();
            };

            // Validation follows the build config unless the command line says otherwise: an
            // optimized editor is for measuring, not for carrying the layer's cost.
            Result<GraphicsDevice> device =
                GpuGraphics.CreateDevice(GraphicsDeviceDesc.FromArguments(args));
            if (device.IsError)
            {
                Console.Error.WriteLine("Editor: the graphics device could not be created");
                return 1;
            }

            // THE BEEF TORE THE PIPELINE DOWN HERE (PipelineRegistration.Teardown, which
            // released the script surface it had published to the language cooks); neither the
            // surface nor the teardown exists in the port, so the app and the device go in the
            // order their `using` blocks say.
            using GraphicsDevice graphics = device.Value;
            using EditorApplication app = new EditorApplication(config);
            return DesktopRunner.RunApplication(app, shell, graphics);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// Started with no project: the launcher started in the editor's place. 1 (said on the console)
    /// when none is found or it does not start.
    private static int StartLauncher(EditorAppConfig config)
    {
        if (!LauncherLocation.Find(config.LauncherPath, new EditorRegistry(
            EditorRegistry.DefaultPath()), config.DataRoot, out string launcher))
        {
            Console.Error.WriteLine("Editor: no project was given and no launcher was found "
                + $"(build {LauncherLocation.ExecutableName}, or pass --project <dir>)");
            return 1;
        }

        if (!config.Launch!(launcher, []))
        {
            Console.Error.WriteLine($"Editor: the launcher ({launcher}) did not start");
            return 1;
        }

        GlobalLogger.Log(LogLevel.Information, $"Editor: no project, {launcher} started");
        return 0;
    }

    /// The positional project directory, then the flags.
    private static void ReadCommandLine(string[] args, EditorAppConfig config)
    {
        if ((args.Length > 0) && !args[0].StartsWith('-'))
        {
            config.ProjectDirectory = args[0];
        }

        for (int i = 0; i < (args.Length - 1); i++)
        {
            switch (args[i])
            {
                case "--project":
                    config.ProjectDirectory = args[i + 1];
                    break;

                case "--project-name":
                    // The name a bare folder's new project takes (the launcher's New Project).
                    config.ProjectName = args[i + 1];
                    break;

                case "--exit-after":
                    config.AutoExitSeconds = Seconds(args[i + 1]);
                    break;

                case "--rebuild-after":
                    config.AutoRebuildSeconds = Seconds(args[i + 1]);
                    break;

                case "--screenshot":
                    config.ScreenshotPath = args[i + 1];
                    break;

                case "--screenshot-after":
                    config.ScreenshotAfterSeconds = Seconds(args[i + 1]);
                    break;

                case "--launcher":
                    config.LauncherPath = args[i + 1];
                    break;

                case "--mcp-allow-path":
                    config.McpAllowedFolders.Add(args[i + 1]);
                    break;

                case "--mcp-port":
                    config.McpPort = uint.TryParse(args[i + 1], CultureInfo.InvariantCulture,
                        out uint port) ? port : 0;

                    // Naming a port means serving on it.
                    config.McpEnabled = true;
                    break;

                default:
                    break;
            }
        }

        foreach (string arg in args)
        {
            switch (arg)
            {
                case "--seed":
                    // A scaffolded project also gets the starter content.
                    config.SeedOnScaffold = true;
                    break;

                case "--restamp":
                    config.Restamp = true;
                    break;

                case "--screenshot-exit":
                    config.ScreenshotExit = true;
                    break;

                case "--mcp":
                    // The MCP host for this run, whatever the preference says.
                    config.McpEnabled = true;
                    break;

                case "--mesh-scene":
                    config.MeshScenes = true;
                    break;

                case "--no-mesh-scene":
                    config.MeshScenes = false;
                    break;

                default:
                    break;
            }
        }
    }

    private static float Seconds(string text) =>
        float.TryParse(text, CultureInfo.InvariantCulture, out float value) ? value : 0.0f;
}
