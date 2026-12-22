using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Behavior;
using Diligent.Behavior.Pipeline;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Preview;
using Diligent.Editor.Project;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Project;
using Diligent.Fonts.Resource;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Engine.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Settings;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// What an EditorSession works over. The services are borrowed for its life; the delegates are its
/// own.
public sealed class EditorSessionServices
{
    public EditorContext? Context;

    public EditorCookService? Cook;

    public BuilderRegistry? Builders;

    public ThumbnailService? Thumbnails;

    /// The per-user editor settings (the code editor's preferences). Null: none.
    public SettingsStore? UserSettings;

    /// The recent projects changed (an open recorded): their store is saved.
    public System.Action? ProjectsChanged;

    /// The user's project registry an open is recorded in. Null: not recorded.
    public ProjectManagerController? Projects;

    /// The embedded runtime the project's resources attach to; both null until the application
    /// starts it (SetEmbedded), and a headless session runs without one.
    public IApplicationHost? EmbeddedHost;

    public DefaultApplication? EmbeddedApp;

    /// The plugin parts a project may enable; null is the parts that registered in this binary
    /// (PluginRegistry). BORROWED.
    public List<PluginPart>? PluginParts;

    /// What the project's plugins' Tooling parts add their MCP tools through (null: none).
    /// BORROWED.
    public McpPluginServices? PluginTools;

    /// What a plugin's Editor part makes its asset pages with, as the editor's own pages are made
    /// (null: none, and a plugin's pages are not made). BORROWED.
    public AssetPageServicesSource? PageServices;

    /// Seeds a new project's starter content (the executable composes it); null: none.
    public Action<EditorContext, EditorProject>? SeedNewProject;

    /// The project opened, its services up: the application brings its views up (the MCP host, the
    /// pages, the project's layout, else the default).
    public Action<EditorProject>? OnOpened;

    /// The plugins changed while the editor runs (the project's own packages enabled, or gone with
    /// their code): what the application built from their registries (the menu bar and its File
    /// &gt; New) is built again NOW. A menu built earlier holds the actions and creators it showed,
    /// and one that left kept the code it came from loaded.
    public Action? OnPluginsChanged;

    /// The project is about to close, its services still up, its views' state already saved
    /// (CaptureState): the views go first, what they add as they go written by the close after.
    public Action? OnClosing;

    /// The views' state into the store, each time it is written and before the project closes (the
    /// dock's layout).
    public Action<SettingsStore>? CaptureState;

    /// A cook finished (its summary on the cook service), the products reloaded and the game UI
    /// bound again: the views refresh, the user hears.
    public Action? OnCookFinished;

    /// The project's settings were saved, the game UI's defaults applied again: the views that show
    /// the settings refresh (the Project page).
    public Action? OnSettingsChanged;
}

/// What an Open may do besides open.
public struct EditorSessionOpenOptions
{
    /// A folder with no project becomes one (the command line's, and the launcher's New Project).
    public bool Scaffold;

    public string ScaffoldName;

    /// The script languages a project this open makes enables (their plugin ids; null:
    /// ProjectScaffold.NewProjectLanguages).
    public IReadOnlyList<string>? ScaffoldLanguages;

    /// Seed the starter content into a project this open created, or one opened with no default
    /// scene yet (the launcher's New Project, which applies the game template first).
    public bool Seed;

    /// Hears how many source assets the open's scan has read, as it reads them. BORROWED: for the
    /// call.
    public Action<int>? OnScanned;

    /// The project is stamped with this engine as it opens (the launcher's open gate moved it
    /// here), so it reads as this version's from then on.
    public bool Restamp;

    public EditorSessionOpenOptions()
    {
        Scaffold = false;
        ScaffoldName = "Untitled";
        ScaffoldLanguages = null;
        Seed = false;
        OnScanned = null;
        Restamp = false;
    }
}

/// The project the editor has open, out of the application. Opening one (or, from the command line,
/// scaffolding a bare folder into one) sets up what lives as long as it does: the context's project,
/// the per-project editor store (dock layout, favourites, open pages), the resources over its cooked
/// database and its prefabs attached to the embedded runtime, the cook service and the hooks the
/// context runs it through, the thumbnails, and the game UI's defaults; it records the open in the
/// user's project registry and seeds a new project's starter content. Closing takes them down in the
/// reverse order and saves the store. What the views do at those moments (the pages, the layout, the
/// MCP host) goes through the hooks the application gives it, and their state goes into the store
/// each time it is written.
///
/// The store's section types must be registered (EditorAppSerializables) before an open: a section
/// it cannot make aborts the load, and a later save would drop what was left out.
public sealed class EditorSession : IDisposable
{
    private readonly EditorSessionServices m_services;

    private EditorProject? m_project;

    /// The game's own behaviour classes while a project is open, so they can be
    /// taken back out when it closes or is rebuilt.
    private BehaviorAssemblyHost? m_gameBehaviors;

    /// The build of the project's own code while it runs, off the frame.
    private TaskHandle? m_codeBuild;

    /// Whether the project's own code is still to come: the cook waits for it, since its builders
    /// and the classes it describes may be the project's own.
    private bool m_codeAwaited;

    /// Bumped as a project opens and closes, so a build's completion for one no longer open does
    /// nothing.
    private int m_codeGeneration;

    /// The watch on the project's code, made on the watch lane as the project opens (its baseline
    /// is a walk); null until then.
    private CodeWatch? m_codeWatch;

    /// The project's code folders as a tree (the Assets panel's Code and Plugins), loaded with the
    /// watch and kept in step by its sweeps; null until then.
    private CodeTree? m_codeTree;

    /// A sweep of the code watch while it runs, on the watch lane.
    private TaskHandle? m_codeSweep;

    private double m_lastCodeSweep;

    /// Reload requests, numbered as they come. A build covers every request made before it
    /// started; one made while a build runs is queued and gets the build after it.
    private int m_reloadRequested;

    private int m_reloadCovered;

    private int m_reloadAnswered;

    private bool m_reloadLoaded;

    private string m_reloadMessage = string.Empty;

    private bool m_reloadQueued;

    private bool m_reloadQueuedAsked;

    /// A reload between taking the old code out and finishing: another request waits for it, as
    /// one made during a build does, so two never unload and load over each other.
    private bool m_replacing;

    /// A build a change started while a game ran: it goes in once play stops, rather than taking
    /// its types away from the running game.
    private BehaviorBuildResult? m_heldBuild;

    private List<string>? m_heldParts;

    /// The code changed with reload on save off: said once, until the next reload.
    private bool m_changeSaid;

    /// What the projects' Pipeline parts add to the editor's registries, attached to each project's
    /// plugin host, which goes before it.
    private PipelinePluginServices? m_pipelinePlugins;

    /// The export hooks the projects' Tooling parts add, attached to each project's plugin host.
    private ExportPluginServices? m_exportHooks;

    private SettingsStore? m_store;

    /// Close is closing the views: a save writes, captures nothing.
    private bool m_closingViews;

    private ResourceManager? m_resources;

    // Which references each cook's reload revealed have been asked for.
    private readonly ReferenceCookRounds m_referenceRounds = new ReferenceCookRounds();

    /// The thumbnails' GPU stage while a project is open over an embedded runtime.
    private ThumbnailStage? m_thumbnailStage;

    public EditorSession(EditorSessionServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    /// Null with no project.
    public EditorProject? Project => m_project;

    /// The open project's code folders as a tree; null until its watch is made.
    public CodeTree? CodeTree => m_codeTree;

    /// The per-project editor store (dock layout, favourites, open pages); null with no project.
    public SettingsStore? Store => m_store;

    /// The resources over the project's cooked database and its authored records
    /// (EditorProject.ResourceDb); null with no project.
    public ResourceManager? Resources => m_resources;

    /// The thumbnails' GPU stage while a project is open over an embedded runtime: the application
    /// stages a job each frame and renders it in the scene renderer's bracket.
    public ThumbnailStage? Stage => m_thumbnailStage;

    /// Opens the project in `directory`, closing the one open first: false (said on the status line)
    /// when there is none there and none may be made.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public bool Open(string directory) => Open(directory, new EditorSessionOpenOptions());

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public bool Open(string directory, EditorSessionOpenOptions options)
    {
        EditorContext context = m_services.Context!;
        if (string.IsNullOrEmpty(directory))
        {
            context.SetStatus("No project directory - pass one on the command line.");
            return false;
        }

        Close();
        bool seed = false;
        m_project = EditorProject.Open(directory, options.OnScanned);
        if ((m_project == null) && options.Scaffold)
        {
            if (EditorProject.Create(directory, options.ScaffoldName,
                options.ScaffoldLanguages ?? ProjectScaffold.NewProjectLanguages).IsOk)
            {
                m_project = EditorProject.Open(directory, options.OnScanned);
                seed = (m_project != null) && options.Seed;
            }
        }

        if (m_project == null)
        {
            context.SetStatus(string.Create(CultureInfo.InvariantCulture,
                $"Failed to open project: {directory}"));
            return false;
        }

        EditorProject project = m_project;

        // A project made just before this open (the launcher's New Project applies the template,
        // then opens it) has no default scene yet: seeded when asked, as a scaffold this open made
        // is. One with a default scene is not new, whatever the options say.
        if (options.Seed && !seed && (project.Settings.DefaultSceneId == Guid.Empty)
            && (project.Settings.DefaultScene.Length == 0))
        {
            seed = true;
        }

        if (options.Restamp && project.SaveSettings().IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: {directory} could not be stamped with this engine");
        }

        context.SetProject(project);
        // A plugin's manager joining a scene that is already open takes the records the scene
        // kept for its type: the project's own packages arrive after its scenes are read, and a
        // reload brings them again, so without this a scene would keep a type's records beside
        // its live components, and a restore would read the stale ones back over them.
        SceneSubsystem? liveScenes =
            m_services.EmbeddedHost?.Subsystems.GetSubsystem<SceneSubsystem>();
        if (liveScenes != null)
        {
            liveScenes.LiveInstallHook = SceneResolve.ResolveAllUnresolvedRecords;
        }

        // The plugins the editor links now; the project's own packages once their code has
        // built, off the frame, so the project opens without waiting for a compiler.
        LoadPlugins(project, context);

        // Every type the project's files are read as is registered now.
        project.PlaceAllFiles();
        StartProjectCode(project, context);
        ConfigureThumbnails();

        // What the open-time header scans read: how many envelopes, in files of how many bytes.
        ScanStats source = project.SourceDb.LastScanStats;
        ScanStats cookedStats = project.CookedDb.LastScanStats;
        GlobalLogger.Log(LogLevel.Information,
            $"Editor: project open scan: sources {source.Envelopes} envelopes in {source.BytesOpened / 1024} KB of files, cooked {cookedStats.Envelopes} envelopes in {cookedStats.BytesOpened / 1024} KB of files");
        OpenProjectStore();
        AttachResources();

        // The GPU half of the thumbnails, once the resources exist (the stage keeps them: a null one
        // stalls every queued job), on the embedded host whose context holds the scene and render
        // subsystems. It goes before the service resets, so a job in flight unstages.
        if ((m_services.EmbeddedHost != null) && (m_services.Thumbnails != null))
        {
            m_thumbnailStage = new ThumbnailStage(m_services.EmbeddedHost,
                m_services.Thumbnails, m_resources);
        }

        DefaultApplication? app = m_services.EmbeddedApp;

        // Scripted scene loads read the sources.
        app?.SetContentDatabase(project.SourceDb);
        ReportPluginsNotLoaded(project, context, own: false);
        ApplyGameUiDefaults();
        if ((app?.Gui != null) && (project.Settings.DefaultUiFontId == Guid.Empty)
            && HasFontAssets(project.SourceDb.RootGroup))
        {
            // A project with fonts and no default draws with the built-in one: the setting is named.
            GlobalLogger.Log(LogLevel.Information,
                $"UI: the project has fonts but none is the default UI font, so game UI text draws with the built-in font; set Project Settings > Default UI font to use one of them");
        }

        context.OnProjectSettingsChanged = () =>
        {
            ApplyGameUiDefaults();
            m_services.OnSettingsChanged?.Invoke();
        };
        StartCook();

        m_services.OnOpened?.Invoke(project);
        if (m_services.Projects != null)
        {
            // The open records in the per-user registry, most recent first.
            m_services.Projects.NoteOpened(directory, project.Name,
                project.Settings.EngineVersion);
            m_services.ProjectsChanged?.Invoke();
        }

        if (seed && (m_services.SeedNewProject != null))
        {
            // Once, before the first cook picks everything up; the assets view shows the new rows
            // when that cook finishes (its hook).
            m_services.SeedNewProject(context, project);

            // The seed set the manifest's defaults.
            _ = project.SaveSettings();
            m_services.Cook!.RequestCook(false);
            context.SetStatus("Project created with starter content.");
        }

        // The project's line follows the starter content's, always; while its code builds, that
        // says so, and the line comes when it is in.
        context.SetStatus(m_codeAwaited
            ? "Building the project's code..."
            : string.Create(CultureInfo.InvariantCulture,
                $"Project: {project.Name}  ({project.Directory})"));
        return true;
    }

    /// Closes the project: the views' state saved while they are up, the views (the hook), then the
    /// cook, the thumbnails, the store written again, the resources, the store, the project last.
    /// Nothing when none is open.
    public void Close()
    {
        if (m_project == null)
        {
            return;
        }

        EditorContext context = m_services.Context!;

        // A build of the project's code still running ends without loading anything.
        ++m_codeGeneration;
        m_codeAwaited = false;
        m_codeBuild?.Cancel();
        m_codeBuild = null;
        m_codeWatch = null;
        m_codeTree = null;
        m_heldBuild = null;
        m_heldParts = null;
        m_reloadQueued = false;
        m_replacing = false;
        if (m_reloadAnswered < m_reloadRequested)
        {
            m_reloadCovered = m_reloadRequested;
            AnswerReload(false, "the project closed before its code reloaded");
        }

        // The views' state, while they are up.
        SaveStore();

        // The pages close next, and a page saves its own state as it goes (a scene its view), which
        // asks for a save: that writes what they add without capturing the views again, or the open
        // pages would be written as they close, the last leaving none to reopen.
        m_closingViews = true;
        m_services.OnClosing?.Invoke();
        m_closingViews = false;

        // Joins a cook in flight before the databases go.
        m_services.Cook!.Shutdown();

        // The editor's long work reads the project (an export, an import's writes, a preview): what
        // waits is dropped and what runs is told to stop and waited for, before the project goes.
        context.Tasks.CancelAll();
        context.Tasks.Finish();

        // They reach this session.
        m_services.Cook.OnCookFinished = null;
        m_services.Cook.OnContentChanged = null;

        // It reaches this session's context.
        m_services.Cook.SettingsAssets = null;

        // Unstages and drops its GPU objects while the renderer lives.
        m_thumbnailStage?.Dispose();
        m_thumbnailStage = null;

        // In-flight slots outlive harmlessly; the entries drop.
        m_services.Thumbnails!.Reset();

        // What the views put in it as they closed (the open pages), the views not captured again:
        // what they were is in it already, and what they are now is closing.
        WriteStore();
        context.OnCookRequested = null;
        context.CookBusy = null;
        context.CodeBusy = null;
        context.AwaitsCook = null;
        context.OnCookRequestedFor = null;
        context.OnFavoritesChanged = null;
        context.OnProjectSettingsChanged = null;
        if (m_services.EmbeddedApp != null)
        {
            // The resources detach before they go; the runtime's consumers are null-tolerant
            // between projects.
            m_services.EmbeddedApp.AttachResourceManager(null, m_services.EmbeddedHost!);

            // The sources go with the project.
            m_services.EmbeddedApp.SetContentDatabase(null);
        }

        context.Resources = null;

        // The view's predicate asks the manager, which goes next.
        m_project.ResourceDb.SetFallthrough(null);
        m_resources?.Dispose();
        m_resources = null;

        // The project's plugins after what may hold their types (the resources), before the project.
        context.Plugins = null;
        context.ExportHooks = null;
        m_services.EmbeddedApp?.DestroyPluginHost();
        m_services.OnPluginsChanged?.Invoke();

        context.ProjectEditorSettings = null;
        context.OnProjectEditorSettingsSaveRequested = null;
        m_store = null;
        context.SetProject(null);
        m_project.Dispose();
        m_project = null;

        // The project's code last: after its plugins, which may be its own parts, and after the
        // project, whose databases hold objects of its types (a note it read). So a reopened
        // project registers what its next build produced rather than what the last one did.
        _ = UnloadGameBehaviors();
        context.SetStatus("Project closed.");
    }

    /// The embedded runtime's host and application, once they are up (the application starts them
    /// after this is made).
    public void SetEmbedded(IApplicationHost host, DefaultApplication app)
    {
        m_services.EmbeddedHost = host;
        m_services.EmbeddedApp = app;
    }

    /// Writes the per-project store, the views' state captured into it first (not while they close:
    /// what they were is already in it).
    public void SaveStore()
    {
        if ((m_project == null) || (m_store == null))
        {
            return;
        }

        if ((m_services.CaptureState != null) && !m_closingViews)
        {
            m_services.CaptureState(m_store);
        }

        WriteStore();
    }

    /// Binds the project's fonts (the default and its others) and its sheets onto the embedded app's
    /// engine GUI. Idempotent: at project open, after every finished cook (a fresh checkout's first
    /// cook creates the products the open-time bind missed), and on settings save.
    public void ApplyGameUiDefaults()
    {
        DefaultApplication? app = m_services.EmbeddedApp;
        if ((m_project == null) || (m_resources == null) || (app == null))
        {
            return;
        }

        // Bound only once cooked: a new project's first open asks before its first cook has made
        // them, and a bind of a product that is not there warns of a broken reference.
        ContentDatabase cooked = m_project.CookedDb;
        bool Ready(Guid id) => (id != Guid.Empty) && (cooked.GetInstance(id) != null);

        Guid fontId = m_project.Settings.DefaultUiFontId;

        // A hold per font bound: the GUI's font service points into each product.
        List<ResourceHold?> owners = [];
        try
        {
            Font? defaultFont = null;
            if (Ready(fontId))
            {
                Proxy<Font> proxy = m_resources.Bind<Font>(fontId);
                owners.Add(new ResourceHold(proxy.Handle));
                defaultFont = proxy.Get;
            }

            // The other UI fonts, each a family beside the default; always set, so one taken off the
            // list leaves the game GUI too.
            List<Font?> extras = [];
            foreach (Guid id in m_project.Settings.UiFontIds)
            {
                if (!Ready(id))
                {
                    continue;
                }

                Proxy<Font> proxy = m_resources.Bind<Font>(id);
                if (proxy.Get is Font font)
                {
                    extras.Add(font);
                    owners.Add(new ResourceHold(proxy.Handle));
                }
            }

            // The engine GUI takes the fonts, and the project's sheets in order (a sheet not cooked
            // yet resolves once it is: the cook finished callback lands here again).
            if (app.Gui != null)
            {
                app.Gui.SetFonts(defaultFont, System.Runtime.InteropServices.CollectionsMarshal
                    .AsSpan(extras), System.Runtime.InteropServices.CollectionsMarshal
                    .AsSpan(owners));
                app.Gui.SetStyleSheets([.. m_project.Settings.GuiStyleSheetIds]);
            }
        }
        finally
        {
            foreach (ResourceHold? owner in owners)
            {
                owner?.Dispose();
            }
        }
    }

    /// The project closes with the session; the fields then have nothing left to free.
    public void Dispose() => Close();

    /// Tells the user which of the project's plugins did not load here (missing or refused), each
    /// with why in the log; their entries and settings are kept as written.
    private static void ReportPluginsNotLoaded(EditorProject project, EditorContext context,
        bool own)
    {
        List<string> names = [];
        foreach (EnabledPlugin entry in project.Settings.Plugins)
        {
            // The project's own packages are reported once their code is in, the rest at open.
            if ((entry.Path.Length != 0) != own)
            {
                continue;
            }

            PluginStatus status = new PluginStatus();
            PluginStatus.Of(entry, context.Plugins, status);
            if ((status.State != PluginState.Missing) && (status.State != PluginState.Refused))
            {
                continue;
            }

            if (context.Plugins == null)
            {
                // A host logged its own refusals as it loaded.
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editor: {status.Reason}; its entry and settings are kept as written");
            }

            names.Add(entry.Id);
        }

        if (names.Count > 0)
        {
            context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"Plugins not loaded: {string.Join(", ", names)} (the Console says why; their settings are kept)."));
        }
    }

    /// Does the source database hold any FontAsset, recursively? Answers "the project has fonts but
    /// none is the default", so the game UI can warn actionably.
    private static bool HasFontAssets(Group? group)
    {
        if (group == null)
        {
            return false;
        }

        foreach (Instance instance in group.Instances)
        {
            if (instance.TypeName == "FontAsset")
            {
                return true;
            }
        }

        foreach (Group child in group.Groups)
        {
            if (HasFontAssets(child))
            {
                return true;
            }
        }

        return false;
    }

    /// Builds the project's own code, the parts of its own plugin packages the editor takes, OFF
    /// THE FRAME, and loads it when the build ends (ProjectCodeBuilt): its behaviour classes, so a
    /// scene can MAKE them, and its packages, enabled beside the plugins the open enabled.
    ///
    /// WITHOUT THIS A COOKED CLASS IS NOT A RUNNABLE ONE, which a running editor said plainly: with
    /// the class asset cooked and nothing loaded, it answered "no behavior class 'Turret' is
    /// registered in this build" and disabled the slot, and behavior_list reported none. The cook
    /// describes a class; this makes it exist.
    ///
    /// OFF THE FRAME because a build takes seconds when nothing changed and a minute when the
    /// engine it builds against did, and the editor answered nothing meanwhile. Until it is in,
    /// the cook waits, and a scene naming the project's components keeps them as records it does
    /// not know yet, which the refresh after the load resolves.
    ///
    /// A PROJECT WITH NO CODE IS THE ORDINARY CASE and says nothing.
    private void StartProjectCode(EditorProject project, EditorContext context)
    {
        _ = UnloadGameBehaviors();
        StartCodeWatch(project, context);

        List<string> parts = [];
        ProjectCode.PartProjects(project.Directory, project.Settings, HostRole.Editor, parts);
        if (parts.Count == 0)
        {
            return;
        }

        int generation = ++m_codeGeneration;
        m_codeAwaited = true;
        context.SetStatus("Building the project's code...");
        BehaviorBuildResult? build = null;
        m_codeBuild = context.Tasks.Submit("Build the project's code",
            work =>
            {
                // The task's cancellation (the project closing) stops the build itself.
                build = BehaviorProjectBuilder.BuildAll(parts, "Debug",
                    BehaviorProjectBuilder.DefaultTimeoutSeconds, work.Token);
                return Result.Ok;
            },
            _ =>
            {
                m_codeBuild = null;
                if ((generation == m_codeGeneration) && (build != null))
                {
                    ProjectCodeBuilt(project, context, parts, build);
                    StartQueuedReload();
                }
            },
            context.BuildLane);
    }

    /// The watch on the project's code, baselined on the watch lane: a walk of Code/ and Plugins/.
    private void StartCodeWatch(EditorProject project, EditorContext context)
    {
        m_codeWatch = null;
        m_codeTree = null;
        string directory = project.Directory;
        CodeWatch? made = null;
        CodeTree? tree = null;
        _ = context.Tasks.Submit("Watch the project's code",
            _ =>
            {
                made = new CodeWatch(directory);
                tree = new CodeTree(directory);
                tree.Load();
                return Result.Ok;
            },
            _ =>
            {
                // Closing clears the project and a reopen makes a new one: a watch for one no
                // longer open is dropped.
                if (m_project == project)
                {
                    m_codeWatch = made;
                    m_codeTree = tree;
                }
            },
            context.WatchLane);
    }

    /// How often the code watch sweeps.
    private const double CodeSweepSeconds = 1.0;

    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// Once a frame: the code watch swept off the frame now and then, a change that has settled
    /// acted on (reloaded, or said, as the preference chooses), and a build held while a game ran
    /// put in once play has stopped.
    public void PollCode()
    {
        if (m_project == null)
        {
            return;
        }

        EditorContext context = m_services.Context!;
        double now = Now();
        CodeWatch? watch = m_codeWatch;
        if ((watch != null) && (m_codeSweep == null) && ((now - m_lastCodeSweep) >= CodeSweepSeconds))
        {
            m_lastCodeSweep = now;
            List<string> found = [];
            List<string> files = [];
            m_codeSweep = context.Tasks.Submit("Code sweep",
                _ =>
                {
                    watch.Sweep(found, files);
                    return Result.Ok;
                },
                swept =>
                {
                    m_codeSweep = null;
                    if (watch == m_codeWatch)
                    {
                        watch.Note(found.Count, Now());
                        _ = m_codeTree?.Apply(files);
                    }
                },
                context.WatchLane);
        }

        if ((watch != null) && watch.Settled(now))
        {
            CodeChanged(context);
        }

        if ((m_heldBuild != null) && (m_heldParts != null) && !m_replacing
            && !GameRunPages.AnyRunning(context))
        {
            BehaviorBuildResult build = m_heldBuild;
            List<string> parts = m_heldParts;
            m_heldBuild = null;
            m_heldParts = null;
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: play stopped, so the project's new code goes in");
            ReplaceProjectCode(m_project, context, parts, build);
        }
    }

    /// The project's code changed and the change has settled: reloaded when the preference says
    /// so, otherwise said once.
    private void CodeChanged(EditorContext context)
    {
        if (!EditorCodeEditorSettings.ReloadsOnSave(m_services.UserSettings))
        {
            if (!m_changeSaid)
            {
                m_changeSaid = true;
                GlobalLogger.Log(LogLevel.Information,
                    $"Editor: the project's code changed; Project > Build and Reload Code loads it");
                context.SetStatus("The project's code changed: Build and Reload Code loads it");
            }

            return;
        }

        GlobalLogger.Log(LogLevel.Information, $"Editor: the project's code changed, so it rebuilds");
        _ = RequestCodeReload(asked: false, out _);
    }

    /// Whether the reload request numbered `request` has been answered, and if so whether new code
    /// went in and what was said of it. What the code_reload tool waits on.
    public bool CodeReloadAnswered(int request, out bool loaded, out string message)
    {
        loaded = m_reloadLoaded;
        message = m_reloadMessage;
        return m_reloadAnswered >= request;
    }

    /// The reload the request was for has ended, loaded or not: every request the build covered is
    /// answered, and a request queued behind it starts its build.
    private void AnswerReload(bool loaded, string message)
    {
        m_reloadAnswered = m_reloadCovered;
        m_reloadLoaded = loaded;
        m_reloadMessage = message;
    }

    private void StartQueuedReload()
    {
        if (!m_reloadQueued || m_replacing)
        {
            return;
        }

        bool asked = m_reloadQueuedAsked;
        m_reloadQueued = false;
        m_reloadQueuedAsked = false;
        StartReloadBuild(asked);
    }

    /// Builds the project's code again and REPLACES the running code with it: what the Build and
    /// Reload Code action runs. The build runs off the frame while the old code keeps running; a
    /// build that fails reports its errors at their source lines and keeps the old code. One that
    /// builds takes the old code out (ReplaceProjectCode) and puts the new in as the open does.
    public void ReloadProjectCode()
    {
        if (RequestCodeReload(asked: true, out string why) == 0)
        {
            m_services.Context?.SetStatus(why);
        }
    }

    /// A reload asked for (the action, the code_reload tool) or started by a change to the code.
    /// Returns the request's number, which CodeReloadAnswered answers once its reload has ended,
    /// or 0 with why there is nothing to reload. A request while a build runs waits for the next
    /// build. A change while a game runs builds now and goes in when play stops; an asked reload
    /// stops the game.
    public int RequestCodeReload(bool asked, out string why)
    {
        why = string.Empty;
        if (m_project == null)
        {
            why = "No project is open.";
            return 0;
        }

        List<string> parts = [];
        ProjectCode.PartProjects(m_project.Directory, m_project.Settings, HostRole.Editor, parts);
        if (parts.Count == 0)
        {
            why = "The project has no code of its own to reload.";
            return 0;
        }

        int request = ++m_reloadRequested;
        if ((m_codeBuild != null) || m_replacing)
        {
            m_reloadQueued = true;
            m_reloadQueuedAsked |= asked;
            m_services.Context?.SetStatus("The project's code is building; it builds again after");
            return request;
        }

        StartReloadBuild(asked);
        return request;
    }

    private void StartReloadBuild(bool asked)
    {
        if (m_project == null)
        {
            return;
        }

        EditorContext context = m_services.Context!;
        List<string> parts = [];
        ProjectCode.PartProjects(m_project.Directory, m_project.Settings, HostRole.Editor, parts);
        EditorProject project = m_project;
        int generation = m_codeGeneration;
        m_reloadCovered = m_reloadRequested;
        m_changeSaid = false;

        // A build held for the end of play is older than this one.
        m_heldBuild = null;
        m_heldParts = null;
        context.SetStatus("Building the project's code...");
        BehaviorBuildResult? build = null;
        m_codeBuild = context.Tasks.Submit("Build the project's code",
            work =>
            {
                build = BehaviorProjectBuilder.BuildAll(parts, "Debug",
                    BehaviorProjectBuilder.DefaultTimeoutSeconds, work.Token);
                return Result.Ok;
            },
            _ =>
            {
                m_codeBuild = null;
                if ((generation != m_codeGeneration) || (build == null))
                {
                    return;
                }

                // A change does not take its types away from a running game: the new code waits
                // for play to stop. A build that failed has nothing to wait with.
                if (!asked && build.Succeeded && GameRunPages.AnyRunning(context))
                {
                    m_heldBuild = build;
                    m_heldParts = parts;
                    GlobalLogger.Log(LogLevel.Information,
                        $"Editor: the project's code built; it reloads when play stops");
                    context.SetStatus("A code reload is pending: it goes in when play stops");
                    StartQueuedReload();
                    return;
                }

                ReplaceProjectCode(project, context, parts, build);
            },
            context.BuildLane);
    }

    /// A rebuild, built: the old code out and the new in. The project's own packages unload first
    /// (the loader reverses what they registered), then the code, and its context must be GONE:
    /// one still held means something keeps a type of the old code, and the new code's types would
    /// live beside the old ones under the same names: the new code then loads beside the old, and
    /// says so (FinishReplacingCode).
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Editor only: a project's code is loaded at run time by design, and the "
            + "editor is never trimmed or compiled ahead of time.")]
    private void ReplaceProjectCode(EditorProject project, EditorContext context,
        List<string> parts, BehaviorBuildResult build)
    {
        if (!build.Succeeded)
        {
            // Logged at their source lines; the running code stays.
            _ = BehaviorProjectHost.LoadBuilt(parts, build, BehaviorRegistry.Shared,
                out string fault);
            GlobalLogger.Log(LogLevel.Error, $"Editor: the project's code was not reloaded: {fault}");
            context.SetStatus($"Code not reloaded: {fault}; the last code that built still runs");
            AnswerReload(false, $"the code did not build, so the last code that built still runs: {fault}");
            StartQueuedReload();
            return;
        }

        m_replacing = true;

        // What runs the old code stops, and what holds its types is put aside as data: every
        // game run, then every live scene, captured to restore once the new code is in.
        List<(Scene Scene, SceneSnapshot Snapshot)> scenes = StopRunsAndCaptureScenes(context);

        // UNDO HISTORY DOES NOT CROSS A RELOAD: a step keeps what it changed as it was (a component
        // edit its component's type and values), which for the project's own types is the old
        // code's, and would hold it. The edits themselves are in the captured scenes, and a page
        // that was not at its saved point stays dirty.
        foreach (EditorPage page in context.OpenPages)
        {
            page.Commands.Clear();
        }

        PluginHost? plugins = context.Plugins;
        if (plugins != null)
        {
            List<string> own = [];
            foreach (EnabledPlugin entry in project.Settings.Plugins)
            {
                if ((entry.Path.Length != 0) && plugins.IsLoaded(entry.Id))
                {
                    own.Add(entry.Id);
                }
            }

            if (plugins.Unload(own, out string why).IsError)
            {
                GlobalLogger.Log(LogLevel.Error, $"Editor: the project's code was not reloaded: {why}");
                context.SetStatus($"Code not reloaded: {why}");
                m_replacing = false;
                AnswerReload(false, $"the code was not reloaded: {why}");
                StartQueuedReload();
                return;
            }

            project.RelinkPluginContent(new ContentChanges());
            m_services.OnPluginsChanged?.Invoke();
        }

        BehaviorAssemblyHost? old = m_gameBehaviors;
        m_gameBehaviors = null;
        old?.Unload();

        // THE CHECK WAITS A FEW FRAMES: what the editor's views showed of the old code (an
        // inspector's boxed component, a menu's items) is let go of as each next updates, and a
        // check in the same frame found the code still held by them.
        int generation = m_codeGeneration;
        AwaitUnload(context, old, ReloadSettleFrames, () =>
        {
            if (generation == m_codeGeneration)
            {
                FinishReplacingCode(project, context, parts, build, scenes, old);
            }
        });
    }

    /// The frames a reload waits between unloading the old code and first checking it went.
    private const int ReloadSettleFrames = 3;

    /// How long, in frames, the check keeps looking before it calls the old code held. What
    /// still held it in the runs that reported it (a Game tab's run just stopped, an inspector
    /// showing a component) had let go by the time a dump was taken.
    private const int ReloadHoldFrames = 60;

    /// `next` once the old code has gone or ReloadHoldFrames have passed, checking every few
    /// frames: each check collects, so it is not done every frame.
    private static void AwaitUnload(EditorContext context, BehaviorAssemblyHost? old, int waited,
        Action next)
    {
        AfterFrames(context, ReloadSettleFrames, () =>
        {
            if ((old == null) || old.UnloadCompleted(passes: 2) || (waited >= ReloadHoldFrames))
            {
                if (waited > ReloadSettleFrames)
                {
                    GlobalLogger.Log(LogLevel.Information,
                        $"Editor: the old code was checked for {waited} frame(s)");
                }

                next();
                return;
            }

            AwaitUnload(context, old, waited + ReloadSettleFrames, next);
        });
    }

    /// The old code checked gone, then the new put in and the scenes restored. Code still held
    /// means something keeps a type of it, which is a leak to fix where it is: the new code loads
    /// beside the old all the same, and the old stays in memory until the project closes. The
    /// reload always ends here, in the project it began in, so whoever asked for it (code_reload's
    /// agent among them) hears how it went.
    private void FinishReplacingCode(EditorProject project, EditorContext context,
        List<string> parts, BehaviorBuildResult build,
        List<(Scene Scene, SceneSnapshot Snapshot)> scenes, BehaviorAssemblyHost? old)
    {
        bool held = (old != null) && !old.UnloadCompleted();
        if (held)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: the project's old code did not unload: something still holds one of its types. The new code loads beside it; the old stays in memory until the project closes");
            context.Notify(NoticeKind.Warning,
                "The project's old code is still held in memory. It goes when the project closes.");
        }
        else
        {
            GlobalLogger.Log(LogLevel.Information, $"Editor: the project's code unloaded");
        }

        ProjectCodeBuilt(project, context, parts, build, refreshPages: false);
        RestoreScenes(scenes);
        GlobalLogger.Log(LogLevel.Information, $"Editor: the project's code reloaded");
        m_replacing = false;
        AnswerReload(true, held
            ? "the new code loaded beside the old, which something still holds until the project closes"
            : "the project's code reloaded");
        StartQueuedReload();
    }

    /// `next` after `frames` frames: each a task that does nothing, whose completion runs as the
    /// main thread pumps the pool, once a frame.
    private static void AfterFrames(EditorContext context, int frames, Action next)
    {
        if (frames <= 0)
        {
            next();
            return;
        }

        _ = context.Tasks.Submit("Wait a frame", _ => Result.Ok,
            _ => AfterFrames(context, frames - 1, next));
    }

    /// Every Game tab's run stopped, then every live scene captured (SceneSnapshot): serialized,
    /// so nothing of the old code's types is held, and restored INTO THE SAME scene objects, so a
    /// page, its selection and its unsaved edits come back as they were.
    private List<(Scene Scene, SceneSnapshot Snapshot)> StopRunsAndCaptureScenes(
        EditorContext context)
    {
        foreach (EditorPage page in context.OpenPages)
        {
            if (page is IGameRunPage run)
            {
                run.StopRun();
            }
        }

        List<(Scene Scene, SceneSnapshot Snapshot)> captured = [];
        SceneSubsystem? subsystem =
            m_services.EmbeddedHost?.Subsystems.GetSubsystem<SceneSubsystem>();
        subsystem?.ForEachScene(scene =>
        {
            SceneSnapshot? snapshot = SceneSnapshot.Capture(scene);
            if (snapshot != null)
            {
                captured.Add((scene, snapshot));
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editor: scene '{scene.Name}' could not be captured for the reload");
            }
        });
        string names = string.Join(", ", captured.ConvertAll(c => $"'{c.Scene.Name}'"));
        GlobalLogger.Log(LogLevel.Information,
            $"Editor: {captured.Count} scene(s) captured for the reload: {names}");
        return captured;
    }

    /// The captured scenes put back, after the new code's packages are enabled, so their
    /// components rehydrate through the new managers.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Editor only: a restore remaps a kept prefab override's references by "
            + "reflection, and the editor is never trimmed or compiled ahead of time.")]
    private void RestoreScenes(List<(Scene Scene, SceneSnapshot Snapshot)> captured)
    {
        foreach ((Scene scene, SceneSnapshot snapshot) in captured)
        {
            if (snapshot.Restore(scene, m_resources).IsError)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Editor: scene '{scene.Name}' did not restore after the reload");
            }
        }
    }

    /// The project's code, built: loaded, its packages enabled beside the open's plugins, their
    /// content and data laid in, the open pages refreshed so what they show resolves against it,
    /// and the cook let go.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Editor only: a project's code is loaded at run time by design, and the "
            + "editor is never trimmed or compiled ahead of time.")]
    private void ProjectCodeBuilt(EditorProject project, EditorContext context,
        List<string> parts, BehaviorBuildResult build, bool refreshPages = true)
    {
        m_gameBehaviors = BehaviorProjectHost.LoadBuilt(parts, build, BehaviorRegistry.Shared,
            out string fault);
        if (m_gameBehaviors != null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: game behaviours: {m_gameBehaviors.Names.Count} class(es) registered");
            EnableOwnPackages(project, context);
            bool migrated = MigrateBehaviorReferences(project, context);
            _ = ProjectBehaviorClasses.Report(project, context, "Project");
            if (refreshPages || migrated)
            {
                RefreshOpenPages(context);
            }

            context.SetStatus(string.Create(CultureInfo.InvariantCulture,
                $"Project: {project.Name}  ({project.Directory})"));
        }
        else if (fault.Length != 0)
        {
            // In the status bar as well as the log: an author who just opened a project and whose
            // behaviours are missing needs to know why without reading a log.
            GlobalLogger.Log(LogLevel.Error, $"Editor: game behaviours: {fault}");
            context.SetStatus($"Game behaviours not loaded: {fault}");
        }

        ReportPluginsNotLoaded(project, context, own: true);

        // The cook waited for the code; it goes now, the project's own builders in place.
        m_codeAwaited = false;
        m_services.Cook?.RequestCook(false);
    }

    /// The project's own packages, enabled beside the plugins the open enabled, their parts
    /// registered as the code loaded; their content linked and their data laid as the open's were.
    private void EnableOwnPackages(EditorProject project, EditorContext context)
    {
        PluginHost? plugins = context.Plugins;
        if (plugins == null)
        {
            return;
        }

        ReadOnlySpan<PluginPart> parts = (m_services.PluginParts != null)
            ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_services.PluginParts)
            : PluginRegistry.Parts;
        ProjectPlugins.Load(plugins, parts, project.Settings.Plugins.FindAll(
            entry => entry.Path.Length != 0), new PluginLoadReport());
        project.RelinkPluginContent(new ContentChanges());
        m_services.EmbeddedApp?.LayProjectPluginData(project.Directory, project.Settings.Plugins);
        m_services.OnPluginsChanged?.Invoke();
    }

    /// A project made when a behaviour class was an asset names its classes by their types from
    /// now on: possible only once the game's code is loaded, which is what knows them. True when a
    /// scene or prefab was rewritten, which an open page then reads again.
    private static bool MigrateBehaviorReferences(EditorProject project, EditorContext context)
    {
        BehaviorMigrationReport report =
            BehaviorReferenceMigration.Run(project, BehaviorRegistry.Shared.Names);
        foreach (string unnamed in report.Unnamed)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Project: a behaviour class asset was kept, its class not found: {unnamed}");
        }

        if (report.Changed)
        {
            string text = string.Create(CultureInfo.InvariantCulture,
                $"Project: behaviour classes are named by their types now: {report.SourcesRewritten} scene(s) and prefab(s) rewritten, {report.ClassAssetsRemoved} class asset(s) removed");
            GlobalLogger.Log(LogLevel.Information, $"{text}");
            context.Notify(NoticeKind.Info, text);
        }

        return report.SourcesRewritten != 0;
    }

    /// Every open page refreshed from its asset, as an outside change refreshes it: what it
    /// shows of the project's own types resolves now that they are in. A page with unsaved
    /// changes keeps them, and says so, as it does for an outside change.
    private static void RefreshOpenPages(EditorContext context)
    {
        foreach (EditorPage page in context.OpenPages)
        {
            page.OnAssetExternallyModified();
        }
    }

    /// Takes the game's classes back out of the shared registry and drops its assemblies; the
    /// plugin registry forgets the project's own parts as their context unloads.
    private bool UnloadGameBehaviors()
    {
        BehaviorAssemblyHost? code = m_gameBehaviors;
        m_gameBehaviors = null;
        if (code == null)
        {
            return true;
        }

        code.Unload();
        if (code.UnloadCompleted())
        {
            GlobalLogger.Log(LogLevel.Information, $"Editor: the project's code unloaded");
            return true;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Editor: the project's code did not unload: something still holds one of its types");
        return false;
    }

    /// Enables the plugins the project enables, those this editor links, in the embedded runtime's
    /// plugin host, before anything reads their types (the resources, the pages): their Engine,
    /// Pipeline, Tooling and Editor parts, each part offered the editor's context. Without an
    /// embedded runtime no plugin loads.
    private void LoadPlugins(EditorProject project, EditorContext context)
    {
        DefaultApplication? app = m_services.EmbeddedApp;
        PluginHost? plugins = app?.CreatePluginHost(HostRole.Editor);
        if (plugins == null)
        {
            return;
        }

        _ = plugins.Provide(context);
        if (m_services.PageServices != null)
        {
            _ = plugins.Provide(m_services.PageServices);
        }

        m_pipelinePlugins ??= new PipelinePluginServices(new PipelineRegistries(
            m_services.Builders!, context.Importers, context.Creators));
        m_pipelinePlugins.Attach(plugins);
        m_services.PluginTools?.Attach(plugins);
        m_exportHooks ??= new ExportPluginServices();
        m_exportHooks.Attach(plugins);
        context.ExportHooks = m_exportHooks;
        ReadOnlySpan<PluginPart> parts = (m_services.PluginParts != null)
            ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_services.PluginParts)
            : PluginRegistry.Parts;
        ProjectPlugins.Load(plugins, parts, project.Settings.Plugins.FindAll(
            entry => entry.Path.Length == 0), new PluginLoadReport());

        // The enabled plugins' content, linked into the source database (a plugin turned on or
        // off since the project opened comes or goes with its records).
        project.RelinkPluginContent(new ContentChanges());

        // The loaded packages' Data/ over the data mount, off again with the plugin host.
        app!.LayProjectPluginData(project.Directory, project.Settings.Plugins);
        context.Plugins = plugins;
    }

    /// Writes the per-project store as it is.
    private void WriteStore()
    {
        if ((m_project != null) && (m_store != null))
        {
            _ = ProjectEditorSettings.Save(m_store, m_project.EditorStateRoot());
        }
    }

    /// The thumbnail cache under the project's gitignored .cache.
    private void ConfigureThumbnails()
    {
        string thumbsDir = CorePath.Join(m_project!.CacheRoot(), "thumbs");
        _ = FileSystem.CreateDirectory(thumbsDir);
        EditorProject project = m_project;
        EditorCookService cook = m_services.Cook!;
        m_services.Thumbnails!.Configure(thumbsDir, id => project.SourceDb.GetInstance(id),
            m_services.Context!.Tasks, m_services.Context.LightLane,
            id => cook.RecipeHashFor(id), m_project.SourcesRoot());

        // A scene's or a prefab's thumbnail is named by the recipe hashes of what it shows, which
        // read nought while a cook runs: it waits for the cook rather than file under a passing name.
        m_services.Thumbnails.SetCookBusy(() => cook.IsReady && !cook.IsIdle);
    }

    /// The per-project store: absent on a fresh project, its sections then read as defaults.
    private void OpenProjectStore()
    {
        EditorContext context = m_services.Context!;
        m_store = new SettingsStore();
        Result loaded = ProjectEditorSettings.Load(m_store, m_project!.EditorStateRoot());
        if (loaded.IsError && (loaded.Error != ErrorCode.NotFound))
        {
            // NotFound is fine; anything else means the store loaded partially, since the store
            // aborts at the first section it cannot make, and a later save would rewrite the file
            // from what is left, losing the layout, favourites or open pages.
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: editor.project.settings.xml load FAILED (partial store), check for unregistered section types; later saves may drop sections");
        }

        context.ProjectEditorSettings = m_store;
        context.OnProjectEditorSettingsSaveRequested = SaveStore;

        // The per-user pinned assets; the browser and picker surface them first.
        ProjectEditorSettings.ApplyFavorites(context, m_store);
        context.OnFavoritesChanged = () =>
        {
            if ((m_project != null) && (m_store != null))
            {
                ProjectEditorSettings.CaptureFavorites(m_services.Context!, m_store);
                m_services.Context!.RequestProjectEditorSettingsSave();
            }
        };
    }

    /// The project's resources, attached to the embedded runtime (which registers the engine's
    /// factories into it), decoding on the editor's task pool. They read the project's cooked
    /// products and, beneath them, the authored records a factory here declares (a prefab), which
    /// only the sources hold: the manager answers which, from its factories at each lookup, and
    /// Close takes that answer back before the manager goes.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void AttachResources()
    {
        LayeredContentDatabase view = m_project!.ResourceDb;
        m_resources = new ResourceManager(view, m_services.Context!.Tasks);

        // What nothing has held for a while is released; the scenes (every page's and a run's) say
        // what they use, and a page holds what it shows directly.
        m_resources.SetUnusedFrames(ResourceManager.ApplicationUnusedFrames);
        _ = Scene.HoldResources(m_resources);
        ResourceManager resources = m_resources;
        view.SetFallthrough(resources.ReadsAuthoredRecord);

        // An asset with a source and no product yet (an uncooked project's first open) waits for the
        // cook: the page that binds it says so once (EditorPages.CookMissing) instead of a warning
        // per reference. A reference to no source at all still warns.
        EditorProject project = m_project;
        m_resources.SetAwaitsBuild(id => (project.CookedDb.GetInstance(id) == null)
            && (project.SourceDb.GetInstance(id) != null));
        m_services.Context.Resources = m_resources;
        if (m_services.EmbeddedApp != null)
        {
            m_services.EmbeddedApp.AttachResourceManager(m_resources, m_services.EmbeddedHost!);
        }
    }

    /// The cook over the project, and how the context reaches it.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void StartCook()
    {
        EditorContext context = m_services.Context!;
        EditorCookService cook = m_services.Cook!;
        BuilderRegistry builders = m_services.Builders!;
        cook.Initialize(m_project!, builders);

        // New code under Code/ is imported as it appears.
        cook.SetImporters(context.Importers);

        // The watchers' sweeps off the frame.
        cook.SetTasks(context.Tasks, context.WatchLane);

        // Pages request re-cooks after saving builder-backed assets.
        context.OnCookRequested = cook.RequestCook;

        // Cook-gated starts (play waits for the cook): anything in flight, or a request still
        // waiting to re-issue.
        context.CookBusy = () => cook.IsReady && !cook.IsIdle;

        // Play waits for the project's code as well: building, going in, or the open's first load.
        context.CodeBusy = () => (m_codeBuild != null) || m_replacing || m_codeAwaited;

        // A view drawn before the project was cooked (a scene's thumbnail) asks for what it shows,
        // and waits while the cook has not made it. A cook that ran and failed is not waited on.
        EditorProject project = m_project!;
        context.AwaitsCook = id =>
        {
            if (!cook.IsReady || !cook.IsIdle)
            {
                return false;
            }

            Instance? source = project.SourceDb.GetInstance(id);
            return (source != null) && (cook.BadgeFor(source) == CookBadge.Missing);
        };
        context.OnCookRequestedFor = roots => cook.RequestCookFor([.. roots], false);
        context.SourceAssetTypesOf = (product, outAssets) =>
            SceneReference.SourceAssetTypesFor(builders, product, outAssets);

        // The build lane's work (an export, an import's writes) reads the databases: mutations and
        // new cooks wait while it has any, as during a cook.
        cook.ExternalMutationLock = () => context.Tasks.IsLaneBusy(context.BuildLane)
            || m_codeAwaited;
        cook.OnCookFinished = CookFinished;

        // What the settings name cooks though no record refers to it (a plugin's box sheet).
        cook.SettingsAssets = outIds =>
        {
            if (context.Project is EditorProject open)
            {
                SettingFields.ForEachAsset(open.Settings, (key, id) =>
                {
                    if (id != Guid.Empty)
                    {
                        outIds.Add(id);
                    }
                });
            }

            SettingFields.ForEachPluginAsset(context.Plugins, (plugin, key, id) =>
            {
                if (id != Guid.Empty)
                {
                    outIds.Add(id);
                }
            });
        };

        // What changed under Content/ outside the editor reaches the open pages, the thumbnails and
        // the asset selection; the assets view follows the database's revision.
        cook.OnContentChanged = context.ApplyContentChanges;
    }

    /// Rebuilt products swap in behind their handles (live scenes see them, no reopen), then the
    /// game UI binds again (a fresh checkout's first cook makes what the open-time bind missed;
    /// AFTER the reload, since the game UI borrows the font product itself).
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void CookFinished()
    {
        // Recipe hashes moved; unchanged ones load from disk.
        m_services.Thumbnails!.InvalidateAll();
        if (m_resources != null)
        {
            foreach (Guid product in m_services.Cook!.LastCookedProducts)
            {
                m_resources.Reload(product);
            }
        }

        ApplyGameUiDefaults();
        CookRevealedReferences();
        m_services.OnCookFinished?.Invoke();
    }

    /// The reload just now built products that may hold references no earlier bind could see (a
    /// terrain's splat weights): those with a source and no product cook next, as a page's open
    /// cooks what it binds, until a round reveals nothing new.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void CookRevealedReferences()
    {
        if ((m_resources == null) || (m_project == null))
        {
            return;
        }

        List<Guid> unresolved = [];
        m_resources.CollectUnresolved(unresolved);
        EditorProject project = m_project;
        EditorCookService cook = m_services.Cook!;
        List<Guid> roots = m_referenceRounds.Next(unresolved, id =>
        {
            Instance? source = project.SourceDb.GetInstance(id);
            return (source != null) && (cook.BadgeFor(source) == CookBadge.Missing);
        });
        if (roots.Count == 0)
        {
            return;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Editor: {roots.Count} more referenced assets wait for the cook");
        cook.RequestCookFor([.. roots], false);
    }
}
