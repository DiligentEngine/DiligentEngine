namespace Diligent.Editor.App;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Look;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.Graphics;
using Diligent.RHI;
using Diligent.RHI.Capture;
using Diligent.Runtime.Client;
using Diligent.VFS;
using static Diligent.Xml.Serialization.XmlFormat;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

/// What the launcher runs with: the command line's choices and the files it keeps. Every path left
/// empty is the user's own.
public sealed class LauncherConfig
{
    /// The data root the launcher's look is read from; the folder above it is the checkout whose
    /// editor opens a project.
    public string DataRoot = string.Empty;

    /// The recent list (ProjectsStore.DefaultPath).
    public string ProjectsPath = string.Empty;

    /// The editor's store, read for the look and, once, the recent list
    /// (ProjectsStore.DefaultEditorSettingsPath).
    public string EditorSettingsPath = string.Empty;

    /// The user's theme overrides' folder (&lt;user-data&gt;/theme).
    public string ThemeFolder = string.Empty;

    /// --open: a project opened as the launcher starts; empty: none.
    public string OpenProject = string.Empty;

    /// --page: the tab shown first (Projects, Samples, Editors, Setup).
    public LauncherPage Page = LauncherPage.Projects;

    /// --release-files: where the Samples and Editors tabs read the release's files (the Editors
    /// tab its releases.json there, in GitHub's form); empty: the releases.
    public string ReleaseFiles = string.Empty;

    /// The editors this user has (EditorRegistry.DefaultPath).
    public string EditorsPath = string.Empty;

    /// Where editors are installed (EditorRegistry.ManagedDirectory).
    public string EditorsDirectory = string.Empty;

    /// The launcher recorded as the one that ran last; empty: this program's executable.
    public string LauncherPath = string.Empty;

    /// The user's NuGet configuration, which Setup reads for a stored token; empty: NuGet's own.
    public string NugetConfigPath = string.Empty;

    /// What Setup runs the dotnet tool through; null: the tool itself.
    public ToolRunner? Tools;

    /// --screenshot: the window as a PNG once it has drawn; empty: none.
    public string ScreenshotPath = string.Empty;

    /// --screenshot-after: the screenshot waits this many seconds of run time, for a page that
    /// fills itself off the frame (Setup's checks, the releases); 0: the first frame.
    public float ScreenshotAfterSeconds;

    /// --screenshot-exit: quit once the screenshot is written, or failed.
    public bool ScreenshotExit;

    /// --exit-after: quit after this many seconds; 0: never.
    public float ExitAfterSeconds;

    /// Starts an editor with its arguments, true when it started. Null: a process of its own.
    public Func<string, IReadOnlyList<string>, bool>? Launch;

    /// Each path left empty set to the user's own.
    public void ResolveUserPaths()
    {
        if (ProjectsPath.Length == 0)
        {
            ProjectsPath = ProjectsStore.DefaultPath();
        }

        if (EditorSettingsPath.Length == 0)
        {
            EditorSettingsPath = ProjectsStore.DefaultEditorSettingsPath();
        }

        if (ThemeFolder.Length == 0)
        {
            ThemeFolder = CorePath.Join(SystemPaths.GetUserDataDirectory(),
                EditorLookHost.ThemeFolder);
        }

        if (EditorsPath.Length == 0)
        {
            EditorsPath = EditorRegistry.DefaultPath();
        }

        if (EditorsDirectory.Length == 0)
        {
            EditorsDirectory = EditorRegistry.ManagedDirectory();
        }

        if (LauncherPath.Length == 0)
        {
            LauncherPath = Environment.ProcessPath ?? string.Empty;
        }
    }
}

/// The launcher's pages, one a tab.
public enum LauncherPage
{
    Projects,
    Samples,
    Editors,
    Setup,
}

/// The launcher: one window with the editor's look over the project manager (ProjectManagerApp),
/// the recent list in projects.xml (taken once from the editor's store). Opening a project starts
/// the editor built in the checkout the launcher's data sits in, with the project, records the open
/// and stays; New Project starts it on the new project's folder, which the editor makes with the
/// starter content.
///
/// Start is the headless half (the store and the manager), which a test drives with no window;
/// OnStartup adds the window.
public sealed class LauncherProgram : IApplication, IDisposable
{
    private readonly LauncherConfig m_config;

    private readonly SettingsStore m_store = new SettingsStore();

    private readonly ProjectsStore m_projects;

    private readonly ProjectManagerController m_controller;

    private readonly ReleaseAccess m_release;

    private readonly EditorRegistry m_registry;

    private readonly EditorManager m_editors;

    private readonly SetupChecks m_setup;

    private readonly EditorLookHost m_look = new EditorLookHost();

    private readonly ScreenshotCapture m_capture = new ScreenshotCapture();

    /// False when projects.xml did not read: the list then is never saved over it.
    private bool m_storeWritable = true;

    private ProjectManagerApp? m_app;

    /// The data mount the look reads; kept while the look is open.
    private NativeFileSystem? m_data;

    /// The manager's screen over the window's root.
    private Node? m_screen;

    /// Borrowed; null when run headless.
    private IApplicationHost? m_host;

    private float m_elapsed;

    private bool m_shotFired;

    public LauncherProgram(LauncherConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        m_config = config;
        m_config.ResolveUserPaths();
        m_projects = new ProjectsStore(m_config.ProjectsPath, m_config.EditorSettingsPath);
        m_controller = new ProjectManagerController(m_store);
        m_release = new ReleaseAccess(m_config.ReleaseFiles);
        m_registry = new EditorRegistry(m_config.EditorsPath);
        EditorManagerConfig editors = new EditorManagerConfig
        {
            Http = m_release.Client,
            EditorsDirectory = m_config.EditorsDirectory,
        };
        if (m_release.Overridden)
        {
            // The release files' folder or server stands in for every release: its releases.json
            // is the list, and each file a release names is fetched from it.
            editors.ReleasesUrl = m_release.FileUrl("releases.json");
            editors.AssetUrl = (tag, file, published) => m_release.FileUrl(file);
        }

        m_editors = new EditorManager(editors, m_registry, m_controller);
        m_setup = new SetupChecks(new SetupChecksConfig
        {
            Run = m_config.Tools,
            Registry = m_registry,
            EditorSettingsPath = m_config.EditorSettingsPath,
            NugetConfigPath = m_config.NugetConfigPath,
        });
    }

    /// The manager; null until Start.
    public ProjectManagerApp? App => m_app;

    /// The recent list the manager shows.
    public ProjectManagerController Projects => m_controller;

    /// The editors the Editors tab shows.
    public EditorManager Editors => m_editors;

    /// What the Setup tab shows.
    public SetupChecks Setup => m_setup;

    /// The last Start took the recent list from the editor's store.
    public bool Migrated => m_projects.Migrated;

    /// It has asked to exit (the command line's time is up, or its screenshot is taken).
    public bool ExitRequested { get; private set; }

    public RenderWindowDesc MainRenderWindow => EditorLookHost.WindowDesc();

    /// The checkout the data root sits in: the folder above it.
    public string Checkout => (m_config.DataRoot.Length == 0)
        ? string.Empty
        : new string(CorePath.Parent(m_config.DataRoot));

    /// The headless half: the section types registered, the recent list read (taken from the
    /// editor's store the first time), this launcher recorded as the last to run and the checkout
    /// it runs from listed among the editors, and the manager made. Once.
    public void Start()
    {
        if (m_app != null)
        {
            return;
        }

        EditorProjectsSerializables.Register();
        EditorLookSerializables.RegisterAll();
        if (m_projects.Load(m_store).IsError)
        {
            m_storeWritable = false;
            GlobalLogger.Log(LogLevel.Error,
                $"Launcher: {m_config.ProjectsPath} did not read; the list is not saved over it");
        }
        else if (m_projects.Migrated)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Launcher: the recent projects were taken from {m_config.EditorSettingsPath} into {m_config.ProjectsPath}");
        }

        if ((m_config.LauncherPath.Length > 0)
            && m_registry.RecordLauncher(m_config.LauncherPath).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Launcher: {m_config.EditorsPath} could not record this launcher");
        }

        // A checkout's launcher lists the checkout's editor; nothing for a launcher that ships.
        string checkout = Checkout;
        if ((checkout.Length > 0)
            && FileSystem.FileExists(CorePath.Join(checkout, EditorInfo.VersionFile))
            && m_registry.Adopt(checkout).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Launcher: {m_config.EditorsPath} could not list the checkout {checkout}");
        }

        m_app = new ProjectManagerApp(AppServices());
    }

    /// The appearance preferences the editor's store holds: the editor's defaults when it has none
    /// or does not read.
    public static EditorLook ReadLook(string editorSettingsPath)
    {
        ArgumentNullException.ThrowIfNull(editorSettingsPath);
        SettingsStore store = new SettingsStore();
        if (FileSystem.FileExists(editorSettingsPath))
        {
            using FileStream stream = new FileStream(editorSettingsPath, FileMode.Read);
            SerializableRegistry types = new SerializableRegistry();
            EditorLookSerializables.RegisterAll(types);
            if (stream.IsValid && store.Load(stream, XmlSerializerFactory(), types, true).IsError)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Launcher: {editorSettingsPath} did not read; the editor's default look");
            }
        }

        EditorLook look = new EditorLook();
        look.ReadFrom(store.Find<EditorUiSettings>());
        return look;
    }

    public void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        m_host = host;
        Start();
        if (m_config.DataRoot.Length > 0)
        {
            m_data = new NativeFileSystem(m_config.DataRoot);
            if (m_look.Open(host, m_data, m_config.DataRoot, ReadLook(m_config.EditorSettingsPath),
                string.Empty, m_config.ThemeFolder))
            {
                m_look.Attach();
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error, $"Launcher: the window has no interface");
            }
        }

        m_app!.Enter();
        if (m_config.Page == LauncherPage.Samples)
        {
            m_app.View?.ShowSamples(true);
        }
        else if (m_config.Page == LauncherPage.Editors)
        {
            m_app.View?.ShowEditors();
        }
        else if (m_config.Page == LauncherPage.Setup)
        {
            m_app.View?.ShowSetup();
        }

        if (m_config.OpenProject.Length > 0)
        {
            m_app.OpenFrom(m_config.OpenProject);
        }
    }

    public void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);
        IDevice? device = host.Graphics?.Raw;

        // Recorded last frame: written once the GPU has run the copy.
        if (m_capture.Recorded && (device != null))
        {
            device.WaitIdle();
            Diligent.Image.Image written = new Diligent.Image.Image();
            if (m_capture.Complete(device, written).IsOk)
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Launcher: the screenshot is at {m_config.ScreenshotPath}");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Launcher: the screenshot {m_config.ScreenshotPath} failed");
            }

            if (m_config.ScreenshotExit)
            {
                RequestExit();
            }
        }

        // --release-files <folder>: before the client asks again.
        m_release.Pump();
        m_app?.Tick();
        m_look.Update(deltaTime);
        m_elapsed += deltaTime;
        if ((m_config.ExitAfterSeconds > 0.0f) && (m_elapsed >= m_config.ExitAfterSeconds))
        {
            RequestExit();
        }

        if ((m_config.ScreenshotPath.Length > 0) && !m_shotFired
            && (m_elapsed >= m_config.ScreenshotAfterSeconds))
        {
            // One shot: the next frame records it.
            m_shotFired = true;
            m_capture.Request(m_config.ScreenshotPath);
        }
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);
        m_look.Render(ref frame);

        // The finished backbuffer, the GUI included, when a screenshot is armed.
        IDevice? device = host.Graphics?.Raw;
        if (m_capture.Armed && frame.Valid && (frame.Window != null)
            && (frame.Window == host.MainRenderWindow) && (frame.Encoder != null)
            && (device != null)
            && !m_capture.Record(device, frame.Encoder, frame.Backbuffer,
                frame.Window.Swap!.Format, frame.Width, frame.Height)
            && m_config.ScreenshotExit)
        {
            // It cannot be taken: the capture said why.
            RequestExit();
        }
    }

    public void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host.Graphics?.Raw != null)
        {
            // The readback buffer, while the device lives.
            m_capture.Release(host.Graphics.Raw);
        }

        Dispose();
    }

    /// The manager's dialogs closed and its downloads let go while the window is there, then the
    /// window's interface.
    public void Dispose()
    {
        m_app?.Detach();
        m_app?.View?.Detach();
        m_app = null;
        ShowScreen(null);
        m_editors.Dispose();
        m_setup.Dispose();
        m_release.Dispose();
        m_look.Close();
        m_data = null;
        m_host = null;
    }

    private ProjectManagerAppServices AppServices()
    {
        ProjectManagerAppServices services = new ProjectManagerAppServices
        {
            Program = "Launcher",
            Projects = m_controller,
            Root = () => m_look.Root,
            Dialogs = () => m_host?.Shell?.Dialogs,
            ShowScreen = ShowScreen,
            LoadMarkup = m_look.LoadMarkup,
            StoreChanged = SaveStore,
            Http = m_release.Client,
            Registry = m_registry,
            Open = OpenInEditor,
            Create = CreateInEditor,
            Editors = m_editors,
            Setup = m_setup,
        };
        if (m_release.Overridden)
        {
            services.ReleaseFile = m_release.FileUrl;
            services.OpenOnSamples = true;
        }

        return services;
    }

    /// The recent list written to projects.xml, unless that did not read.
    private void SaveStore()
    {
        if (m_storeWritable && m_projects.Save(m_store).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Launcher: {m_config.ProjectsPath} could not be written");
        }
    }

    /// The project in `directory` recorded and opened in `editor`, which stamps it with its own
    /// engine as it opens when `restamp` says so (--restamp). False (said in the log) when it does
    /// not read, or the editor does not start.
    public bool OpenInEditor(string directory, EditorInfo editor, bool restamp)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ProjectSettings settings = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(directory, settings).IsError)
        {
            GlobalLogger.Log(LogLevel.Error, $"Launcher: {directory} holds no project that reads");
            return false;
        }

        // Recorded before the editor starts, which reads the list as it starts; with the version
        // it will have once the editor has stamped it.
        m_controller.NoteOpened(directory, settings.Name,
            restamp ? editor.Version : settings.EngineVersion);
        SaveStore();
        List<string> arguments = ["--project", directory];
        if (restamp)
        {
            arguments.Add("--restamp");
        }

        return LaunchEditor(editor, arguments);
    }

    /// New Project: the project the game template just made in `directory` recorded and opened
    /// in `editor`, which fills it with the starter content (--seed). False (said in the log) when
    /// it does not read, or the editor does not start.
    public bool CreateInEditor(string directory, EditorInfo editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ProjectSettings settings = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(directory, settings).IsError)
        {
            GlobalLogger.Log(LogLevel.Error, $"Launcher: {directory} holds no project that reads");
            return false;
        }

        m_controller.NoteOpened(directory, settings.Name, settings.EngineVersion);
        SaveStore();
        return LaunchEditor(editor, ["--project", directory, "--seed"]);
    }

    /// `editor` started with `arguments` and this launcher, which its Close Project hands back to;
    /// the editor finds its own data. False (said in the log) when it does not start.
    private bool LaunchEditor(EditorInfo editor, List<string> arguments)
    {
        if (m_config.LauncherPath.Length > 0)
        {
            arguments.Add("--launcher");
            arguments.Add(EditorInfo.Absolute(m_config.LauncherPath));
        }

        bool started = (m_config.Launch != null)
            ? m_config.Launch(editor.Executable, arguments)
            : Diligent.Core.Process.Start(editor.Executable, arguments);
        if (!started)
        {
            GlobalLogger.Log(LogLevel.Error, $"Launcher: '{editor.Executable}' did not start");
            return false;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Launcher: {editor.Executable} ({editor.Display}) started ({arguments[1]})");
        return true;
    }

    private void RequestExit()
    {
        ExitRequested = true;
        m_host?.RequestExit();
    }

    /// The manager's screen over the window's root; null takes it away.
    private void ShowScreen(Node? screen)
    {
        if (m_screen != null)
        {
            m_screen.RemoveFromParent();
        }

        m_screen = screen;
        if ((m_screen != null) && (m_look.Root != null))
        {
            m_look.Root.AddChild(m_screen);
        }
    }
}
