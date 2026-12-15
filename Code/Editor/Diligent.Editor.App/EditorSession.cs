using System;
using System.Collections.Generic;
using System.Globalization;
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

    /// The per-user editor settings, saved after an open is recorded. Null: not saved.
    public SettingsStore? UserSettings;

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
    /// A folder with no project becomes one (the command line's fallback; the manager scaffolds only
    /// through its New Project flow).
    public bool Scaffold;

    public string ScaffoldName;

    /// The script languages a project this open makes enables (their plugin ids; null:
    /// EditorProject.NewProjectLanguages).
    public IReadOnlyList<string>? ScaffoldLanguages;

    /// Seed the starter content into a project this open created.
    public bool Seed;

    /// Hears how many source assets the open's scan has read, as it reads them. BORROWED: for the
    /// call.
    public Action<int>? OnScanned;

    public EditorSessionOpenOptions()
    {
        Scaffold = false;
        ScaffoldName = "Untitled";
        ScaffoldLanguages = null;
        Seed = false;
        OnScanned = null;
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
                options.ScaffoldLanguages ?? EditorProject.NewProjectLanguages).IsOk)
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
        context.SetProject(project);
        // The plugins the editor links now; the project's own packages once their code has
        // built, off the frame, so the project opens without waiting for a compiler.
        LoadPlugins(project, context);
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
            // A project with fonts and no default renders no game-UI text: the fix is named.
            GlobalLogger.Log(LogLevel.Warning,
                $"UI: game UI has no default font, set Project Settings > Default UI font (the project has fonts, but none is the default, so game-UI text will not render)");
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
            if (m_services.UserSettings != null)
            {
                _ = EditorSettingsStore.SaveToUserData(m_services.UserSettings);
            }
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
                }
            },
            context.BuildLane);
    }

    /// Builds the project's code again and REPLACES the running code with it: what the Build and
    /// Reload Code action runs. The build runs off the frame while the old code keeps running; a
    /// build that fails reports its errors at their source lines and keeps the old code. One that
    /// builds takes the old code out (ReplaceProjectCode) and puts the new in as the open does.
    public void ReloadProjectCode()
    {
        if (m_project == null)
        {
            return;
        }

        EditorContext context = m_services.Context!;
        if (m_codeBuild != null)
        {
            context.SetStatus("The project's code is building already.");
            return;
        }

        List<string> parts = [];
        ProjectCode.PartProjects(m_project.Directory, m_project.Settings, HostRole.Editor, parts);
        if (parts.Count == 0)
        {
            context.SetStatus("The project has no code of its own to reload.");
            return;
        }

        EditorProject project = m_project;
        int generation = m_codeGeneration;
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
                if ((generation == m_codeGeneration) && (build != null))
                {
                    ReplaceProjectCode(project, context, parts, build);
                }
            },
            context.BuildLane);
    }

    /// A rebuild, built: the old code out and the new in. The project's own packages unload first
    /// (the loader reverses what they registered), then the code, and its context must be GONE:
    /// one still held means something keeps a type of the old code, and the new code's types would
    /// live beside the old ones under the same names. Then the project reopens instead, which
    /// lets go of everything, and says why.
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
            return;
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
                return;
            }

            project.RelinkPluginContent(new ContentChanges());
            m_services.OnPluginsChanged?.Invoke();
        }

        if (!UnloadGameBehaviors())
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: the old code is still held, so the project reopens to load the new");
            string directory = project.Directory;
            Close();
            _ = Open(directory);
            return;
        }

        ProjectCodeBuilt(project, context, parts, build);
        GlobalLogger.Log(LogLevel.Information, $"Editor: the project's code reloaded");
    }

    /// The project's code, built: loaded, its packages enabled beside the open's plugins, their
    /// content and data laid in, the open pages refreshed so what they show resolves against it,
    /// and the cook let go.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Editor only: a project's code is loaded at run time by design, and the "
            + "editor is never trimmed or compiled ahead of time.")]
    private void ProjectCodeBuilt(EditorProject project, EditorContext context,
        List<string> parts, BehaviorBuildResult build)
    {
        m_gameBehaviors = BehaviorProjectHost.LoadBuilt(parts, build, BehaviorRegistry.Shared,
            out string fault);
        if (m_gameBehaviors != null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: game behaviours: {m_gameBehaviors.Names.Count} class(es) registered");
            EnableOwnPackages(project, context);
            RefreshOpenPages(context);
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
