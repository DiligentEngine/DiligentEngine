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
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Project;
using Diligent.Fonts;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Http;
using Diligent.Http.Client;
using Diligent.Net.Tls;
using Diligent.Net.Tls.MbedTls;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// The editor as a runtime IApplication. It keeps the lifecycle alone: it configures the engine,
/// starts its parts in order, hands each frame to them and shuts them down. The parts are their own
/// files: the window and its GUI (EditorWindow), its dock (EditorDock), the Assets panel and the
/// Console in it (AssetsView, LogView), the pages in it (EditorPages), its menu bar (ActionMenuBar)
/// and keys (ActionShortcuts), the open project (EditorSession), export (EditorExport), asset
/// creation (EditorAssetCreation), files imported (AssetImport, reviewed in ImportWindow), the MCP
/// host (EditorMcpService), the project manager over the window while no project is open
/// (ProjectManagerMode) and the editor-wide actions (EditorAppActions). Underneath are the
/// EditorContext and the services from Editor.Core and Editor.Project, and the EMBEDDED runtime
/// every scene, preview and Game tab is hosted in: the same DefaultApplication the player runs.
///
/// A project's packages are compiled into its own build, never loaded into this editor: Project >
/// Build Project makes that build and Open With This Build moves the project to it.
public sealed class EditorApplication : IApplication, IDisposable
{
    private readonly EditorAppConfig m_config;

    /// The one source every page factory asks for PageServices (the registrations borrow it).
    private readonly AssetPageServicesSource m_pageServices;

    /// The code pages' languages, read through the window's resources.
    private readonly CodeLanguages m_codeLanguages;

    // The services the parts share.
    private readonly EditorContext m_context = new EditorContext();

    /// Exe-assembled (RegisterEditors).
    private readonly BuilderRegistry m_builders = new BuilderRegistry();

    private readonly EditorCookService m_cookService = new EditorCookService();

    /// Per project (the session configures it).
    private readonly ThumbnailService m_thumbnailService = new ThumbnailService();

    /// The per-user editor preferences, &lt;user-data&gt;/editor.settings.xml.
    private readonly SettingsStore m_editorSettings = new SettingsStore();

    /// ANDROID_HOME and JAVA_HOME as the editor was started with them, which Preferences' SDK and
    /// JDK folders stand in for while set.
    private readonly ExportToolEnvironment m_inheritedTools = new ExportToolEnvironment();

    /// The user's registry of projects.
    private readonly ProjectManagerController m_projectManager;

    private readonly EditorWindow m_window = new EditorWindow();

    private readonly EditorDock m_dock = new EditorDock();

    /// Made with the application: every frame hands them its hooks, a window or not.
    private readonly EditorPages m_pages;

    /// Where code opens (the Code Editor preference); made with the pages.
    private readonly EditorCodeOpener m_codeOpener;

    /// The open project's recognizers, in the context's.
    private readonly List<ulong> m_logRecognizers = [];

    /// Rename, duplicate, delete, cook: the assets browser's and an agent's.
    private readonly AssetOperations m_assetOps;

    /// Files into the project (a drop, Import...).
    private readonly AssetImport m_assetImport;

    private readonly EditorAssetCreation m_creation;

    /// The MCP tools the project's plugins add through their Tooling parts: attached to each
    /// project's plugin host by the session, and serving the MCP host's server while it runs.
    private readonly McpPluginServices m_mcpPluginTools = new McpPluginServices();

    /// The open project.
    private readonly EditorSession m_session;

    /// The project manager while no project is open.
    private readonly ProjectManagerMode m_managerMode;

    /// Screenshots of the editor's windows: --screenshot, editor_screenshot, View > Screenshot.
    private readonly EditorWindowCapture m_windowCapture = new EditorWindowCapture();

    // The embedded runtime: gameplay subsystems and all scene hosting live here.
    private readonly SubsystemManager m_runtimeContext = new SubsystemManager();

    /// Borrowed.
    private IApplicationHost? m_host;

    /// Borrowed; the executable injects it.
    private ISceneRenderer? m_sceneRenderer;

    /// OnStartup got past its window check: what it set up, OnShutdown takes down.
    private bool m_started;

    /// The per-user disk cache for distance-field font bakes.
    private FontAtlasDiskCache? m_fontAtlasCache;

    /// The data mount: the data root with the plugins' Data/ laid over it, which the editor's own
    /// files and the embedded application both read (made in OnStartup).
    private LayeredFileSystem? m_dataMount;

    private EmbeddedApplicationHost? m_embeddedHost;

    private DefaultApplication? m_embeddedApp;

    /// The frame's menu bar, from the actions: made in OnStartup once they are all declared.
    private ActionMenuBar? m_menus;

    /// The actions' keys in the GUI's keymap, made with the menu bar.
    private ActionShortcuts? m_shortcuts;

    /// Every action by name (View > Command Palette), made the first time it opens.
    private CommandPalette? m_palette;

    /// Edit > Preferences, made the first time it opens.
    private EditorPreferencesDialog? m_preferences;

    /// A type's icon, asked of the type; made with the slots' table.
    private EditorIcons? m_typeIcons;

    /// The one picker (paths, groups, components), made the first time it shows.
    private Picker? m_picker;

    /// An asset slot's picker, made the first time it shows.
    private AssetPickerWindow? m_assetPicker;

    /// Create Asset, while open (and after, until the next one opens).
    private AssetCreate? m_createAsset;

    /// The name prompt, while open (and after, until the next).
    private NamePrompt? m_namePrompt;

    /// Add Native Code's dialog, while open (and after, until the next).
    private NativeCodeDialog? m_nativeCodeDialog;

    /// What an asset slot asks of the editor, made the first time a slot needs it.
    private ResourceRefServices? m_refs;

    /// The import's review, made the first time one needs it.
    private ImportWindow? m_importWindow;

    /// Project > Project Settings, made the first time it opens; its slots borrow m_refs.
    private ProjectSettingsDialog? m_projectSettings;

    /// The Project panel while a project is open (made with its markup when one opens).
    private ProjectHomeView? m_home;

    /// The Console panel's content, made with the dock.
    private LogView? m_console;

    /// The Profiler page's content, made with the dock.
    private ProfilerPanel? m_profiler;

    /// The MCP panel's content, made with the dock.
    private McpPanel? m_mcpPanel;

    /// The Assets panel's content, made with the dock.
    private AssetsView? m_assets;

    /// The last log entry the Console took.
    private ulong m_logSequence;

    /// Started with the editor.
    private EditorExport? m_export;

    /// Project > Export (its project's presets, EditorExport's), made again for each project.
    private ExportDialog? m_exportDialog;

    /// The project m_exportDialog edits. Borrowed: compared, never reached.
    private EditorProject? m_exportProject;

    /// Edit > Export Templates, made the first time it opens.
    private TemplatesDialog? m_templates;

    private EditorMcpService? m_mcp;

    /// The Samples tab's network: Mbed TLS for https, the system's roots, the platform's client.
    private ITlsBackend? m_tls;

    private IHttpClient? m_http;

    /// --release-files &lt;folder&gt;, served on loopback.
    private HttpServer? m_releaseFiles;

    /// The window's focus listener's token (0: none), which has Content/ looked at on a return.
    private uint m_focusListener;

    /// The auto-exit, auto-rebuild and screenshot accumulator.
    private float m_elapsed;

    /// The --screenshot one shot is armed.
    private bool m_screenshotFired;

    /// View > Screenshot: tell the user when it is written.
    private bool m_announceScreenshot;

    private bool m_autoRebuilt;

    /// OnStartup is running: its steps go to the splash.
    private bool m_starting;

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public EditorApplication(EditorAppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        m_config = config;
        m_pageServices = new AssetPageServicesSource(PageServices);
        m_codeLanguages = new CodeLanguages(ReadDataText);
        m_projectManager = new ProjectManagerController(m_editorSettings);

        // Thumbnails are reachable from the constructor on: the registration block, where each
        // domain folds its thumbnail generator in, runs before the project opens.
        m_context.Thumbnails = m_thumbnailService;

        // A thumbnail ready is told to the views showing thumbnails (the assets browser).
        m_thumbnailService.OnThumbnailReady = id => m_context.NotifyThumbnailReady(id);
        m_pages = new EditorPages(PagesServices());

        // Code the user opens goes where the Code Editor preference says; a code asset opened from
        // the browser or a slot takes that way too (page_open opens the pages directly).
        EditorCodeOpenerServices code = new EditorCodeOpenerServices
        {
            Context = m_context,
            OpenPage = instance => m_pages.Open(instance),
            OpenFile = file => m_pages.OpenFile(file),
            BeforeLaunch = () => KeepCodeTooling(false),
            ShowFolder = folder => ShellDialogs()?.OpenPath(folder),
        };
        m_codeOpener = new EditorCodeOpener(code);
        m_context.OpenCode = (file, line, column) => m_codeOpener.Open(file, line, column);
        _ = m_context.AddOpenAssetInterceptor(instance => m_codeOpener.OpenAsset(instance));

        // A log line's file opens where code opens; its asset is selected in the Assets panel, and
        // opened on a double click.
        m_context.SetLogReferenceHandler(LogReference.Source, (reference, open) =>
        {
            uint line = 0;
            uint column = 0;
            if (uint.TryParse(reference.Field(1), CultureInfo.InvariantCulture,
                out uint parsedLine))
            {
                line = parsedLine;
            }

            if (uint.TryParse(reference.Field(2), CultureInfo.InvariantCulture,
                out uint parsedColumn))
            {
                column = parsedColumn;
            }

            // A script may name its file by its source path.
            string file = reference.Field(0);
            if (!CorePath.IsAbsolute(file) && (m_context.Project != null))
            {
                file = m_context.Project.SourceFile(file);
            }

            _ = m_codeOpener.Open(file, line, column);
        });
        m_context.SetLogReferenceHandler(LogReference.Asset, (reference, open) =>
        {
            if (!Guid.TryParse(reference.Field(0), out Guid id))
            {
                return;
            }

            if (open && (m_context.OpenAsset != null))
            {
                m_context.OpenAsset(id);
            }
            else
            {
                m_context.RevealAsset?.Invoke(id);
            }
        });
        m_assetOps = new AssetOperations(AssetOpsServices());
        m_assetImport = new AssetImport(new AssetImportServices
        {
            Context = m_context,
            Cook = m_cookService,

            // Reads and writes on the build lane.
            Tasks = m_context.Tasks,
            Lane = m_context.BuildLane,
        });
        m_creation = new EditorAssetCreation(CreationServices());
        m_session = new EditorSession(SessionServices());
        m_managerMode = new ProjectManagerMode(ManagerModeServices());
    }

    public EditorContext Context => m_context;

    /// Null with no project open.
    public EditorProject? Project => m_session.Project;

    /// The executable registers every engine builder here, the cook CLI's set; the cook service
    /// routes through it.
    public BuilderRegistry Builders => m_builders;

    /// The engine data root this editor runs from (its config's, resolved at launch).
    public string DataRoot => m_config.DataRoot;

    public EditorCookService CookService => m_cookService;

    /// The resources over the open project's cooked database; null with no project.
    public ResourceManager? Resources => m_session.Resources;

    /// Valid after OnStartup; the Game page drives its play bracket through it.
    public DefaultApplication? EmbeddedApplication => m_embeddedApp;

    public EditorWindow Window => m_window;

    public EditorDock Dock => m_dock;

    public EditorPages Pages => m_pages;

    public EditorAssetCreation AssetCreation => m_creation;

    public EditorSession Session => m_session;

    /// The project manager's part.
    public ProjectManagerMode ManagerMode => m_managerMode;

    /// Null until StartParts.
    public EditorExport? Export => m_export;

    /// Null until StartParts.
    public EditorMcpService? McpService => m_mcp;

    /// The source every page factory asks for PageServices; the registrations borrow it, and it
    /// lives as long as the editor.
    public AssetPageServicesSource PageServicesSource => m_pageServices;

    /// The main window presents as every editor window does
    /// (EditorWindow.EditorRenderWindowDesc).
    public RenderWindowDesc MainRenderWindow => EditorWindow.EditorRenderWindowDesc();

    /// The renderer interface the application drives its per-frame scene bracket through; null
    /// means no scene rendering. Borrowed.
    public void SetSceneRenderer(ISceneRenderer? renderer) => m_sceneRenderer = renderer;

    /// A toast, as every notice and job result is said.
    public void ShowToast(NoticeKind kind, string message, string actionText = "",
        System.Action? action = null) =>
        m_window.ShowToast(kind, message, actionText, action);

    public void Configure(IApplicationHost host) => m_config.ConfigureEngine?.Invoke(host);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The editor is not trimmed: its parts read types by reflection.")]
    public void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        m_host = host;
        if (host.MainRenderWindow == null)
        {
            return;
        }

        m_started = true;

        // The editor's own profiler, which a Play-in-editor game shares (one process): what
        // profiler_capture records.
        if (!GlobalProfiler.Has)
        {
            GlobalProfiler.Init(new Profiler());
        }

        // A font cook's distance-field bakes hit the per-user disk cache: the first bakes and
        // stores, every one after loads the atlas instead.
        m_fontAtlasCache = new FontAtlasDiskCache(CorePath.Join(
            SystemPaths.GetUserDataDirectory(), "font-atlas-cache"));
        FontAtlasBakerFactory.SetAtlasCache(m_fontAtlasCache);

        // The splash hears startup's steps until the editor is ready.
        m_starting = true;
        ReportStartup("Loading settings", 0.12f);
        LoadEditorSettings();

        // Domains reach their own sections through the context.
        m_context.UserEditorSettings = m_editorSettings;

        ReportStartup("Preparing the interface", 0.30f);
        EditorLook look = new EditorLook();
        look.ReadFrom(m_editorSettings.Find<EditorUiSettings>());
        m_dataMount = new LayeredFileSystem(new NativeFileSystem(m_config.DataRoot),
            "the data root");
        PluginData.LayOwn(m_dataMount, m_config.DataRoot);
        if (m_window.Open(host, m_dataMount, m_config.DataRoot, look, CorePath.Join(
            SystemPaths.GetUserDataDirectory(), EditorWindow.ThemeFolder)))
        {
            OpenDock();

            // Back from another window (where a pull or another tool changed the project's files):
            // Sources/ and Content/ are looked at now, not at the next tick of their clocks.
            m_focusListener = m_window.Host!.AddWindowEventListener((root, windowEvent) =>
            {
                if (windowEvent.Type == WindowEventType.FocusGained)
                {
                    m_cookService.PollSoon();
                }
            });
        }

        // The window's close button asks about unsaved pages first, as File > Exit does.
        host.Shell?.SetMainWindowCloseHandler(ConfirmExit);
        m_context.OnNotice = (kind, message) =>
        {
            ShowToast(kind, message);
            m_context.SetStatus(message);
        };
        m_context.OnStatus = message => m_window.SetStatus(message);

        ReportStartup("Starting the renderer", 0.45f);
        StartEmbeddedRuntime(host);
        m_session.SetEmbedded(m_embeddedHost!, m_embeddedApp!);

        ReportStartup("Loading the editors", 0.62f);
        StartParts();

        // The per-subsystem editor plugins register here with the EMBEDDED host (every page's
        // scenes live there); once per run, since what they register outlives a project.
        m_config.RegisterEditors?.Invoke(this, m_embeddedHost!);

        // The user's shortcut overrides, once every domain has declared its actions (an override
        // names an id; a domain not loaded keeps its entry for a later run).
        EditorShortcutSettings? shortcuts = m_editorSettings.Find<EditorShortcutSettings>();
        if (shortcuts != null)
        {
            _ = shortcuts.ApplyTo(m_context.Actions);
        }

        BuildMenus();

        if (m_config.StartInProjectManager)
        {
            ReportStartup("Opening the project manager", 0.80f);
            m_managerMode.Enter();
        }
        else
        {
            string name = new string(CorePath.Filename(m_config.ProjectDirectory));
            ReportStartup(string.Create(CultureInfo.InvariantCulture, $"Opening {name}"), 0.64f);
            EditorSessionOpenOptions options = new EditorSessionOpenOptions
            {
                // The scan's count is not known ahead, so the bar closes on 0.70 without reaching
                // it; every hundredth asset is enough to keep the splash moving.
                OnScanned = count =>
                {
                    if ((count % 100) != 0)
                    {
                        return;
                    }

                    float done = (float)count / (count + 2000);
                    ReportStartup(string.Create(CultureInfo.InvariantCulture,
                        $"Opening {name}: reading assets ({count} so far)"), 0.64f + (0.06f * done));
                },

                // A command line's bare folder becomes a project.
                Scaffold = true,
                ScaffoldName = m_config.ProjectName,
                Seed = m_config.SeedOnScaffold,
            };
            _ = m_session.Open(m_config.ProjectDirectory, options);
        }

        // Ready: the splash goes and the main window (created hidden) comes up.
        ReportStartup("Ready", 1.0f);
        m_starting = false;
        m_config.StartupFinished?.Invoke();
    }

    /// The parts that need no window, in order: export, the MCP host, then the editor-wide actions
    /// (before the domains register theirs: the menu bar follows registration order). OnStartup
    /// calls it once the window and the embedded runtime are up; a headless run (the tests) calls
    /// it alone. Once: a second call does nothing.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void StartParts()
    {
        if (m_export != null)
        {
            return;
        }

        EditorExportServices exportServices = new EditorExportServices
        {
            Context = m_context,
            Cook = m_cookService,
            Tasks = m_context.Tasks,
            Lane = m_context.BuildLane,
            Builders = m_builders,
            UserSettings = m_editorSettings,
            DataRoot = m_config.DataRoot,
            AskName = AskName,
        };

        // It stays, its button showing the build in the system's file manager.
        exportServices.OnExported = folder => ShowToast(NoticeKind.Success,
            string.Create(CultureInfo.InvariantCulture, $"Exported to {folder}"), "Open Folder",
            () => ShellDialogs()?.OpenPath(folder));
        m_export = new EditorExport(exportServices);

        EditorMcpServiceServices mcpServices = new EditorMcpServiceServices
        {
            Context = m_context,
            Cook = m_cookService,
            Builders = m_builders,
            UserSettings = m_editorSettings,
            Log = m_config.LogBuffer,
            PluginTools = m_mcpPluginTools,
            DataRoot = m_config.DataRoot,
            ForceEnabled = m_config.McpEnabled,
            Port = m_config.McpPort,
        };
        foreach (string folder in m_config.McpAllowedFolders)
        {
            mcpServices.AllowedFolders.Add(folder);
        }

        // A project listing folders outside it for its tools: the user says once, per project and
        // folder, whether an agent may reach them; until then it may not.
        mcpServices.AskProjectFolders = (project, folders) =>
        {
            List<string> listed = [.. folders];
            Later(() => AskMcpFolders(project, listed));
        };
        mcpServices.TemplatesRoot = () => m_export!.TemplatesRoot();
        mcpServices.OnCreated = (creator, instance) => m_creation.AfterCreate(creator, instance);

        // What follows an import, as the Import dialog's: the editor told (a model's prefab made).
        mcpServices.OnImported = (primary, options) =>
            m_context.NotifyImported(primary, options);

        // The pages, over the paths the tabs take (a close at the next frame).
        mcpServices.OpenPage = id => m_pages.Open(id);
        mcpServices.ClosePage = page => m_pages.Close(page);
        mcpServices.OpenCode = (file, line, column) => m_codeOpener.Open(file, line, column);
        mcpServices.ReloadCode = (out string why) => m_session.RequestCodeReload(asked: true, out why);
        mcpServices.ReloadAnswered = (int request, out bool loaded, out string message) =>
            m_session.CodeReloadAnswered(request, out loaded, out message);

        // An agent's delete is the browser's own: its pages closed, the default scene let go.
        mcpServices.DeleteAsset = id => m_assetOps.DeleteOne(id);

        // The windows' screenshots, over the same capture as View > Screenshot.
        mcpServices.Windows = CapturableWindows;
        mcpServices.RequestShots = requests => m_windowCapture.Request(requests);
        mcpServices.Shots = outShots => m_windowCapture.Shots(outShots);

        // The main window's GUI, which the input tools drive.
        mcpServices.GuiRoot = () => m_window.Root;

        // What a file dropped on it does, which editor_drop does too.
        mcpServices.DropFiles = DropForTools;

        // host_info's screen: the manager over the window, or the editor's frame.
        mcpServices.Screen = outScreen =>
            outScreen.Append(m_window.ShowsScreen ? "projectManager" : "editor");

        // The dock's layout tools, over its controller, and the action bridge, its unattended calls
        // refusing the window root's modal windows (both outlive the host, which stops first; a
        // headless run has no root, so nothing to refuse).
        mcpServices.AddTools = server =>
        {
            EditorLayoutTools.Register(server, m_dock.Controller);
            EditorActionTools.Register(server, new ActionToolSeams
            {
                Context = m_context,
                Dialogs = m_window.Root?.EventDispatcher,
            });
        };
        m_mcp = new EditorMcpService(mcpServices);

        RegisterActions();
    }

    /// The parts stopped in the order shutdown needs: the project closed (its hook stops the MCP
    /// host first, then the cook, the thumbnails and the resources go), the MCP host released, the
    /// cook joined, and the jobs joined before the export whose data a running one reads.
    /// OnShutdown calls it; a headless run (the tests) calls it alone. Again: nothing left to do.
    public void StopParts()
    {
        m_session.Close();
        m_mcp?.Stop();
        m_mcp = null;

        // Joins a cook in flight.
        m_cookService.Shutdown();

        // The editor's long work: what waits is dropped, what runs is told and waited for (an
        // export reading EditorExport's copies), no cancelled completion run.
        m_context.Tasks.CancelAll();
        m_context.Tasks.Finish();
    }

    /// Shows a picker's request in the middle of the main window; the picker is made the first
    /// time.
    public void ShowPicker(PickerRequest request)
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        _ = PickerMade().Open(root, request);
    }

    /// Opens Create Asset over the window, titled `title` ("New Clip"), the group `group` (null:
    /// the project's top) and the name `suggested` to start; `create` is told the group and the
    /// name chosen (the caller makes the asset).
    public void ShowCreateAsset(string title, string suggested, Group? group,
        System.Action<Group, string> create)
    {
        SceneRoot? root = m_window.Root;
        EditorProject? project = m_context.Project;
        if ((root == null) || (project == null))
        {
            return;
        }

        ContentDatabase sources = project.SourceDb;

        // The one before is closed: Create Asset is modal, so a page asks again only once it is.
        m_createAsset?.CloseIfOpen();
        m_createAsset = AssetCreate.Open(root, m_window.LoadMarkup(AssetCreate.MarkupPath),
            sources, group ?? sources.RootGroup, title, suggested, create);
    }

    /// Asks for a name (the name prompt) for `request` over the window.
    public void AskName(NameRequest request)
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        // The one before is closed: the prompt is modal, so it is asked again only once it is.
        m_namePrompt?.CloseIfOpen();
        m_namePrompt = NamePrompt.Open(root, m_window.LoadMarkup(NamePrompt.MarkupPath), request);
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void ShowAssetPicker(AssetPickRequest request)
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        m_assetPicker ??= new AssetPickerWindow(new AssetPickerServices
        {
            Context = m_context,
            Icons = TypeIcons(),
            Picture = id => m_thumbnailService.Get(id),
        }, m_window.LoadMarkup(AssetPickerWindow.MarkupPath));
        _ = m_assetPicker.Open(root, request);
    }

    /// Imports files into a group: at once when nothing needs review, else through the import
    /// window over the main window (made the first time), which says so when one is open already.
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    public void ImportFiles(IReadOnlyList<string> paths, Group group) =>
        ImportWindow.Run(m_assetImport, m_context, paths, group, m_window.Root,
            ImportWindowMade);

    /// Files dropped on the main window (from the operating system, or editor_drop): imported into
    /// the group the Assets panel shows (else the top). On the project manager, a folder opens its
    /// project (or the status says it holds none). False with `outError` when no project is open
    /// and the manager is not shown.
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    public bool DropFiles(IReadOnlyList<string> paths, out string outError)
    {
        outError = string.Empty;
        EditorProject? project = m_session.Project;
        if ((project == null) && (m_managerMode.View != null) && m_window.ShowsScreen)
        {
            // A folder dropped on the manager opens its project.
            return m_managerMode.View.OpenDropped(paths);
        }

        if (project == null)
        {
            outError = "no project is open";
            return false;
        }

        ImportFiles(paths, ImportWindow.DropGroup(m_assets, project.SourceDb));
        return true;
    }

    /// What an asset slot or a page's picker asks of the editor (the scene page's prefab spawn, the
    /// inspector's references): the accepted types, the project's names, the picker (made the first
    /// time). The application's.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public ResourceRefServices RefServices()
    {
        if (m_refs == null)
        {
            EditorWindow window = m_window;
            m_typeIcons = new EditorIcons(
                path => (window.Resources != null) && window.Resources.Exists(path));
            m_refs = ResourceRefServices.From(m_context, m_typeIcons, ShowAssetPicker);
        }

        return m_refs;
    }

    /// A type's icon, asked of the type (made the first time, with the slots' table). The
    /// application's.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public EditorIcons TypeIcons()
    {
        _ = RefServices();
        return m_typeIcons!;
    }

    /// What an asset page asks of the editor when it is made: its markup, the asset slots' table,
    /// the type icons, the host and the window's GUI a preview renders in.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public AssetPageServices PageServices()
    {
        EditorWindow window = m_window;
        return new AssetPageServices
        {
            LoadMarkup = path => window.LoadMarkup(path),
            Refs = RefServices(),
            Icons = TypeIcons(),

            // The runtime's, with its scenes and renderer (the scene page's too).
            Host = m_embeddedHost,
            Gui = m_window.Host,
            Languages = m_codeLanguages,
            Pick = ShowPicker,
        };
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The editor is not trimmed: its parts read types by reflection.")]
    public void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);
        float dt = deltaTime;

        // Each step is scoped, so a frame capture accounts for the whole update.
        using (GlobalProfiler.ProfileScope("Editor.Pumps"))
        {
            // A waiting agent call is answered here: tools touch main-thread state.
            m_mcp?.Pump();

            // --release-files <folder>: before the client asks again.
            m_releaseFiles?.Pump();

            // The Samples tab's fetches and downloads, which go on while a project is open.
            m_managerMode.Tick();
        }

        // The embedded runtime's frame first (per-scene fixed steps in BeginFrame, physics
        // interpolation in Update), so pages read fresh state; EndFrame closes in OnRenderWindow
        // after the scene bracket. The embedded app's own OnUpdate ticks every application run's
        // script once a frame, however many Game tabs.
        if (m_embeddedApp != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.Runtime"))
            {
                float scaled = dt * m_runtimeContext.TimeScale;
                m_runtimeContext.BeginFrame(dt);
                m_runtimeContext.Update(scaled);
                m_runtimeContext.PostUpdate(scaled);
                m_embeddedApp.OnUpdate(m_embeddedHost!, dt);
            }
        }

        using (GlobalProfiler.ProfileScope("Editor.Captures"))
        {
            UpdateCaptures(host, dt);

            // Take and stage the next queued GPU thumbnail.
            m_session.Stage?.Update();
        }

        // The cook's and the jobs' progress to the status line; an export waiting on its cook
        // starts.
        using (GlobalProfiler.ProfileScope("Editor.Cook"))
        {
            m_cookService.Update(line => m_context.SetStatus(line));
            m_export?.Pump();

            // The project's code: its watch swept off the frame, a settled change reloaded.
            m_session.PollCode();
        }

        // The editor's long work: the import previews' reads, done off this thread; their
        // completions run here, their lines go to the status bar.
        using (GlobalProfiler.ProfileScope("Editor.Tasks"))
        {
            m_context.Tasks.Pump((task, line) => m_context.SetStatus(line));
            UpdateStatusBar();
        }

        ResourceManager? resources = m_session.Resources;
        if (resources != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.Resources"))
            {
                // Async loads finish.
                resources.Pump();

                // Products a hot reload replaced go.
                resources.CollectGarbage();
            }
        }

        using (GlobalProfiler.ProfileScope("Editor.Log"))
        {
            DrainLog();
        }

        if (m_profiler != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.Profiler"))
            {
                // The frames recorded since, while recording.
                m_profiler.Update();
            }
        }

        if (m_mcpPanel != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.McpPanel"))
            {
                // The host's state and the calls agents made since.
                m_mcpPanel.Update();
            }
        }

        if (m_assets != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.Assets"))
            {
                // An agent's write, a cook's badges: shown this frame.
                m_assets.Refresh();
            }
        }

        if (host.Shell != null)
        {
            ImportDroppedFiles(host.Shell);
        }

        using (GlobalProfiler.ProfileScope("Editor.Window"))
        {
            m_window.Update(dt);
        }

        using (GlobalProfiler.ProfileScope("Editor.Pages"))
        {
            // After the GUI laid out: viewport rects are current.
            m_pages.Update(host, dt);
        }

        if (m_importWindow != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.ImportWindow"))
            {
                // The same for the import window's preview (a model's view).
                m_importWindow.OnUpdate(host, dt);
            }
        }

        if (m_home != null)
        {
            using (GlobalProfiler.ProfileScope("Editor.Home"))
            {
                m_home.Refresh();
            }
        }

        // What the pages and panels showed, hid or changed above is laid out before the draw: a
        // badge shown as a run starts is drawn in its place, not first in its bar's corner.
        m_window.LayOutChanges();
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        // Every page's viewport content renders in the MAIN window's frame, inside one
        // scene-renderer bracket, before the GUI draws: offscreen targets are window-agnostic, so
        // floats' windows sample what it made. Secondary-window frames are GUI only.
        if (frame.Valid && ReferenceEquals(frame.Window, host.MainRenderWindow))
        {
            // The bracket self-guards while the renderer is not ready.
            m_sceneRenderer?.BeginRendering(frame.Encoder!, frame.FrameIndex);
            using (GlobalProfiler.ProfileScope("Editor.PagesRender"))
            {
                m_pages.Render(host, ref frame);
            }

            if (m_importWindow != null)
            {
                using (GlobalProfiler.ProfileScope("Editor.ImportWindowRender"))
                {
                    // The import window's model preview.
                    m_importWindow.OnRenderWindow(host, ref frame);
                }
            }

            // A thumbnail in the same bracket.
            m_session.Stage?.Render(ref frame);
            if (m_sceneRenderer != null)
            {
                using (GlobalProfiler.ProfileScope("Editor.SceneEnd"))
                {
                    m_sceneRenderer.EndRendering();
                }
            }

            using (GlobalProfiler.ProfileScope("Editor.AfterScene"))
            {
                // Overlays on the composed targets (the Game tab's UI).
                m_pages.AfterSceneRender(host, ref frame);
                if (m_embeddedApp != null)
                {
                    m_runtimeContext.EndFrame();
                }
            }
        }

        using (GlobalProfiler.ProfileScope("Editor.WindowRender"))
        {
            m_window.Render(ref frame);
        }

        // A window screenshot: this window's finished backbuffer, the GUI included, when one of it
        // is armed. The copy sits in this frame's command stream; OnUpdate writes it next frame.
        RHI.IDevice? device = host.Graphics?.Raw;
        if (frame.Valid && (frame.Window != null) && (frame.Encoder != null) && (device != null))
        {
            m_windowCapture.Record(device, frame.Encoder, frame.Window.Window.Id,
                frame.Backbuffer, frame.Window.Swap!.Format, frame.Width, frame.Height);
        }
    }

    public void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host.Graphics?.Raw != null)
        {
            // The readback buffers, while the device lives.
            m_windowCapture.Release(host.Graphics.Raw);
        }

        // The shell outlives the application: its close handler reaches this no more.
        if (m_started && (host.Shell != null))
        {
            host.Shell.SetMainWindowCloseHandler(null);
        }

        StopParts();
        if (m_embeddedApp != null)
        {
            m_embeddedApp.OnShutdown(m_embeddedHost!);
            m_runtimeContext.Shutdown();
        }

        // Closed (the look back, unsaved), while the window is there.
        m_preferences?.Detach();
        m_preferences = null;

        // Closed (the manifest unchanged), while the window is there.
        m_projectSettings?.Detach();
        m_projectSettings = null;

        // Export Templates first: closing it tells the Export dialog under it.
        m_templates?.Detach();
        m_templates = null;
        m_exportDialog?.Detach();
        m_exportDialog = null;

        // Closed (its session let go), while the window and the picker are there.
        m_importWindow?.Detach();
        m_importWindow = null;
        m_createAsset?.CloseIfOpen();
        m_createAsset = null;
        m_picker?.Detach();
        m_picker = null;
        m_assetPicker?.Detach();
        m_assetPicker = null;

        // Its dialogs closed, while the window is there.
        m_managerMode.Detach();
        m_managerMode.View?.Detach();

        // After the manager, which cancels its requests as it goes.
        m_http = null;
        m_releaseFiles?.Dispose();
        m_releaseFiles = null;
        m_tls = null;
        m_palette?.Close();
        m_palette = null;

        // The bar left empty while the window's tree holds it.
        m_menus?.Dispose();
        m_menus = null;

        // Its keys and the root's handlers, while both are there.
        m_shortcuts?.Dispose();
        m_shortcuts = null;
        if ((m_focusListener != 0) && (m_window.Host != null))
        {
            m_window.Host.RemoveWindowEventListener(m_focusListener);
        }

        m_focusListener = 0;

        // Its floats' windows, then the GUI before the device goes.
        m_dock.Close();

        // Each panel's content let go, the dock having let go of it.
        m_console?.Detach();
        m_console = null;
        m_profiler?.Detach();
        m_profiler = null;
        m_mcpPanel?.Detach();
        m_mcpPanel = null;
        m_assets?.Detach();
        m_assets = null;
        m_window.Close();
        if (m_started)
        {
            // Ours goes with this application.
            FontAtlasBakerFactory.SetAtlasCache(null);

            // A font cook registered the distance-field baker (FontAssetBuilder); it goes with the
            // editor, the cooks having stopped.
            Fonts.DistanceField.Baker.DistanceFieldFonts.Shutdown();
        }
    }

    public void Dispose()
    {
        m_session.Dispose();
        m_releaseFiles?.Dispose();
    }

    /// A file of the editor's data root as text (a code language's), for CodeLanguages.
    private bool ReadDataText(string path, out string outText)
    {
        StringBuilder text = new StringBuilder();
        bool read = m_window.LoadText(path, text);
        outText = read ? text.ToString() : string.Empty;
        return read;
    }

    /// The drop the input tools ask for: InputToolSeams' shape over DropFiles.
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    private bool DropForTools(ReadOnlySpan<string> paths, StringBuilder error)
    {
        bool dropped = DropFiles([.. paths], out string why);
        _ = error.Append(why);
        return dropped;
    }

    /// Cooks `page`'s asset and what it needs (`force`: again, changed or not), saving the page's
    /// changes first.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void CookPage(EditorPage page, bool force)
    {
        if (page.IsDirty)
        {
            m_pages.Save(page);
        }

        m_cookService.RequestCookFor([page.InstanceId], force);
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private EditorAssetCreationServices CreationServices()
    {
        EditorAssetCreationServices services = new EditorAssetCreationServices
        {
            Context = m_context,
            Cook = m_cookService,
            Builders = m_builders,
        };

        // New code opens where the Code Editor preference says, like code opened from the browser.
        services.OnOpenPage = instance =>
        {
            if (!m_codeOpener.OpenAsset(instance))
            {
                _ = m_pages.Open(instance);
            }
        };

        // The assets view shows the new row once it is on the GUI.
        return services;
    }

    /// What the assets' verbs reach: a deleted asset's pages closed at once, a confirmed delete run
    /// at the GUI's next drain (after the event that answered it).
    private AssetOperationsServices AssetOpsServices() => new AssetOperationsServices
    {
        Context = m_context,
        Cook = m_cookService,
        ClosePages = id => m_pages.CloseAssetNow(id),
        Later = Later,
    };

    /// The open project lists folders outside it for its MCP tools that the user has not answered:
    /// asked once, per project and folder. Don't Allow is the default and is remembered too.
    private void AskMcpFolders(EditorProject project, List<string> folders)
    {
        SceneRoot? root = m_window.Root;
        if ((root == null) || !ReferenceEquals(Project, project) || (m_mcp == null))
        {
            return;
        }

        StringBuilder body = new StringBuilder(
            "This project lets the MCP tools, the agents you connect, read and write these folders outside it:\n");
        foreach (string folder in folders)
        {
            _ = body.Append(CultureInfo.InvariantCulture, $"\n    {folder}");
        }

        _ = body.Append(
            "\n\nAllow them? The answer is kept for this project on this computer.");
        MessageBox question = new MessageBox();
        question.Configure("Folders outside the project", body.ToString(),
            MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Don't Allow", "deny", DialogRole.Cancel);
        _ = question.AddButton("Allow", "allow", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            // Closed or switched while it was asked: it asks again next time.
            if (!ReferenceEquals(Project, project) || (m_mcp == null))
            {
                return;
            }

            _ = m_mcp.RecordProjectFolders(project, folders, question.ResultName == "allow");
        });
        question.OpenModal(root);
    }

    /// `work` at the main window's GUI's next drain; at once with no window.
    private void Later(System.Action work)
    {
        MutationQueue? queue = m_window.Root?.MutationQueue;
        if (queue == null)
        {
            work();
            return;
        }

        queue.Enqueue(work);
    }

    /// The pages in the dock; their dialogs over the main window.
    private EditorPagesServices PagesServices() => new EditorPagesServices
    {
        Context = m_context,
        Dock = m_dock,
        Cook = m_cookService,
        Project = () => m_session.Project,
        Resources = () => m_session.Resources,
        DialogRoot = () => m_window.Root,
        LoadMarkup = path => m_window.LoadMarkup(path),
    };

    /// A project's first open: its default scene, by guid (else by path, for a manifest without
    /// one).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void OpenDefaultScene(EditorProject project)
    {
        Instance? instance = null;
        if (project.Settings.DefaultSceneId != Guid.Empty)
        {
            instance = project.SourceDb.GetInstance(project.Settings.DefaultSceneId);
        }

        if ((instance == null) && (project.Settings.DefaultScene.Length > 0))
        {
            instance = project.SourceDb.GetInstanceByPath(project.Settings.DefaultScene);
        }

        if (instance != null)
        {
            _ = m_pages.Open(instance);
        }
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private EditorSessionServices SessionServices()
    {
        EditorSessionServices services = new EditorSessionServices
        {
            Context = m_context,
            Cook = m_cookService,
            Builders = m_builders,
            Thumbnails = m_thumbnailService,
            UserSettings = m_editorSettings,
            Projects = m_projectManager,
            PluginTools = m_mcpPluginTools,
            PageServices = m_pageServices,
            SeedNewProject = (context, project) =>
                m_config.SeedNewProject?.Invoke(context, project),
        };
        services.OnOpened = project =>
        {
            // The Code folder's declarations follow the engine (and the plugins loaded).
            KeepCodeTooling(true);

            // Log lines name the project's files and assets: they become links.
            string directory = CorePath.IsAbsolute(project.Directory)
                ? project.Directory
                : CorePath.Join(FileSystem.CurrentDirectory, project.Directory);
            m_logRecognizers.Add(m_context.LogRecognizers.Add(
                LogReferenceRecognizers.SourcePath(directory)));
            m_logRecognizers.Add(m_context.LogRecognizers.Add(
                LogReferenceRecognizers.AssetId(id => (m_context.Project != null)
                    && (m_context.Project.SourceDb.GetInstance(id) != null))));

            // The project's layout, else the default (the one before was another project's).
            SettingsStore? store = m_session.Store;
            m_dock.TakeLayout(store);

            // The pages from the last session (a restored layout kept their places), else the
            // project's default scene.
            void Progress(string name, float done) => ReportStartup(
                string.Create(CultureInfo.InvariantCulture, $"Opening {name}"),
                0.72f + (0.26f * done));
            if ((store == null) || !m_pages.Restore(store, Progress))
            {
                OpenDefaultScene(project);
            }

            // What the layout names and nothing reopened (a Game tab, a page whose asset is gone)
            // goes, rather than staying a placeholder.
            ProjectEditorSettings.ForgetUnprovidedPanels(m_dock.Controller);

            // The Project panel shows the project's page; its links open assets as the pages do.
            if (m_window.IsOpen)
            {
                m_home = new ProjectHomeView(m_context, m_cookService,
                    m_window.LoadMarkup(ProjectHomeView.MarkupPath));
                m_home.SetOnOpenAsset(id => m_pages.Open(id));
                m_home.SetOnNewScene(() =>
                {
                    foreach (AssetCreator creator in m_context.Creators)
                    {
                        // The scene's creator, as File > New Scene.
                        if (creator.SetsDefaultScene)
                        {
                            m_creation.CreateAndOpen(creator);
                            return;
                        }
                    }
                });
                m_home.SetOnShowFolder(folder => ShellDialogs()?.OpenPath(folder));
                m_home.SetOnProjectSettings(OpenProjectSettings);
                m_dock.SetProjectContent(m_home.Content);
            }

            m_export?.SetProject(project);
            m_creation.SetProject(project);

            // The agent surface over this project, if enabled.
            _ = m_mcp?.Start(project);
        };
        services.OnPluginsChanged = () =>
        {
            // The menus again from the registries, and the old ones' widgets let go of at once:
            // their items hold the actions and creators they showed.
            m_menus?.Rebuild();
            m_window.Host?.ForgetGone();
        };
        services.OnClosing = () =>
        {
            foreach (ulong recognizer in m_logRecognizers)
            {
                m_context.LogRecognizers.Remove(recognizer);
            }

            m_logRecognizers.Clear();

            // The welcome again.
            m_dock.SetProjectContent(null);
            m_home = null;

            // Their resources while the project's services live.
            m_pages.CloseAll();

            // No agent call may run against services that are going away.
            m_mcp?.Stop();
            m_export?.SetProject(null);
            m_creation.SetProject(null);
        };
        services.CaptureState = store =>
        {
            m_dock.CaptureLayout(store);
            m_pages.Capture(store);
        };
        services.OnCookFinished = () =>
        {
            // Failures stay until dismissed (the Console has the log); a cook of nothing says
            // nothing, since the watcher fires those constantly.
            int failed = m_cookService.LastCookSummary.Failed;
            int cooked = m_cookService.LastCookSummary.Cooked;

            // Skipped assets are no fault: their plugin is not loaded, which the Console names.
            int skipped = m_cookService.LastCookSummary.Skipped;
            if (failed > 0)
            {
                ShowToast(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                    $"Cook: {failed} failed, {cooked} cooked (see Console)."));
            }
            else if (skipped > 0)
            {
                ShowToast(NoticeKind.Info, string.Create(CultureInfo.InvariantCulture,
                    $"Cook: {cooked} cooked, {skipped} skipped: their plugin is not loaded (see Console)."));
            }
            else if (cooked > 0)
            {
                ShowToast(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                    $"Cook finished: {cooked} asset(s)."));
            }
        };

        // The Project page shows the settings: filled again at the next frame.
        services.OnSettingsChanged = () => m_home?.MarkChanged();
        return services;
    }

    /// The project manager over the main window: its dialogs the shell's, the user's settings saved
    /// as its list changes.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private ProjectManagerModeServices ManagerModeServices()
    {
        ProjectManagerModeServices services = new ProjectManagerModeServices
        {
            Projects = m_projectManager,
            Session = m_session,
            Pages = m_pages,
            Root = () => m_window.Root,
            Dialogs = ShellDialogs,
            ShowScreen = screen => m_window.ShowScreen(screen),
            LoadMarkup = path => m_window.LoadMarkup(path),
            StoreChanged = () => EditorSettingsStore.SaveToUserData(m_editorSettings),
        };

        // The Samples tab downloads over https, with the system's roots.
        services.Http = () =>
        {
            if (m_http == null)
            {
                m_tls = new MbedTlsBackend();
                m_http = HttpClients.Create(m_tls);
            }

            return m_http;
        };

        // The editor's MCP host serves the manager too (its project tools refusing), when enabled.
        services.Shown = () =>
        {
            if ((m_mcp != null) && (m_session.Project == null))
            {
                _ = m_mcp.EnsureRunning();
            }
        };
        if (m_config.ReleaseFiles.Length > 0)
        {
            services.ReleaseFile = ReleaseFileUrl;
            services.OpenOnSamples = true;
        }

        return services;
    }

    /// Where the Samples tab reads `file` of the release: what --release-files names, a base URL or
    /// a folder served on loopback (started on first use); the release's own URL when that folder
    /// cannot be served.
    private string ReleaseFileUrl(string file)
    {
        string from = m_config.ReleaseFiles;
        if (from.StartsWith("http://", StringComparison.Ordinal)
            || from.StartsWith("https://", StringComparison.Ordinal))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{from.TrimEnd('/')}/{file}");
        }

        if (m_releaseFiles == null)
        {
            HttpServer server = new HttpServer();
            server.SetHandler(request => ReleaseFolder.Serve(from, request));
            if (!server.Start(new HttpServerConfig()))
            {
                server.Dispose();
                GlobalLogger.Log(LogLevel.Error,
                    $"Editor: --release-files: the folder {from} could not be served");
                return EngineVersion.ReleaseDownloadUrl(file);
            }

            m_releaseFiles = server;
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: --release-files: serving {from} on 127.0.0.1:{server.BoundPort}");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"http://127.0.0.1:{m_releaseFiles.BoundPort}/{file}");
    }

    /// Tells the splash what startup is doing (EditorAppConfig.StartupProgress), while it is
    /// starting; a project opened later reports nothing.
    private void ReportStartup(string status, float progress)
    {
        if (m_starting)
        {
            m_config.StartupProgress?.Invoke(status, progress);
        }
    }

    /// Loads the per-user editor settings from &lt;user-data&gt;/editor.settings.xml, registering
    /// the section types first (the per-project store's among them). Absent on a first run, the
    /// store stays empty and the sections read as defaults; a file that does not read is set aside
    /// and logged by the load.
    private void LoadEditorSettings()
    {
        EditorSerializables.RegisterAll();
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();
        _ = EditorSettingsStore.LoadFromUserData(m_editorSettings);

        // The Android SDK and JDK an export runs, as Preferences names them.
        m_inheritedTools.ReadCurrent();
        EditorExportSettings? exportSettings = m_editorSettings.Find<EditorExportSettings>();
        if (exportSettings != null)
        {
            m_inheritedTools.Apply(exportSettings);
        }
    }

    /// The editor owns a second, persistent runtime context populated by the SAME
    /// DefaultApplication the player runs: gameplay subsystems live there, and every scene (editing
    /// pages, Simulate, previews, the Game tab) is hosted there. It starts with no resource
    /// manager: projects open and close at runtime, so each project's manager attaches and detaches
    /// (EditorSession).
    private void StartEmbeddedRuntime(IApplicationHost host)
    {
        m_embeddedHost = new EmbeddedApplicationHost(host, m_runtimeContext);
        m_embeddedHost.SetExitHandler(code =>
        {
            // A Game tab routes its own instance's exit to its own run; what reaches here is an
            // instance no tab is playing, which has no run to stop.
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: embedded app requested exit({code}) with no Game tab playing it");
        });
        m_embeddedApp = new DefaultApplication();

        // The editor's root, not a re-walk.
        m_embeddedApp.SetDataRoot(m_config.DataRoot);

        // The editor's data mount, shared.
        m_embeddedApp.SetDataLayers(m_dataMount);
        m_embeddedApp.Configure(m_embeddedHost);

        // Un-bound input never reaches scene-tier game UI here: editing and Simulate HUDs render as
        // they will but do not take input; the Game tab is the interactive surface.
        if (m_embeddedApp.Input != null)
        {
            m_embeddedApp.Input.UnboundScenePolicy =
                Engine.Input.UnboundInputScenePolicy.ScreenTierOnly;
        }

        // Each Game tab runs its own game inside this one application, with screens of its own
        // (menus, HUD, pause), so tabs never draw or drive each other's screens.
        if (m_embeddedApp.Gui != null)
        {
            m_embeddedApp.Gui.RunScreens = true;
        }

        m_runtimeContext.Startup();
        m_embeddedApp.OnStartup(m_embeddedHost);
    }

    /// The dock in the frame: the shared panels, their contents the window's markup, Assets the
    /// project's content, the Console the log.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void OpenDock()
    {
        Node? into = m_window.FindById("frame-dock");
        if (into == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: the frame has no frame-dock: the editor runs without its dock");
            return;
        }

        EditorDockContents contents = new EditorDockContents
        {
            Welcome = () => m_window.LoadMarkup("Editor/Welcome.xml"),
        };
        AssetsViewServices assets = new AssetsViewServices
        {
            Context = m_context,
            Cook = m_cookService,

            // The type icons.
            Icons = TypeIcons(),
            Operations = m_assetOps,
        };
        assets.Open = instance => m_pages.OpenForUser(instance.Id);
        assets.OpenBuiltIn = instance => m_codeOpener.OpenAsset(instance, true);
        assets.Picture = id => m_thumbnailService.Get(id);
        assets.Create = (creator, group, name) => m_creation.CreateAndOpen(creator, group, name);
        assets.AskName = AskName;
        assets.Import = PickFilesToImport;
        m_assets = new AssetsView(assets, m_window.LoadMarkup(AssetsView.MarkupPath));

        // A slot's reveal (and any other) shows the asset where it lives, the panel to the front.
        m_context.RevealAsset = id =>
        {
            if ((m_assets != null) && m_assets.Reveal(id))
            {
                m_dock.BringToFront(EditorDock.PanelAssets);
            }
        };
        m_context.OpenAsset ??= id => m_pages.OpenForUser(id);
        contents.Assets = () => m_assets?.Content;
        m_console = new LogView(m_window.LoadMarkup(LogView.MarkupPath));
        m_console.SetFollow(reference => m_context.CanFollow(reference),
            (reference, open) => m_context.FollowLogReference(reference, open));
        m_console.SetOnCopied(lines => m_context.Notify(NoticeKind.Success, (lines == 1)
            ? "Copied 1 log line"
            : string.Create(CultureInfo.InvariantCulture, $"Copied {lines} log lines")));
        contents.Console = () => m_console?.Content;
        ProfilerPanelSeams profilerSeams = new ProfilerPanelSeams
        {
            // Installed at start-up.
            Store = GlobalProfiler.Current,
            Recorder = CaptureRecorder.Process,
            Folder = CorePath.Join(SystemPaths.GetUserDataDirectory(), "profiles"),
            Pick = ShowPicker,
        };

        // A save's toast stays with Open Folder, as an export's does.
        profilerSeams.Notify = (kind, message, folder) =>
        {
            if (folder.Length == 0)
            {
                ShowToast(kind, message);
                return;
            }

            ShowToast(kind, message, "Open Folder", () => ShellDialogs()?.OpenPath(folder));
        };
        m_profiler = new ProfilerPanel(profilerSeams,
            m_window.LoadMarkup(ProfilerPanel.MarkupPath));
        contents.Profiler = () => m_profiler?.Content;
        McpPanelSeams mcpSeams = new McpPanelSeams
        {
            Activity = () => m_mcp?.Activity,
            Listening = () => (m_mcp != null) && m_mcp.IsRunning,
            Port = () => (m_mcp != null) ? m_mcp.Port : (ushort)0,
            ConfiguredPort = () => (m_mcp != null) ? m_mcp.ConfiguredPort : 0,
            Client = () =>
            {
                if ((m_mcp == null) || (m_mcp.ClientName.Length == 0))
                {
                    return string.Empty;
                }

                return (m_mcp.ClientVersion.Length == 0)
                    ? m_mcp.ClientName
                    : string.Create(CultureInfo.InvariantCulture,
                        $"{m_mcp.ClientName} {m_mcp.ClientVersion}");
            },
            Start = () => (m_mcp != null) && m_mcp.StartByUser(m_session.Project),
            Stop = () => m_mcp?.StopByUser(),
            ConnectCommand = () => m_mcp?.ConnectCommand() ?? string.Empty,
            StartsWithProject = () => m_editorSettings.Section<EditorMcpSettings>().Enabled,
            Preferences = OpenPreferences,
        };
        mcpSeams.SetStartsWithProject = on =>
        {
            m_editorSettings.Section<EditorMcpSettings>().Enabled = on;
            if (EditorSettingsStore.SaveToUserData(m_editorSettings).IsError)
            {
                m_context.Notify(NoticeKind.Warning, "The MCP preference could not be saved.");
            }
        };
        mcpSeams.Copy = (text, what) =>
            _ = m_context.CopyText(m_window.Root?.EventDispatcher?.Clipboard, text, what);
        m_mcpPanel = new McpPanel(mcpSeams, m_window.LoadMarkup(McpPanel.MarkupPath));
        contents.Mcp = () => m_mcpPanel?.Content;
        m_dock.Open(into, m_window.Host, contents);
        m_window.StatusBar?.SetOnAgentClicked(
            () => m_dock.BringToFront(EditorDock.PanelMcp));
    }

    /// The log's new lines into the Console, once a frame on the main thread.
    private void DrainLog()
    {
        if ((m_console == null) || (m_config.LogBuffer == null))
        {
            return;
        }

        List<EditorLogEntry> entries = [];
        m_logSequence = m_config.LogBuffer.CollectSince(m_logSequence, entries);
        List<LogReference> references = [];
        foreach (EditorLogEntry entry in entries)
        {
            references.Clear();
            m_context.LogRecognizers.Of(entry.Message, [.. entry.References], references);
            m_console.AddEntry(entry.Level, entry.Category, entry.Message, entry.Time,
                references);
        }
    }

    /// The frame's menu bar and keys from the action registry, File > New &lt;creator&gt; leading
    /// the File menu (a creator with a category in a submenu of that name). Nothing with no
    /// interface.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void BuildMenus()
    {
        if ((m_window.FindById("menubar") is not MenuBar bar) || (m_window.Root == null))
        {
            // No interface.
            return;
        }

        m_shortcuts = new ActionShortcuts(m_window.Host!.Context.Keymap, m_window.Root,
            m_context.Actions);
        m_menus = new ActionMenuBar(bar, m_context.Actions);

        // The application's menus in their places; a domain's menu (Scene) or an extension's takes
        // the "*" slot, so Help stays last however late they register.
        m_menus.SetMenuOrder(["File", "Edit", "Project", "Build", "Game", "View", "*", "Help"]);
        m_menus.AddLeadingItems("File", file => m_creation.AddNewItems(file));
    }

    /// The palette over the main window, its frame the editor's markup (read the first time).
    /// Nothing with no interface.
    private void OpenCommandPalette()
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        m_palette ??= new CommandPalette(m_context.Actions,
            m_window.LoadMarkup(CommandPalette.MarkupPath));
        _ = m_palette.Open(root);
    }

    /// Writes the Code folder's files an outside editor reads (CodeTooling.Keep), on the light
    /// lane; with `onlyWithCode`, only when the project has a Code folder already (a project with
    /// no code yet gets no Code folder for it).
    private void KeepCodeTooling(bool onlyWithCode)
    {
        EditorProject? project = m_session.Project;
        if (project == null)
        {
            return;
        }

        string code = project.CodeRoot();
        if (onlyWithCode && !FileSystem.DirectoryExists(code))
        {
            return;
        }

        EditorCodeEditorSettings? preference =
            m_editorSettings.Find<EditorCodeEditorSettings>();
        bool vscode = (preference != null) && (preference.Editor == "vscode");
        string ledger = CorePath.Join(project.CacheRoot(), CodeTooling.LedgerFile);
        _ = m_context.Tasks.Submit("Code folder tooling", task =>
        {
            List<CodeToolingFile> files = [];
            CodeTooling.Files(vscode, files);
            int written = CodeTooling.Keep(code, ledger, files);
            if (written > 0)
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Editor: wrote {written} tooling file(s) into {code}");
            }

            return Result.Ok;
        }, null, m_context.LightLane);
    }

    /// Preferences over the main window (made the first time), the look shown live in the window.
    /// Nothing with no interface.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void OpenPreferences()
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        if (m_preferences == null)
        {
            EditorPreferencesServices services = new EditorPreferencesServices
            {
                User = m_editorSettings,
                Actions = m_context.Actions,
                Warn = text => m_context.Notify(NoticeKind.Warning, text),
                Contributions = [.. m_context.EditorSettingsContributions],
                ExportChanged = () => m_inheritedTools.Apply(
                    m_editorSettings.Section<EditorExportSettings>()),
                CodeEditorChanged = () => KeepCodeTooling(true),
                ShowLook = look => m_window.SetLook(look),
            };
            services.McpChanged = () =>
            {
                // The host follows the saved section, over the open project or the manager:
                // started, moved to its new port, or stopped (Start stops a running one first);
                // the user's own Start or Stop no longer holds.
                m_mcp?.Restart(m_session.Project);
            };
            services.PickFolder = (from, chosen) =>
            {
                IDialogService? dialogs = ShellDialogs();
                if (dialogs == null)
                {
                    return;
                }

                dialogs.ShowOpenFolder(paths =>
                {
                    if (paths.Length > 0)
                    {
                        chosen(paths[0]);
                    }
                }, from, false, 0);
            };

            // Said on the status line, or as an error.
            services.Persist = () =>
            {
                if (EditorSettingsStore.SaveToUserData(m_editorSettings).IsOk)
                {
                    m_context.SetStatus("Preferences saved.");
                    return true;
                }

                m_context.Notify(NoticeKind.Error, "Preferences save FAILED (see console).");
                return false;
            };
            m_preferences = new EditorPreferencesDialog(services,
                m_window.LoadMarkup(EditorPreferencesDialog.MarkupPath));
        }

        _ = m_preferences.Open(root);
    }

    /// Project Settings over the main window (made the first time), the manifest as it is now.
    /// Nothing with no interface.
    [RequiresUnreferencedCode("The settings' fields are read by reflection.")]
    private void OpenProjectSettings()
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        m_projectSettings ??= new ProjectSettingsDialog(m_context, RefServices(),
            m_window.LoadMarkup(ProjectSettingsDialog.MarkupPath));
        _ = m_projectSettings.Open(root);
    }

    /// Play in editor's saves for the open project, in the file manager: made first, so it shows
    /// even before the first play wrote it.
    private void OpenPlaySaves()
    {
        EditorProject? project = m_context.Project;
        if (project == null)
        {
            return;
        }

        string folder = project.PlaySavesFolder();
        _ = FileSystem.CreateDirectory(folder);
        ShellDialogs()?.OpenPath(folder);
    }

    /// Clear Saves asks first, and waits for a Game tab's run, which writes the saves as it stops.
    private void AskClearPlaySaves()
    {
        SceneRoot? root = m_window.Root;
        EditorProject? project = m_context.Project;
        if ((root == null) || (project == null))
        {
            return;
        }

        if (GameRunPages.AnyHoldsPlaySaves(m_context))
        {
            m_context.Notify(NoticeKind.Warning,
                "Stop the Game tab first: its run writes the saves as it stops.");
            return;
        }

        string folder = project.PlaySavesFolder();
        MessageBox question = new MessageBox();
        question.Configure("Clear the saves?",
            "Play in editor's saves for this project are deleted: the global store (with the controls you rebound) and every slot, so the next play starts a new game. A player's saves are not touched.",
            MessageBox.Buttons.Ok);
        question.ClearButtons();
        _ = question.AddButton("Cancel", "cancel", DialogRole.Cancel);
        _ = question.AddButton("Clear", "clear", DialogRole.Primary);
        _ = question.AddEventListener(EventType.Changed, e =>
        {
            if (question.ResultName != "clear")
            {
                return;
            }

            if (FileSystem.DirectoryExists(folder)
                && !FileSystem.RemoveDirectoryRecursive(folder))
            {
                m_context.Notify(NoticeKind.Warning, "The saves could not be deleted.");
            }
        });
        question.OpenModal(root);
    }

    /// The shell's native dialogs; null with no shell.
    private IDialogService? ShellDialogs() => m_host?.Shell?.Dialogs;

    /// Export Templates over the main window (made the first time), the templates read again;
    /// `closed` hears when it closes. Nothing with no interface.
    private void OpenTemplates(System.Action? closed = null)
    {
        SceneRoot? root = m_window.Root;
        if ((root == null) || (m_export == null))
        {
            return;
        }

        if (m_templates == null)
        {
            TemplatesDialogSeams seams = new TemplatesDialogSeams
            {
                TemplatesRoot = () => m_export.TemplatesRoot(),
                Refresh = registry => m_export.BuildTemplateRegistry(registry),
                RevealFolder = folder => ShellDialogs()?.OpenPath(folder),
            };
            seams.PickFolder = chosen =>
            {
                IDialogService? dialogs = ShellDialogs();
                if (dialogs == null)
                {
                    m_context.Notify(NoticeKind.Error, "File dialogs are unavailable.");
                    chosen(string.Empty);
                    return;
                }

                dialogs.ShowOpenFolder(
                    paths => chosen((paths.Length > 0) ? paths[0] : string.Empty),
                    string.Empty, false, 0);
            };
            m_templates = new TemplatesDialog(m_context, seams,
                m_window.LoadMarkup(TemplatesDialog.MarkupPath));
        }

        _ = m_templates.Open(root, closed);
    }

    /// Project > Add Native Code: asks which parts of the game's package to scaffold (those it has
    /// show checked), then scaffolds them (GamePackage.Scaffold) and says what it did.
    private void AddNativeCode()
    {
        EditorProject? project = m_session.Project;
        SceneRoot? root = m_window.Root;
        if ((project == null) || (root == null))
        {
            return;
        }

        GamePackageInfo info = new GamePackageInfo();
        NativeCodeRequest request = new NativeCodeRequest();
        if (GamePackage.Find(project, info))
        {
            request.Existing.AddRange(info.Parts);
        }

        request.Path = info.Path;
        request.Accepted = parts =>
        {
            EditorProject? open = m_session.Project;
            if (open == null)
            {
                return;
            }

            Result scaffolded = GamePackage.Scaffold(open, parts);
            if (scaffolded.IsError)
            {
                m_context.Notify(
                    (scaffolded.Error == ErrorCode.AlreadyExists)
                        ? NoticeKind.Warning
                        : NoticeKind.Error,
                    (scaffolded.Error == ErrorCode.AlreadyExists)
                        ? "Those parts are there already, or Plugins/ holds another folder of that name: nothing was touched."
                        : "Add Native Code failed (see Console).");
                return;
            }

            m_context.NotifyProjectSettingsChanged();
            m_context.Notify(NoticeKind.Success,
                "Native code scaffolded in the game's plugin package: Project > Build Project builds it.");
        };

        // The one before is closed: the dialog is modal, so it is asked again only once it is.
        m_nativeCodeDialog?.CloseIfOpen();
        m_nativeCodeDialog = NativeCodeDialog.Open(root,
            m_window.LoadMarkup(NativeCodeDialog.MarkupPath), request);
    }

    /// Project > Build Project: the project's own editor and player (ProjectBuild.Build) on the
    /// build lane, the build's output to the Console.
    private void BuildProject()
    {
        EditorProject? project = m_session.Project;
        if (project == null)
        {
            return;
        }

        if (m_context.Tasks.IsLaneBusy(m_context.BuildLane))
        {
            m_context.Notify(NoticeKind.Info,
                "The build lane is busy: build the project once it is done.");
            return;
        }

        // The job's own copies: the session's settings and presets change on this thread meanwhile.
        ProjectSettings settings = new ProjectSettings();
        if (ProjectManifest.Copy(project.Settings, settings).IsError)
        {
            m_context.Notify(NoticeKind.Error,
                "Build Project: the project's settings did not copy.");
            return;
        }

        ExportPresetSet presets = new ExportPresetSet();
        VFS.NativeFileSystem projectFs = new VFS.NativeFileSystem(project.Directory);
        if (ExportPresetsFile.Load(projectFs, presets).IsError)
        {
            ExportPresetsFile.Defaults(presets);
        }

        string projectDir = project.Directory;
        string dataRoot = m_config.DataRoot;
        string error = string.Empty;
        m_context.SetStatus("Building the project...");

        // Said when it starts, not only when it ends: the first build compiles the engine beside
        // the project's packages, which takes minutes.
        m_context.Notify(NoticeKind.Info,
            "Building the project - this takes a few minutes (see Console).");
        _ = m_context.Tasks.Submit("Build Project", task =>
        {
            task.SetStep("build");
            Result built = ProjectBuild.Build(projectDir, settings, presets, dataRoot,
                out error);
            return built;
        }, result =>
        {
            // Main thread.
            if (result.IsError)
            {
                GlobalLogger.Log(LogLevel.Error, $"Build Project: {error}");
                m_context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                    $"Build Project failed: {error}"));
                return;
            }

            m_context.SetStatus("Build Project done: Project > Open With This Build runs it.");
        }, m_context.BuildLane);
    }

    /// Project > Open With This Build: starts the project's own editor (Build Project's, in Debug)
    /// on the project and this editor's data root, serving MCP as this one does, then this one
    /// exits the usual way, asking about unsaved pages.
    private void OpenWithThisBuild()
    {
        EditorProject? project = m_session.Project;
        if (project == null)
        {
            return;
        }

        string game = ProjectBuild.GameName(project.Settings.Name);
        string editor = ProjectBuild.ExecutablePath(project.Directory, game, true, "Debug");
        if (!FileSystem.FileExists(editor))
        {
            m_context.Notify(NoticeKind.Error,
                "Build Project first: the project's own editor is not built.");
            return;
        }

        List<string> args = [];
        m_config.RelaunchArgs(project.Directory, args);
        if (!Process.Start(editor, args))
        {
            m_context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                $"Could not start '{editor}'."));
            return;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Editor: the project opened in its own build ({editor}); this editor exits");
        _ = ConfirmExit();
    }

    /// Export over the main window, for the open project (made again for each project: it edits
    /// that project's presets). Nothing with no interface or no project.
    [RequiresUnreferencedCode("The preset's fields are read by reflection.")]
    private void OpenExport()
    {
        SceneRoot? root = m_window.Root;
        EditorProject? project = m_session.Project;
        if ((root == null) || (m_export == null) || (project == null))
        {
            return;
        }

        if ((m_exportDialog == null) || !ReferenceEquals(m_exportProject, project))
        {
            m_exportDialog?.Detach();
            m_exportProject = project;
            ExportDialogSeams seams = new ExportDialogSeams
            {
                Refresh = registry => m_export.BuildTemplateRegistry(registry),
                Save = () => m_export.SavePresets(),
                RunExport = (preset, all) => m_export.Run(preset, all),
                OpenTemplates = closed => OpenTemplates(closed),
                Pick = ShowPicker,
                Notify = message => m_context.Notify(NoticeKind.Warning, message),
                QualityLevels = outLevels => m_context.Project?.QualityLevels(outLevels),
                HostPlatform = BuildLayout.HostPlatformName,
            };
            seams.PickFiles = chosen =>
            {
                IDialogService? dialogs = ShellDialogs();
                if (dialogs == null)
                {
                    m_context.Notify(NoticeKind.Error, "File dialogs are unavailable.");
                    chosen([]);
                    return;
                }

                dialogs.ShowOpenFile(paths => chosen(paths), [], string.Empty, true, 0);
            };

            // Absolute, as the system's dialog answers.
            seams.ProjectRoot = CorePath.IsAbsolute(project.Directory)
                ? project.Directory
                : CorePath.Join(FileSystem.CurrentDirectory, project.Directory);

            // Absolute, as the export writes it: the project directory can be relative.
            string dist = CorePath.Join(project.Directory, ProjectLayout.DistDir);
            seams.OutputRoot = CorePath.IsAbsolute(dist)
                ? dist
                : CorePath.Join(FileSystem.CurrentDirectory, dist);
            m_exportDialog = new ExportDialog(m_export.Presets, seams,
                m_window.LoadMarkup(ExportDialog.MarkupPath));
        }

        _ = m_exportDialog.Open(root);
    }

    /// The one picker, made the first time.
    private Picker PickerMade()
    {
        m_picker ??= new Picker(m_window.LoadMarkup(Picker.MarkupPath));
        return m_picker;
    }

    /// The import window over the main window, made the first time.
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    private ImportWindow ImportWindowMade()
    {
        if (m_importWindow == null)
        {
            m_importWindow = new ImportWindow(m_assetImport, PickerMade(),
                m_window.LoadMarkup(ImportWindow.MarkupPath))
            {
                Icons = TypeIcons(),
                Previews = m_context.ImportPreviews,
                Tasks = m_context.Tasks,
                AskName = AskName,
                Operations = m_assetOps,
            };
        }

        return m_importWindow;
    }

    /// Build > Reimport...: the import window on the page's asset's file, into its group, with the
    /// settings it was imported with; said when it cannot be.
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    private void ReimportPage(EditorPage page)
    {
        AssetImport.Session? session = m_assetImport.BeginReimport(page.InstanceId,
            out string why);
        if (session == null)
        {
            m_context.Notify(NoticeKind.Warning, why);
            return;
        }

        ImportWindow.Review(m_context, session, m_window.Root, ImportWindowMade);
    }

    /// Import... in a group's menu: files picked with the OS's dialog, imported into the group,
    /// found again by its key when the dialog answers (it may have gone meanwhile).
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    private void PickFilesToImport(Group group)
    {
        IDialogService? dialogs = ShellDialogs();
        if (dialogs == null)
        {
            m_context.Notify(NoticeKind.Error, "File dialogs are unavailable.");
            return;
        }

        string key = GroupPicker.KeyOf(group);
        dialogs.ShowOpenFile(paths =>
        {
            if (paths.Length == 0)
            {
                // Cancelled.
                return;
            }

            EditorProject? project = m_session.Project;
            Group? into = (project != null)
                ? GroupPicker.Find(project.SourceDb, key)
                : null;
            if (into == null)
            {
                m_context.Notify(NoticeKind.Warning,
                    "The group the import goes in is gone: choose another.");
                return;
            }

            ImportFiles(paths, into);
        }, [], string.Empty, true, 0);
    }

    /// Files dropped on the editor's windows this frame, handed to DropFiles. With no project they
    /// are let go.
    [RequiresUnreferencedCode("The importers' settings are read by reflection.")]
    private void ImportDroppedFiles(IShell shell)
    {
        List<DroppedFile> dropped = [];
        shell.DrainDroppedFiles(dropped);
        if (dropped.Count == 0)
        {
            return;
        }

        List<string> paths = [];
        foreach (DroppedFile file in dropped)
        {
            paths.Add(file.Path);
        }

        // With no project and no manager, a drop does nothing.
        _ = DropFiles(paths, out _);
    }

    /// Exits once the unsaved pages are saved or let go; true when nothing needed asking (the
    /// shell's close handler: false keeps the window while the user is asked).
    private bool ConfirmExit() =>
        m_pages.ConfirmUnsavedThen("Save All and Exit", "Exit Without Saving",
            () => m_host?.RequestExit());

    /// The editor-wide actions this lifecycle can run. What a later layer brings (saving the layout,
    /// the dialogs, the profiler) is given no hook here, so its action stays out until it can run.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void RegisterActions()
    {
        EditorActionRegistry actions = m_context.Actions;
        FileActions file = new FileActions
        {
            Context = m_context,
            Save = page => m_pages.Save(page),
            SaveAs = page => m_pages.SaveAs(page),
            Exit = () => ConfirmExit(),
        };

        // Back to the project manager: only when it launched the editor (a project given on the
        // command line keeps its one project; Exit is the way out).
        if (m_config.StartInProjectManager)
        {
            file.CloseProject = () => m_managerMode.CloseProject();
        }

        EditorAppActions.RegisterFileActions(actions, file);
        EditorAppActions.RegisterEditActions(actions, new EditActions
        {
            Context = m_context,
            Preferences = OpenPreferences,
            ExportTemplates = () => OpenTemplates(),
        });
        EditorAppActions.RegisterProjectActions(actions, new ProjectActions
        {
            // Report Resource Memory reads the session's resources through it.
            Context = m_context,
            Settings = OpenProjectSettings,
            ExportPresets = OpenExport,
            OpenCodeFolder = () => m_codeOpener.Open(string.Empty, 0, 0),
            AddNativeCode = AddNativeCode,
            BuildProject = BuildProject,
            OpenWithThisBuild = OpenWithThisBuild,
            ReloadCode = () => m_session.ReloadProjectCode(),
        });

        // One page's asset: its changes saved first, so what cooks is what it shows.
        EditorAppActions.RegisterBuildActions(actions, m_context,
            page => CookPage(page, false),
            page => CookPage(page, true),
            ReimportPage);

        // The Game tab through the context's GamePageFactory: unset until the play library
        // registers it, Play says so.
        EditorAppActions.RegisterGameActions(actions, new GameActions
        {
            Context = m_context,
            Play = () => m_pages.OpenGame(false),
            PlayNewInstance = () => m_pages.OpenGame(true),
            OpenSaves = OpenPlaySaves,
            ClearSaves = AskClearPlaySaves,
        });

        ViewActions view = new ViewActions
        {
            Context = m_context,
            ResetLayout = () => m_dock.ResetLayout(),
            Assets = () => m_dock.BringToFront(EditorDock.PanelAssets),
            Console = () => m_dock.BringToFront(EditorDock.PanelConsole),
            Mcp = () => m_dock.BringToFront(EditorDock.PanelMcp),
            Profiler = () => m_dock.BringToFront(EditorDock.PanelProfiler),
            ProfilerRecording = () => (m_profiler != null) && m_profiler.IsRecording,
            Screenshot = TakeEditorScreenshot,
            CommandPalette = OpenCommandPalette,
        };
        view.ProfilerRecord = () =>
        {
            if (m_profiler == null)
            {
                return;
            }

            m_dock.BringToFront(EditorDock.PanelProfiler);
            if (m_profiler.IsRecording)
            {
                m_profiler.Stop();
            }
            else
            {
                m_profiler.Start();
            }
        };
        EditorAppActions.RegisterViewActions(actions, view);
        EditorAppActions.RegisterHelpActions(actions, new HelpActions
        {
            About = ShowAbout,
        });
    }

    /// This build's identity, in a message box over the editor, with a button that copies it.
    /// Nothing with no interface.
    private void ShowAbout()
    {
        SceneRoot? root = m_window.Root;
        if (root == null)
        {
            return;
        }

        MessageBox about = AboutBox.Make(EngineVersion.BuildIdentity(), line =>
            _ = m_context.CopyText(m_window.Root?.EventDispatcher?.Clipboard, line,
                "the version"));
        about.OpenModal(root);
    }

    /// The status bar's job (a job's title, how far, its step of how many; else a cook, of unknown
    /// length) and the MCP item (its port or off, and the tool of a call still running). A job's
    /// progress no longer takes the message line.
    private void UpdateStatusBar()
    {
        EditorStatusBar? status = m_window.StatusBar;
        if (status == null)
        {
            return;
        }

        JobProgress progress = new JobProgress();
        TaskHandle? job = m_context.Tasks.RunningIn(m_context.BuildLane);
        if (job != null)
        {
            progress.Active = true;
            progress.Title = job.Name;
            progress.Fraction = job.Fraction;
            progress.Step = job.Step;
            progress.StepIndex = job.StepIndex;
            progress.StepCount = job.StepCount;
        }

        status.ShowWork(progress, m_cookService.IsCooking);
        EditorMcpHost? host = m_mcp?.Host;
        if ((host != null) && host.IsRunning)
        {
            McpActivity.Entry? running = m_mcp!.Activity.RunningCall;
            string client = m_mcp.ClientName;
            string tooltip = (client.Length == 0)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"MCP: listening on 127.0.0.1:{host.BoundPort}. Show the MCP panel")
                : string.Create(CultureInfo.InvariantCulture,
                    $"MCP: listening on 127.0.0.1:{host.BoundPort}, {client} connected. Show the MCP panel");
            status.SetAgent(true, string.Create(CultureInfo.InvariantCulture,
                $"MCP {host.BoundPort}"), (running != null) ? running.Tool : string.Empty,
                tooltip);
        }
        else
        {
            status.SetAgent(false, "MCP off", string.Empty,
                "MCP: stopped. Show the MCP panel to start it");
        }
    }

    /// Window screenshots: last frame's written, missing windows failed, the user told, and the
    /// command line's timed shot, rebuild and exit.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void UpdateCaptures(IApplicationHost host, float dt)
    {
        // Recorded last frame: written once the GPU has run the copies; a window closed before it
        // drew fails its capture rather than leaving it waiting.
        if (host.Graphics?.Raw != null)
        {
            m_windowCapture.Complete(host.Graphics.Raw);
        }

        if (m_windowCapture.Busy)
        {
            List<uint> open = [];
            if (host.Shell?.WindowManager != null)
            {
                foreach (IWindow window in host.Shell.WindowManager.Windows)
                {
                    if ((window != null) && window.IsOpen)
                    {
                        open.Add(window.Id);
                    }
                }
            }

            m_windowCapture.FailMissing([.. open]);
        }

        if (m_announceScreenshot && !m_windowCapture.Busy)
        {
            m_announceScreenshot = false;
            List<WindowShot> shots = [];
            m_windowCapture.Shots(shots);
            if ((shots.Count > 0) && (shots[0].State == WindowCaptureState.Written))
            {
                m_context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
                    $"Screenshot saved: {shots[0].Path}"));
            }
            else
            {
                m_context.Notify(NoticeKind.Error,
                    "The screenshot failed (the Console, category Screenshot, says why)");
            }
        }

        bool screenshotRequested = m_config.ScreenshotPath.Length > 0;
        if ((m_config.AutoExitSeconds <= 0.0f) && (m_config.AutoRebuildSeconds <= 0.0f)
            && !screenshotRequested)
        {
            return;
        }

        m_elapsed += dt;
        if ((m_config.AutoExitSeconds > 0.0f) && (m_elapsed >= m_config.AutoExitSeconds))
        {
            host.RequestExit();
        }

        if ((m_config.AutoRebuildSeconds > 0.0f) && !m_autoRebuilt
            && (m_elapsed >= m_config.AutoRebuildSeconds))
        {
            m_autoRebuilt = true;
            m_cookService.RequestCook(true);
        }

        if (screenshotRequested && !m_screenshotFired
            && (m_elapsed >= m_config.ScreenshotAfterSeconds))
        {
            // One shot: the next main-window frame records it.
            m_screenshotFired = true;
            RenderWindow? main = host.MainRenderWindow;
            if (main != null)
            {
                m_windowCapture.Request([new WindowShotRequest(main.Window.Id, true,
                    m_config.ScreenshotPath)]);
            }
        }

        // The capture settles a frame or two after it fires (record, then map and write); Busy
        // clears whether the file was written or the capture failed.
        if (screenshotRequested && m_config.ScreenshotExit && m_screenshotFired
            && !m_windowCapture.Busy)
        {
            host.RequestExit();
        }
    }

    /// The ids of the windows that can draw a frame now, the main window first; empty while the
    /// main window is minimised (nothing to capture).
    private void CapturableWindows(List<uint> outWindows)
    {
        outWindows.Clear();
        if (m_host == null)
        {
            return;
        }

        RenderWindow? main = m_host.MainRenderWindow;
        if ((main == null) || !main.Window.IsOpen || main.Window.IsMinimized)
        {
            // A minimised editor draws no frame.
            return;
        }

        outWindows.Add(main.Window.Id);
        if (m_host.Shell?.WindowManager == null)
        {
            return;
        }

        foreach (IWindow window in m_host.Shell.WindowManager.Windows)
        {
            if ((window != null) && (window.Id != main.Window.Id) && window.IsOpen
                && !window.IsMinimized)
            {
                outWindows.Add(window.Id);
            }
        }
    }

    /// View > Screenshot Editor (F12): the main window to a new PNG under
    /// &lt;user-data&gt;/screenshots, the path or the failure said once written.
    private void TakeEditorScreenshot()
    {
        List<uint> windows = [];
        CapturableWindows(windows);
        if (windows.Count == 0)
        {
            return;
        }

        if (!EditorWindowTools.NewScreenshotPath("editor", out string path))
        {
            m_context.Notify(NoticeKind.Error, "Could not create the screenshots folder");
            return;
        }

        m_windowCapture.Request([new WindowShotRequest(windows[0], true, path)]);
        m_announceScreenshot = true;
    }
}
