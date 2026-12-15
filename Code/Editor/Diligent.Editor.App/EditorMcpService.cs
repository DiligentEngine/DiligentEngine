using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// What an EditorMcpService works over. The services are borrowed for its life; the strings and
/// callbacks are its own. The callbacks are read at each call, not at Start, so the application may
/// set them at any time.
public sealed class EditorMcpServiceServices
{
    public EditorContext? Context;

    public EditorCookService? Cook;

    public BuilderRegistry? Builders;

    /// The per-user editor settings: their EditorMcpSettings section (enabled, port, token) is the
    /// preference, and a minted token is saved with them. Required.
    public SettingsStore? UserSettings;

    /// The log capture log_read serves; without one the host is not started.
    public EditorLogBuffer? Log;

    /// The engine data root; shader_validate and the shader cook read &lt;DataRoot&gt;/Shaders.
    public string DataRoot = string.Empty;

    /// The command line's (--mcp, --mcp-port): on whatever the preference says, and a port of its
    /// own (0: the preference's).
    public bool ForceEnabled;

    public uint Port;

    /// Where the token file, the settings a minted token is saved with and the profiler's captures
    /// go. Empty: the user data directory, as the editor runs; a test points it at a scratch folder
    /// so a run leaves the user's own token alone.
    public string UserDataDirectory = string.Empty;

    /// The tools the project's plugins add; the host's server serves them while it runs. BORROWED;
    /// null: none.
    public McpPluginServices? PluginTools;

    /// The command line's --mcp-allow-path: folders the tools reach for this run only.
    public List<string> AllowedFolders { get; } = [];

    /// Asks the user about the project's MCP folders they have not answered (the host starting over
    /// a project); RecordProjectFolders takes the answer. Null: nobody is asked.
    public System.Action<EditorProject, IReadOnlyList<string>>? AskProjectFolders { get; set; }

    /// The templates folder the export operations use (it reads settings: main thread). Unset:
    /// none.
    public Func<string>? TemplatesRoot { get; set; }

    /// What an agent's create, delete and import do beside the store (the assets list, the default
    /// scene, the cook). An unset delete falls back to the database's own.
    public System.Action<AssetCreator, Instance>? OnCreated { get; set; }

    public Func<Guid, bool>? DeleteAsset { get; set; }

    public System.Action<Instance, ImportOptions?>? OnImported { get; set; }

    /// The pages, over the paths the tabs take.
    public Func<Guid, EditorPage?>? OpenPage { get; set; }

    public System.Action<EditorPage>? ClosePage { get; set; }

    /// Opens code where the Code Editor preference says (code_open).
    public Func<string, uint, uint, bool>? OpenCode { get; set; }

    /// code_reload's two halves: start a reload of the project's code, and ask whether it has
    /// ended (the editor session's).
    public CodeReloadStart? ReloadCode { get; set; }

    public CodeReloadAnswer? ReloadAnswered { get; set; }

    /// The windows' screenshots, over the application's capture (WindowToolSeams).
    public System.Action<List<uint>>? Windows { get; set; }

    public WindowToolSeams.RequestShots? RequestShots { get; set; }

    public System.Action<List<WindowShot>>? Shots { get; set; }

    /// The main window's GUI, which the input tools drive; null: none now.
    public Func<SceneRoot?>? GuiRoot { get; set; }

    /// What a file dropped on the main window does (editor_drop); false with `error` when it
    /// cannot.
    public InputToolSeams.DropPaths? DropFiles { get; set; }

    /// The tools the application adds over its other parts (the dock's layout tools, the action
    /// bridge), called on every start.
    public System.Action<McpServer>? AddTools { get; set; }

    /// What the editor shows, for host_info: "projectManager" or "editor"; null: from whether a
    /// project is open.
    public System.Action<StringBuilder>? Screen { get; set; }
}

/// The editor's MCP host over the open project, out of the application. It starts when a project
/// opens (when the user enabled it, or --mcp asked for it), minting the token the first time, with
/// the shared engine tools over the application's own services (an agent's cook, import or export
/// takes the paths the menus do) and the editor host's live additions: the pages, the windows'
/// screenshots, the profiler. The application adds the tools that need its other parts through
/// AddTools. It stops before the project's services go, and its calls are answered from Pump, once a
/// frame. The user starts and stops it from the MCP panel too: their Start runs it whatever the
/// preference says, and their Stop holds until they start it again or change the MCP preferences,
/// across the projects opened between. What agents did is kept in its activity (McpActivity), which
/// outlives the host's restarts.
public sealed class EditorMcpService : IDisposable
{
    private readonly EditorMcpServiceServices m_services;

    /// The open project, as the engine tools see it; the host only borrows it.
    private readonly ProjectSession m_session = new ProjectSession();

    /// What agents did through the host in this run.
    private readonly McpActivity m_activity = new McpActivity();

    private EditorProjectOperations? m_operations;

    /// Gone before the operations it runs through (Stop).
    private EditorMcpHost? m_host;

    /// The client that last connected, as it named itself.
    private string m_clientName = string.Empty;

    private string m_clientVersion = string.Empty;

    /// The user's Start runs the host whatever the preference says.
    private bool m_userStarted;

    public EditorMcpService(EditorMcpServiceServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    public bool IsRunning => m_host != null;

    /// The running host, or null.
    public EditorMcpHost? Host => m_host;

    /// What the host's tools work through: the open project, its plugins and their export hooks.
    public ProjectSession Session => m_session;

    /// Whether the user's Stop holds the host stopped.
    public bool IsStopHeld { get; private set; }

    /// What agents did through the host in this run. BORROWED.
    public McpActivity Activity => m_activity;

    /// The client that last connected (empty before any did).
    public string ClientName => m_clientName;

    public string ClientVersion => m_clientVersion;

    /// The port the host listens on (0: stopped).
    public ushort Port => (m_host != null) ? (ushort)m_host.BoundPort : (ushort)0;

    /// The one it starts on.
    public uint ConfiguredPort => (m_services.Port != 0)
        ? m_services.Port
        : m_services.UserSettings!.Section<EditorMcpSettings>().Port;

    /// The build identity host_info reports: the executable's write time (the About box shows the
    /// same).
    public static string BuildStamp() => Engine.Project.EngineVersion.ExecutableStamp();

    /// The host for the project manager, with no project: started when enabled and none runs, so
    /// showing the manager again never restarts one. False when it is not enabled, or could not
    /// listen.
    [RequiresUnreferencedCode("The tool surface reads assets, settings and scenes by reflection.")]
    public bool EnsureRunning() => IsRunning || Start(null);

    /// Starts the host over `project` when the preference, the command line or the user's own Start
    /// asks for it and the user's Stop does not hold, stopping a running one first: false when none
    /// asks, or it could not listen (logged: another editor may hold the port). With no project (the
    /// project manager's), the editor's own tools serve and the project's refuse.
    [RequiresUnreferencedCode("The tool surface reads assets, settings and scenes by reflection.")]
    public bool Start(EditorProject? project)
    {
        Stop();
        ArgumentNullException.ThrowIfNull(m_services.UserSettings);
        EditorMcpSettings settings = m_services.UserSettings.Section<EditorMcpSettings>();
        if (IsStopHeld
            || !(settings.Enabled || m_services.ForceEnabled || m_userStarted))
        {
            return false;
        }

        if (m_services.Log == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"MCP: no log capture was installed, the host is not started");
            return false;
        }

        string userData = UserDataDirectory();
        if (settings.Token.Length == 0)
        {
            // The first enable mints the secret once and keeps it: the token file and the
            // Preferences display stay valid across runs.
            settings.Token = EditorMcpSettings.GenerateToken();
            _ = FileSystem.CreateDirectory(userData);
            if (EditorSettingsStore.Save(new NativeFileSystem(userData),
                m_services.UserSettings).IsError)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"MCP: the minted token could not be saved to the editor settings; it changes on the next run");
            }
        }

        EngineToolPaths paths = new EngineToolPaths();
        paths.LocateShippingDocs([FileSystem.ExecutableDirectory,
            FileSystem.CurrentDirectory]);

        // shader_validate compiles against the engine's shader library under the data root.
        paths.ShaderLibrary = DataRoot.DataPath(m_services.DataRoot, "Engine/Shaders");
        m_session.Project = project;

        // The project's plugins, enabled with it, and their export hooks, for project_export.
        m_session.Plugins = m_services.Context!.Plugins;
        m_session.ExportHooks = m_services.Context.ExportHooks;

        // log_read's references, the Console's.
        m_session.LogRecognizers = m_services.Context.LogRecognizers;

        // The operations run on the application's services, so an agent's cook, import or export
        // takes the same background paths the menus do and the editor stays live. The hooks are
        // forwarded, not moved: the host starts again for every project.
        EditorProjectOperationsSeams operations = new EditorProjectOperationsSeams
        {
            Project = project,
            Context = m_services.Context,
            Cook = m_services.Cook,

            // Each step on the build lane.
            Tasks = m_services.Context.Tasks,
            Lane = m_services.Context.BuildLane,
            Builders = m_services.Builders,
            PlayerDir = BuildLayout.PlayerDirectoryBeside(FileSystem.ExecutableDirectory),
            TemplatesRoot = m_services.TemplatesRoot?.Invoke() ?? string.Empty,
            DataRoot = m_services.DataRoot,
        };
        operations.OnCreated = (creator, instance) =>
            m_services.OnCreated?.Invoke(creator, instance);

        // The shared operations fall back to the database's delete when no hook is set: only an
        // application that has its own delete is asked.
        if (m_services.DeleteAsset != null)
        {
            operations.OnDelete = id => (m_services.DeleteAsset != null)
                && m_services.DeleteAsset(id);
        }

        operations.OnImported = (primary, options) =>
            m_services.OnImported?.Invoke(primary, options);
        m_operations = new EditorProjectOperations(operations);
        m_host = new EditorMcpHost(m_services.Context, m_session, m_services.Log,
            m_services.Builders!, m_services.Context.Importers, paths, m_operations,
            BuildStamp());

        // Where the tools may read and write by a path an agent gives: the project and the folders
        // outside it the user approved for it, the user-data and temp folders, the engine's data
        // root, the folders the user allowed in the settings, and those this run was started with.
        McpPathPolicy allowed = m_host.Server.Paths;
        ApplyProjectPaths(project);
        allowed.AddStandardFolders();
        allowed.AddFolder(userData);

        // The engine's own data (its fonts, say).
        allowed.AddFolder(m_services.DataRoot);
        foreach (string folder in settings.AllowedFolders)
        {
            allowed.AddFolder(folder);
        }

        foreach (string folder in m_services.AllowedFolders)
        {
            allowed.AddFolder(folder);
        }

        EditorContext context = m_services.Context;
        m_host.OnCall = report =>
        {
            m_activity.Record(report, LocalNow());
            if (report.Phase == ToolCallPhase.Finished)
            {
                context.SetStatus(string.Create(CultureInfo.InvariantCulture,
                    $"MCP: {report.Tool} {(report.IsError ? "failed" : "done")}"));
            }
        };

        if (m_services.Screen != null)
        {
            m_host.Screen = outScreen => m_services.Screen?.Invoke(outScreen);
        }

        // This host's live additions: the pages, over the same open and close paths the tabs take.
        PageToolSeams pages = new PageToolSeams
        {
            Context = m_services.Context,
        };
        pages.OpenPage = id => m_services.OpenPage?.Invoke(id);
        pages.ClosePage = page => m_services.ClosePage?.Invoke(page);
        pages.HasProject = () => m_session.Project != null;
        pages.OpenCode = (file, line, column) => (m_services.OpenCode != null)
            && m_services.OpenCode(file, line, column);
        pages.ReloadCode = m_services.ReloadCode;
        pages.ReloadAnswered = m_services.ReloadAnswered;
        EditorPageTools.Register(m_host.Server, pages);

        // editor_screenshot, over the same capture as View > Screenshot.
        WindowToolSeams windows = new WindowToolSeams();
        windows.Windows = outWindows => m_services.Windows?.Invoke(outWindows);
        windows.Request = requests => m_services.RequestShots?.Invoke(requests);
        windows.Shots = outShots => m_services.Shots?.Invoke(outShots);
        EditorWindowTools.Register(m_host.Server, windows);

        // editor_find, editor_click and the other hands: the main window's GUI, driven as a user
        // would.
        InputToolSeams input = new InputToolSeams();
        input.Root = () => m_services.GuiRoot?.Invoke();
        input.Drop = (dropped, error) => (m_services.DropFiles != null)
            && m_services.DropFiles(dropped, error);
        EditorInputTools.Register(m_host.Server, input);

        // profiler_capture: the process's recorder, which the host advances after each frame.
        ProfilerToolSeams profiler = new ProfilerToolSeams
        {
            Profiler = GlobalProfiler.Current,
            Recorder = CaptureRecorder.Process,
            Folder = CorePath.Join(userData, "profiles"),
        };

        // Its captures' names and header.
        CaptureRecorder.Process.SetApplication("Editor");
        EditorProfilerTools.Register(m_host.Server, profiler);
        m_services.AddTools?.Invoke(m_host.Server);

        // The project's plugins' tools, last, so none takes a name the editor's own tools hold.
        m_services.PluginTools?.AttachServer(m_host.Server, m_session);

        EditorMcpHostConfig config = new EditorMcpHostConfig
        {
            Port = (ushort)((m_services.Port != 0) ? m_services.Port : settings.Port),
            Token = settings.Token,
            TokenFileDirectory = userData,
        };
        if (!m_host.Start(config))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"MCP: could not listen on 127.0.0.1:{config.Port}, another editor may hold the port; pass --mcp-port <n> or change it in Preferences");
            Stop();
            return false;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"MCP: listening on 127.0.0.1:{m_host.BoundPort} (the token is in <user-data>/{EditorMcpHost.TokenFileName})");
        context.SetStatus(string.Create(CultureInfo.InvariantCulture,
            $"MCP host on 127.0.0.1:{m_host.BoundPort}"));
        m_activity.RecordEvent(string.Create(CultureInfo.InvariantCulture,
            $"Listening on 127.0.0.1:{m_host.BoundPort}"), LocalNow());
        m_clientName = string.Empty;
        m_clientVersion = string.Empty;
        return true;
    }

    /// The user's Start (the MCP panel's): runs the host over `project` whatever the preference
    /// says, until the user stops it. False when it could not listen.
    [RequiresUnreferencedCode("The tool surface reads assets, settings and scenes by reflection.")]
    public bool StartByUser(EditorProject? project)
    {
        IsStopHeld = false;
        m_userStarted = true;
        return Start(project);
    }

    /// The user's Stop: the host stops and stays stopped, over every project opened, until the user
    /// starts it again or changes the MCP preferences.
    public void StopByUser()
    {
        m_userStarted = false;
        IsStopHeld = true;
        Stop();
    }

    /// The MCP preferences changed: the user's own Start or Stop no longer holds, and the host
    /// follows the preferences again over `project`.
    [RequiresUnreferencedCode("The tool surface reads assets, settings and scenes by reflection.")]
    public void Restart(EditorProject? project)
    {
        m_userStarted = false;
        IsStopHeld = false;
        _ = Start(project);
    }

    /// The command that wires an agent (Claude Code) to the running host, with its token; nothing
    /// while stopped.
    public string ConnectCommand()
    {
        if (m_host == null)
        {
            return string.Empty;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"claude mcp add --transport http engine-editor http://127.0.0.1:{m_host.BoundPort}/mcp --header \"Authorization: Bearer {m_services.UserSettings!.Section<EditorMcpSettings>().Token}\"");
    }

    /// Stops and releases the host, before the project's services go: a waiting agent sees its
    /// connection close. Nothing when none runs.
    /// Dispose by another name: Stop releases the host, which the editor does in its own order
    /// (no agent call may run against services that are going away).
    public void Dispose() => Stop();

    public void Stop()
    {
        if ((m_host != null) && m_host.IsRunning)
        {
            // A host that never listened has nothing to stop.
            m_activity.HostStopped(LocalNow());
        }

        if ((m_host != null) && (m_services.PluginTools != null))
        {
            // Its plugins' tools leave before it goes.
            m_services.PluginTools.DetachServer(m_host.Server);
        }

        m_host?.Dispose();
        m_host = null;
        m_operations = null;
        m_session.Project = null;
        m_session.Plugins = null;
        m_session.ExportHooks = null;
        m_session.LogRecognizers = null;
    }

    /// Each frame, on the main thread: the calls that arrived are answered here, so a tool may touch
    /// anything the editor owns.
    public void Pump()
    {
        if (m_host == null)
        {
            return;
        }

        m_host.Pump();

        // A client that initialized since: recorded once per change of who it is.
        McpServer server = m_host.Server;
        if ((server.ClientName.Length > 0)
            && ((server.ClientName != m_clientName)
                || (server.ClientVersion != m_clientVersion)))
        {
            m_clientName = server.ClientName;
            m_clientVersion = server.ClientVersion;
            StringBuilder line = new StringBuilder(m_clientName);
            if (m_clientVersion.Length > 0)
            {
                _ = line.Append(CultureInfo.InvariantCulture, $" {m_clientVersion}");
            }

            _ = line.Append(" connected");
            m_activity.RecordEvent(line.ToString(), LocalNow());
        }
    }

    /// Records the user's answer on `folders` of `project` (yes lets the tools reach them, no keeps
    /// them out; either is not asked again) in &lt;user-data&gt;/mcp-folders.xml, and applies it to the
    /// running host. False when the answers could not be saved.
    public bool RecordProjectFolders(EditorProject project, IReadOnlyList<string> folders,
        bool allowed)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(folders);
        NativeFileSystem root = new NativeFileSystem(UserDataDirectory());
        SettingsStore store = new SettingsStore();
        if (McpFolders.Load(root, store).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"MCP: {McpFolders.FileName} does not read; the answer is not saved");
            return false;
        }

        string projectKey = McpFolders.ProjectKey(project.Directory);
        McpFolderAnswers answers = store.Section<McpFolderAnswers>();
        foreach (string folder in folders)
        {
            answers.Record(projectKey, folder, allowed);
        }

        if (McpFolders.Save(root, store).IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"MCP: could not save {McpFolders.FileName}");
            return false;
        }

        if ((m_host != null) && (m_session.Project == project))
        {
            McpFolderStanding standing = new McpFolderStanding();
            McpFolders.Stand(answers, project.Directory, project.Settings, standing);
            m_host.Server.Paths.SetProject(project.Directory, standing.Approved);
        }

        return true;
    }

    /// The local time now, in seconds since 1970 (CivilTimeOf reads it).
    private static long LocalNow()
    {
        long now = WallClock.UnixTime;
        return now + WallClock.GetLocalTimeOffset(now);
    }

    /// The open project's folder and the folders outside it the user approved for it (the project's
    /// McpFolders, as answered in &lt;user-data&gt;/mcp-folders.xml).
    private void ApplyProjectPaths(EditorProject? project)
    {
        McpPathPolicy allowed = m_host!.Server.Paths;
        if (project == null)
        {
            allowed.SetProject(string.Empty);
            return;
        }

        McpFolderStanding folders = new McpFolderStanding();
        McpFolders.Stand(UserDataDirectory(), project.Directory, project.Settings, folders);
        allowed.SetProject(project.Directory, folders.Approved);
        if ((folders.Unanswered.Count > 0) && (m_services.AskProjectFolders != null))
        {
            m_services.AskProjectFolders(project, folders.Unanswered);
        }
    }

    /// The services' directory, or the user data directory when they name none.
    private string UserDataDirectory() =>
        (m_services.UserDataDirectory.Length == 0)
            ? SystemPaths.GetUserDataDirectory()
            : m_services.UserDataDirectory;
}
