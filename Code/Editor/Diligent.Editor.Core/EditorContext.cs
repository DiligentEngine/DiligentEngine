using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Project;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.Runtime;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core;

/// A claimant's look at an OpenAsset before it routes to a page; true when it took it.
public delegate bool OpenAssetInterceptor(Instance instance);

/// Fired by the import flow AFTER the importer returned; `options` is the dialog edited options,
/// null when none.
public delegate void ImportListener(Instance instance, ImportOptions? options);

/// Follows a reference of one kind: `open` is a double click, which opens what a click only selects
/// (an asset's page).
public delegate void LogReferenceHandler(LogReference reference, bool open);

/// The central service object handed to every page, panel and plugin. Holds the open project, the
/// registries, the open pages and the active one, the global asset selection, the status sink, and
/// the seams the application and the subsystem editors wire. The per subsystem editor modules
/// register their factories here from their RegisterEditor; the statically assembled editor
/// executable calls those entry points.
///
/// Everything the app owns is BORROWED here: the project, the task pool's consumers, the thumbnails,
/// the resources, the settings stores. The hooks are delegates the app assigns.
public sealed class EditorContext : IAssetEditSink
{
    private readonly List<EditorSettingsContribution> m_settingsContributions = [];
    private readonly List<Action<McpServer>> m_mcpToolContributions = [];
    private readonly List<byte> m_clipboard = [];
    private readonly List<Guid> m_favorites = [];
    private readonly List<ImportListener> m_importListeners = [];
    private readonly List<EditorPage> m_pages = [];
    private readonly List<InterceptorEntry> m_openInterceptors = [];
    private readonly List<ThumbnailEntry> m_thumbnailListeners = [];
    private readonly List<PendingAssetEdit> m_pendingAssetEdits = [];
    private readonly List<ScriptBreakpoint> m_breakpoints = [];
    private readonly Dictionary<string, LogReferenceHandler> m_logHandlers =
        new Dictionary<string, LogReferenceHandler>(StringComparer.Ordinal);

    private string m_clipboardKind = string.Empty;
    private EditorPage? m_activePage;

    /// Also numbers the thumbnail listeners.
    private ulong m_nextInterceptorId;

    private ulong m_executionPointVersion;

    public EditorContext()
    {
        // The editor's long work off the frame: the workers start with the first task.
        Tasks = new TaskPool(TaskPool.DefaultWorkerCount);

        // The lane that changes the project, one task at a time so nothing races the content
        // databases: imports' reads and writes, project operations, export. The cook gates its own
        // changes on it being idle.
        BuildLane = Tasks.CreateLane("Build");

        // Short side work that must never wait behind the build lane (thumbnails, a font page's
        // bake), one at a time.
        LightLane = Tasks.CreateLane("Light");

        // The cook's sweeps of Sources/ and Content/ for changes made outside, one at a time, never
        // waiting behind the build lane or a batch of thumbnails.
        WatchLane = Tasks.CreateLane("Watch");

        // The nullary action calls (the menu bar, a chord, the MCP bridge) run over the active page;
        // a page's own toolbar names its page instead.
        Actions.ActiveSubject = () => m_activePage;
    }

    // ---- events and seams the app or a plugin wires ----

    /// The open pages list or the active page changed.
    public Action? OnPagesChanged { get; set; }

    /// Fired after the project settings are SAVED, the settings dialog invoking it through
    /// NotifyProjectSettingsChanged, so session state derived from them re-applies without a reopen.
    public Action? OnProjectSettingsChanged { get; set; }

    /// A request for an incremental cook, wired by the app to its cook service. A page calls
    /// RequestCook after saving a builder backed asset so the product refreshes.
    public Action<bool>? OnCookRequested { get; set; }

    /// Whether a cook is running, wired by the app; a page that must not start against a half
    /// written cooked database polls it and defers. Unwired is never busy.
    public Func<bool>? CookBusy { get; set; }

    /// Whether an asset waits for the cook to make its product: it has a source the cook builds and
    /// no product, and no cook is running (one that failed is not waiting; it stays missing). Wired
    /// by the app to the project and its cook; unwired, nothing waits.
    public Func<Guid, bool>? AwaitsCook { get; set; }

    /// Cook these assets and what they need, wired by the app to its cook service, for a view that
    /// shows them before the project was cooked (a scene's thumbnail).
    public Action<IReadOnlyList<Guid>>? OnCookRequestedFor { get; set; }

    /// The source asset types a resource reference to `product` takes, a picker's filter: wired by
    /// the app from its builders and the engine composition. Unwired (headless hosts, tests), a
    /// reference row keeps the list it was generated with.
    public Action<Type, List<Type>>? SourceAssetTypesOf { get; set; }

    /// Transient status bar text.
    public Action<string>? OnStatus { get; set; }

    /// A transient user facing notification, a toast. Unwired falls back to the status bar, so a page
    /// can Notify unconditionally.
    public Action<NoticeKind, string>? OnNotice { get; set; }

    /// Opens the asset with this guid for editing: the app maps it to the instance and the SAME page
    /// path a browser double click takes.
    public Action<Guid>? OpenAsset { get; set; }

    /// Opens a code file (a path on disk) at a 1-based line and column (0: the start) where the
    /// user's Code Editor preference says: an outside editor, or the built-in page. An empty file
    /// opens the project's Code/ folder. Wired by the app; may be unset.
    public Action<string, uint, uint>? OpenCode { get; set; }

    /// Reveals the asset with this guid in the asset browser.
    public Action<Guid>? RevealAsset { get; set; }

    /// Fired on every favorite toggle; the app persists to the project's Editor/ state.
    public Action? OnFavoritesChanged { get; set; }

    /// The app's persist hook for the project editor settings.
    public Action? OnProjectEditorSettingsSaveRequested { get; set; }

    /// Fired on every breakpoint toggle: the gutter repaints, a live run re-applies.
    public Action? OnBreakpointsChanged { get; set; }

    /// The play in editor seam: makes the Game page. `newInstance` false reuses the app's primary
    /// application run; true spins up an additional one. `pieId` names the tab, the same id its dock
    /// panel persists under and the PIE tools address it by (`game-page`, then `game-page-1`, ...).
    /// Registered by the scene editor plugin; unset, the Game menu item notifies.
    public Func<bool, string, EditorPage?>? GamePageFactory { get; set; }

    /// The export seam: transcodes a scene or prefab instance's TEXT stream to the binary wire for
    /// staging. Registered by the scene editor plugin; false for a non scene instance or on failure,
    /// and the exporter then stages the source verbatim. MAIN THREAD only.
    public Func<Instance, List<byte>, bool>? SceneStreamStager { get; set; }

    /// The export reachability seam: the assets a scene or prefab references, its component resource
    /// Refs into `outResources` and its nested prefab instance ids into `outPrefabs`. Registered by
    /// the scene editor plugin. MAIN THREAD only, which is why the editor pre-scans on the main
    /// thread and hands the set to the background job.
    public Func<Instance, ContentDatabase, List<Guid>, List<Guid>, bool>? SceneRefScanner
    {
        get;
        set;
    }

    /// The debugger's value lookup for hover inspection: an identifier's display text,
    /// "value : Type", or empty when unavailable. Installed by the Game page for the run.
    public Func<string, string>? ScriptValueProbe { get; set; }

    /// Raises a page's panel so the user (and its viewport) can see it: the app wires this to its
    /// dock, since the context owns no panels. Null in a headless context.
    public Action<EditorPage>? OnRevealPage { get; set; }

    /// The process's plugin host, which enabled the project's plugins; null where none does. Project
    /// Settings reports each entry against it and edits the settings it holds. BORROWED: the
    /// application owns it.
    public PluginHost? Plugins { get; set; }

    /// The export hooks the project's plugins added, which the editor's exports run; null while no
    /// project is open. BORROWED: the session's.
    public ExportPluginServices? ExportHooks { get; set; }

    // ---- project and services ----

    public EditorProject? Project { get; private set; }

    /// The build lane of Tasks: the project's changes, one at a time.
    public TaskLane BuildLane { get; }

    /// The light lane of Tasks: side work, one at a time, never behind the build lane.
    public TaskLane LightLane { get; }

    /// The watch lane of Tasks: the cook's sweeps for outside changes, one at a time.
    public TaskLane WatchLane { get; }

    /// The app's thumbnail service, borrowed; null in a headless context.
    public ThumbnailService? Thumbnails { get; set; }

    /// The runtime products over the project's cooked database and its authored records
    /// (EditorProject.ResourceDb), owned by the application and made at project open; pages resolve
    /// scene refs and the pickers bind through it.
    public ResourceManager? Resources { get; set; }

    /// The behaviour classes the game's code registers, described: what an inspector shows of a
    /// behaviour and the MCP tools check a class against. The process's registry, which the
    /// editor loads the game's code into; a test hands over its own.
    public Diligent.Behavior.Resource.BehaviorClassCatalog Behaviors { get; set; } =
        Diligent.Behavior.Resource.BehaviorClassCatalog.Shared;

    /// The importers, OS file to Sources/ plus a typed asset instance; registered by the executable.
    public ImporterRegistry Importers { get; } = new ImporterRegistry();

    /// The PER PROJECT editor state store, &lt;project&gt;/Editor/: the dock layout, favorites, open
    /// pages, per page preferences. Borrowed for the lifetime of the open project. Pages mutate their
    /// section then RequestProjectEditorSettingsSave.
    public SettingsStore? ProjectEditorSettings { get; set; }

    /// The PER USER editor settings store. Borrowed; domains keep their OWN typed sections in it, the
    /// app never learning their shapes.
    public SettingsStore? UserEditorSettings { get; set; }

    /// The recognizers that find references in a log line's text: the application adds the engine's
    /// for the open project; a plugin or a language adds its own.
    public LogReferenceRecognizers LogRecognizers { get; } = new LogReferenceRecognizers();

    // ---- registries ----

    public EditorPageRegistry Pages { get; } = new EditorPageRegistry();

    /// The import window's previews, by asset type: a domain registers one beside its page.
    public ImportPreviewRegistry ImportPreviews { get; } = new ImportPreviewRegistry();

    /// The editor's long work off the frame: the import previews' reads, cooks, imports, exports.
    /// The host pumps it each frame, which runs the completions.
    public TaskPool Tasks { get; }

    /// File &gt; New's creators, every pipeline domain's (PipelineRegistration.RegisterAllCreators
    /// fills it); the host runs one and does what follows a creation.
    public AssetCreatorRegistry Creators { get; } = new AssetCreatorRegistry();

    /// The editor's actions (see EditorActions): registered in the composition roots, every surface
    /// built from them, executed through them. Edit &gt; Undo and Redo are the edit.undo and edit.redo
    /// actions over the subject page's own stack.
    public EditorActionRegistry Actions { get; } = new EditorActionRegistry();

    /// The global asset selection, the browser's and the pickers'. Entity selection is per scene
    /// page.
    public Selection<Instance> AssetSelection { get; } = new Selection<Instance>();

    public IReadOnlyList<EditorSettingsContribution> EditorSettingsContributions =>
        m_settingsContributions;

    public int McpToolContributionCount => m_mcpToolContributions.Count;

    public int ThumbnailListenerCount => m_thumbnailListeners.Count;

    public IReadOnlyList<EditorPage> OpenPages => m_pages;

    public EditorPage? ActivePage => m_activePage;

    public IReadOnlyList<Guid> Favorites => m_favorites;

    public string ClipboardKind => m_clipboardKind;

    public IReadOnlyList<ScriptBreakpoint> Breakpoints => m_breakpoints;

    public ScriptExecutionPoint ScriptExecution { get; } = new ScriptExecutionPoint();

    /// Stamped on every set and clear so a consumer polls cheaply per frame.
    public ulong ScriptExecutionVersion => m_executionPointVersion;

    public bool IsCookBusy => (CookBusy != null) && CookBusy();

    /// Whether the project's code is building or going in, wired by the session; a Play waits for
    /// it, as for the cook, so the game runs the code just written. Unwired is never busy.
    public Func<bool>? CodeBusy { get; set; }

    public bool IsCodeBusy => (CodeBusy != null) && CodeBusy();

    /// The app owns the project; the context borrows it. Null is no project open.
    public void SetProject(EditorProject? project)
    {
        Project = project;
        AssetSelection.Clear();
    }

    /// Sets the handler for `kind`, replacing any before it; null removes it.
    public void SetLogReferenceHandler(string kind, LogReferenceHandler? handler)
    {
        _ = m_logHandlers.Remove(kind);
        if (handler != null)
        {
            m_logHandlers[kind] = handler;
        }
    }

    /// Whether a handler follows `reference`'s kind (one without shows as text).
    public bool CanFollow(LogReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return m_logHandlers.ContainsKey(reference.Kind);
    }

    /// Follows `reference` by its kind's handler; false when its kind has none.
    public bool FollowLogReference(LogReference reference, bool open)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!m_logHandlers.TryGetValue(reference.Kind, out LogReferenceHandler? handler))
        {
            return false;
        }

        handler(reference, open);
        return true;
    }

    public void RequestProjectEditorSettingsSave() => OnProjectEditorSettingsSaveRequested?.Invoke();

    public void NotifyProjectSettingsChanged() => OnProjectSettingsChanged?.Invoke();

    public void RequestCook(bool rebuild = false) => OnCookRequested?.Invoke(rebuild);

    public bool WaitsForCook(Guid id) => (AwaitsCook != null) && AwaitsCook(id);

    public void RequestCookFor(IReadOnlyList<Guid> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        if ((OnCookRequestedFor != null) && (roots.Count > 0))
        {
            OnCookRequestedFor(roots);
        }
    }

    public void RegisterEditorSettingsContribution(EditorSettingsContribution contribution) =>
        m_settingsContributions.Add(contribution);

    /// Removes a category's preferences (the plugin that added them unloading).
    public void RemoveEditorSettingsContribution(string category)
    {
        for (int i = m_settingsContributions.Count - 1; i >= 0; i--)
        {
            if (m_settingsContributions[i].Category == category)
            {
                m_settingsContributions.RemoveAt(i);
            }
        }
    }

    /// Domain contributed MCP tools: a domain's RegisterEditor (the scene editor, ...) registers what
    /// only IT can serve over the live editor (the selection, simulate); the MCP host applies every
    /// contribution to its server when it starts. Registered at boot, before any host exists, like
    /// the settings contributions.
    public void RegisterMcpToolContribution(Action<McpServer> contribution) =>
        m_mcpToolContributions.Add(contribution);

    /// Applies every contribution, in registration order, to a host's server.
    public void ApplyMcpToolContributions(McpServer server)
    {
        foreach (Action<McpServer> contribution in m_mcpToolContributions)
        {
            contribution(server);
        }
    }

    // ---- pending asset edits: a viewport tool edits a cooked product live and registers the
    // closure persisting it back to its SOURCE, for the page whose history holds the edit's undo;
    // that page's save (SavePage) drains them, its Discard (DiscardPage) or its close without saving
    // drops them ----

    /// The last edit per page and asset wins. A nil id, a null closure (an in memory asset with no
    /// source) or no owner registers nothing.
    public void RegisterAssetEdit(EditorCommandStack owner, Guid assetId, AssetEditPersist persist)
    {
        if ((owner == null) || (assetId == Guid.Empty) || (persist == null))
        {
            return;
        }

        foreach (PendingAssetEdit edit in m_pendingAssetEdits)
        {
            if (ReferenceEquals(edit.Owner, owner) && (edit.Id == assetId))
            {
                edit.Persist = persist;
                return;
            }
        }

        m_pendingAssetEdits.Add(new PendingAssetEdit(owner, assetId, persist));
    }

    /// Whether the page whose history is `owner` has edits waiting for its save.
    public bool HasPendingAssetEdits(EditorCommandStack owner)
    {
        foreach (PendingAssetEdit edit in m_pendingAssetEdits)
        {
            if (ReferenceEquals(edit.Owner, owner))
            {
                return true;
            }
        }

        return false;
    }

    /// Runs and clears the pending edits of the page whose history is `owner`, persisting through
    /// `db`; requests a recook when any succeeded. The first failure is reported, every edit still
    /// attempted.
    public Result DrainAssetEdits(ContentDatabase db, EditorCommandStack owner)
    {
        // Taken out first: a persist may register again (it should not, but the list must not move
        // under the loop).
        List<PendingAssetEdit> pending = [];
        TakeAssetEdits(owner, pending);
        if (pending.Count == 0)
        {
            return Result.Ok;
        }

        Result result = Result.Ok;
        bool anyOk = false;
        foreach (PendingAssetEdit edit in pending)
        {
            Result outcome = edit.Persist(db);
            if (outcome.IsOk)
            {
                anyOk = true;
            }
            else if (result.IsOk)
            {
                result = outcome;
            }
        }

        if (anyOk)
        {
            RequestCook(false);
        }

        return result;
    }

    /// Drops the pending edits of the page whose history is `owner`, unwritten. The live products
    /// they changed are built again from what was cooked, so no page shows an edit its file does not
    /// hold.
    public void DropAssetEdits(EditorCommandStack owner)
    {
        List<PendingAssetEdit> dropped = [];
        TakeAssetEdits(owner, dropped);

        // The edit is in the live product, which every page showing it shares: build it again from
        // what was cooked, which is what the file held at its last save.
        if (Resources != null)
        {
            foreach (PendingAssetEdit edit in dropped)
            {
                Resources.Reload(edit.Id);
            }
        }
    }

    // ---- notices ----

    public void SetStatus(string text) => OnStatus?.Invoke(text);

    /// An asset's display name for a reference row: its name, "(none)" for nil, and "(missing)" for
    /// an id the open project does not have (a dangling reference).
    public string AssetNameFor(Guid id)
    {
        if (id == Guid.Empty)
        {
            return "(none)";
        }

        Instance? instance = Project?.SourceDb.GetInstance(id);
        return (instance != null) ? instance.Name : "(missing)";
    }

    /// An error or a warning ALWAYS reaches the log too: a toast is transient, and a failure a user
    /// reports from memory must be reconstructable from the log.
    public void Notify(NoticeKind kind, string message)
    {
        if (kind == NoticeKind.Error)
        {
            GlobalLogger.Log(LogLevel.Error, $"Editor: {message}");
        }
        else if (kind == NoticeKind.Warning)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Editor: {message}");
        }

        if (OnNotice != null)
        {
            OnNotice(kind, message);
        }
        else
        {
            SetStatus(message);
        }
    }

    // ---- asset open interception: a claimant, the scene page for animation clips into its animation
    // bar say, sees an OpenAsset BEFORE it routes to a page; newest first ----

    /// Remove with the returned id when the claimant dies.
    public ulong AddOpenAssetInterceptor(OpenAssetInterceptor interceptor)
    {
        ulong id = ++m_nextInterceptorId;
        m_openInterceptors.Add(new InterceptorEntry(id, interceptor));
        return id;
    }

    public void RemoveOpenAssetInterceptor(ulong id)
    {
        for (int i = 0; i < m_openInterceptors.Count; i++)
        {
            if (m_openInterceptors[i].Id == id)
            {
                m_openInterceptors.RemoveAt(i);
                return;
            }
        }
    }

    public bool TryInterceptOpenAsset(Instance instance)
    {
        for (int i = m_openInterceptors.Count - 1; i >= 0; i--)
        {
            if (m_openInterceptors[i].Fn(instance))
            {
                return true;
            }
        }

        return false;
    }

    // ---- thumbnail readiness: the thumbnail service only queues a missing thumbnail, so a view
    // showing one (the asset picker, the assets browser) hears here when it lands ----

    /// Remove with the returned id when the listener goes.
    public ulong AddThumbnailListener(Action<Guid> listener)
    {
        ulong id = ++m_nextInterceptorId;
        m_thumbnailListeners.Add(new ThumbnailEntry(id, listener));
        return id;
    }

    public void RemoveThumbnailListener(ulong id)
    {
        for (int i = 0; i < m_thumbnailListeners.Count; i++)
        {
            if (m_thumbnailListeners[i].Id == id)
            {
                m_thumbnailListeners.RemoveAt(i);
                return;
            }
        }
    }

    /// A thumbnail finished: every listener hears its asset's id.
    public void NotifyThumbnailReady(Guid id)
    {
        foreach (ThumbnailEntry entry in m_thumbnailListeners)
        {
            entry.Fn(id);
        }
    }

    // ---- favorites: pinned instances the browser and the pickers surface first ----

    public bool IsFavorite(Guid id) => m_favorites.Contains(id);

    public void ToggleFavorite(Guid id)
    {
        if (!m_favorites.Remove(id))
        {
            m_favorites.Add(id);
        }

        OnFavoritesChanged?.Invoke();
    }

    public void SetFavorites(IReadOnlyList<Guid> favorites)
    {
        ArgumentNullException.ThrowIfNull(favorites);
        m_favorites.Clear();
        m_favorites.AddRange(favorites);
    }

    // ---- the editor clipboard, one typed slot across pages: entity subtrees, components. `kind`
    // says what the bytes are; a consumer checks it before parsing ----

    public void SetClipboard(string kind, ReadOnlySpan<byte> data)
    {
        m_clipboardKind = kind;
        m_clipboard.Clear();
        m_clipboard.AddRange(data);
    }

    /// SetClipboard for a copy the USER asked for: a toast says what was copied.
    public void CopyToEditorClipboard(string kind, ReadOnlySpan<byte> data, string what)
    {
        SetClipboard(kind, data);
        Notify(NoticeKind.Success, $"Copied {what}");
    }

    /// Puts text on the OS clipboard and says so: every copy the user asks for announces itself,
    /// "Copied &lt;what&gt;", so they know it took. No clipboard (a headless view) is a warning instead;
    /// the GUI's clipboard takes text without a verdict. `clipboard` may be null.
    public bool CopyText(GUI.IClipboard? clipboard, string text, string what)
    {
        if (clipboard == null)
        {
            Notify(NoticeKind.Warning, $"Could not copy {what} to the clipboard");
            return false;
        }

        clipboard.SetText(text);
        Notify(NoticeKind.Success, $"Copied {what}");
        return true;
    }

    /// The bytes when the slot holds `kind`, else empty.
    public ReadOnlySpan<byte> ClipboardData(string kind) =>
        (m_clipboardKind == kind) ? System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(m_clipboard) : [];

    // ---- open pages ----

    /// Opens, or focuses, a page editing `instance`: an existing page for the instance is activated;
    /// otherwise the registry's nearest type factory creates one. Null when no factory matches or the
    /// instance's type is not one the registry can resolve.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches EditorPageRegistry.FindFactory and EditorPageRegistry.FindFactoryKey, which reflect; see open question 6.")]
    public EditorPage? OpenPage(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        foreach (EditorPage open in m_pages)
        {
            if (open.InstanceId == instance.Id)
            {
                SetActivePage(open);
                return open;
            }
        }

        IEditorPageFactory? factory = Pages.FindFactory(instance.TypeName);
        EditorPage? page = factory?.CreatePage(this, instance);
        if (page == null)
        {
            return null;
        }

        page.InstanceId = instance.Id;
        page.FactoryKey = Pages.FindFactoryKey(instance.TypeName);
        m_pages.Add(page);
        m_activePage = page;
        NotifyPagesChanged();
        return page;
    }

    /// Adopts an instance LESS page, the Game tab: the same active page flow as OpenPage, the caller
    /// having constructed it.
    public EditorPage? AdoptPage(EditorPage? page)
    {
        if (page == null)
        {
            return null;
        }

        m_pages.Add(page);
        m_activePage = page;
        NotifyPagesChanged();
        return page;
    }

    /// Closes a page; the caller save prompts a dirty one first.
    public void ClosePage(EditorPage page)
    {
        for (int i = 0; i < m_pages.Count; i++)
        {
            if (m_pages[i] != page)
            {
                continue;
            }

            // A page closed with edits unsaved: what its tools edited live goes with them.
            DropAssetEdits(page.Commands);
            if (m_activePage == page)
            {
                m_activePage = (m_pages.Count > 1)
                    ? m_pages[(i + 1 < m_pages.Count) ? i + 1 : i - 1]
                    : null;
            }

            m_pages.RemoveAt(i);
            NotifyPagesChanged();
            return;
        }
    }

    /// Closes every open page the factory `key` made (logging one with unsaved edits), then removes
    /// the factory from the page registry: a plugin's Editor part calls it as it unloads, so no page
    /// is left running its code. Its type then opens through the next nearest factory.
    public void RemovePageFactory(ulong key)
    {
        if (key == 0)
        {
            return;
        }

        for (int i = m_pages.Count; i > 0; i--)
        {
            EditorPage page = m_pages[i - 1];
            if (page.FactoryKey != key)
            {
                continue;
            }

            if (page.IsDirty)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Editor: page '{page.Title}' closed with unsaved edits: the plugin that edits it was unloaded");
            }

            ClosePage(page);
        }

        _ = Pages.Unregister(key);
    }

    /// The source asset changed OUTSIDE its page (an apply to prefab, a regenerated model prefab or
    /// scene, an agent's write over MCP): its loaded resource, an authored record's
    /// (ReloadAuthoredResource), reads it again, and every open page editing it is told
    /// (EditorPage.OnAssetExternallyModified) and refreshes by its own rule. Returns how many pages
    /// were told.
    public int NotifyAssetExternallyModified(Guid assetId)
    {
        ReloadAuthoredResource(assetId);
        int told = 0;
        foreach (EditorPage page in m_pages)
        {
            if (page.InstanceId == assetId)
            {
                // Modified is there: a deleted asset came back.
                page.ForgetAssetDeleted();
                page.OnAssetExternallyModified();
                told++;
            }
        }

        return told;
    }

    /// The source asset's file went OUTSIDE the editor (a pull, another tool) and the source database
    /// let its record go: every open page editing it is told (EditorPage.OnAssetDeleted) and stays
    /// open, marked unsaved, so its content can be saved again, which writes the file back where it
    /// was (SavePage); the asset's thumbnail goes, and the asset selection lets the record go.
    /// `recordPath` ("group/name") and `typeName` are where it lived and what it was; `former` is the
    /// record the database dropped, compared and never read (null: none held). The loaded resource of
    /// an authored record (a prefab) is evicted, so a spawn of it is refused rather than served from
    /// memory, and a held reference reads unbound until the record comes back. Returns how many pages
    /// were told.
    public int NotifyAssetDeleted(Guid assetId, string recordPath, string typeName,
        Instance? former = null)
    {
        if ((Resources != null) && Resources.ReadsAuthoredRecord(typeName))
        {
            Resources.Evict(assetId);
        }

        Thumbnails?.Invalidate(assetId);
        if (former != null)
        {
            AssetSelection.Remove(former);
        }

        int told = 0;
        foreach (EditorPage page in m_pages)
        {
            if (page.InstanceId != assetId)
            {
                continue;
            }

            page.NoteAssetDeleted(recordPath, typeName);
            page.MarkDirty();
            page.OnAssetDeleted();
            Notify(NoticeKind.Warning,
                $"'{page.Title}' was deleted on disk. It stays open; saving it writes it back.");
            told++;
        }

        return told;
    }

    /// The loaded resource of an authored record (a prefab) reads its record again, after a write to
    /// it: a page's own save, or a change from outside. Its handle is rebuilt in place, so what holds
    /// it sees the new content, and one that was evicted comes back. Only an authored record's: a
    /// cooked product is reloaded when its cook finishes, and until then its product has not changed.
    /// Nothing without a resource manager or a loaded handle.
    public void ReloadAuthoredResource(Guid assetId)
    {
        if ((Resources == null) || (Resources.FindHandle(assetId) == null))
        {
            return;
        }

        Instance? record = Resources.Database.GetInstance(assetId);
        if ((record != null) && Resources.ReadsAuthoredRecord(record.TypeName))
        {
            Resources.Reload(assetId);
        }
    }

    /// What the Content/ watcher found changed outside the editor, the source database brought in
    /// line already (EditorCookService.OnContentChanged): each record changed or added has its
    /// thumbnail dropped and its open pages told (NotifyAssetExternallyModified: they reload, or warn
    /// with unsaved edits); each removed one goes through NotifyAssetDeleted. A record is told once.
    public void ApplyContentChanges(ContentChanges changes,
        IReadOnlyList<ContentWatcher.RemovedRecord> removed)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(removed);
        foreach (Guid id in changes.Changed)
        {
            if (changes.Removed.Contains(id) || changes.Added.Contains(id))
            {
                continue;
            }

            Thumbnails?.Invalidate(id);
            _ = NotifyAssetExternallyModified(id);
        }

        foreach (Guid id in changes.Added)
        {
            Thumbnails?.Invalidate(id);
            _ = NotifyAssetExternallyModified(id);
        }

        foreach (ContentWatcher.RemovedRecord record in removed)
        {
            _ = NotifyAssetDeleted(record.Id, record.Path, record.TypeName, record.Former);
        }
    }

    /// Saves `page` (Save), first putting back the record of an asset whose file went outside the
    /// editor (EditorPage.IsAssetDeleted): at its old place, with its identity and type, so what
    /// referred to it does again; the save writes its file. A save that fails takes the record out
    /// again. Refused, said, when another asset has taken the place: Save As keeps the content. What
    /// the page's tools edited live in other assets (a terrain's heights) is written after its own
    /// file, whether or not that was.
    public Result SavePage(EditorPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Result saved = SavePageItself(page);
        if ((Project == null) || !HasPendingAssetEdits(page.Commands))
        {
            return saved;
        }

        Result persisted = DrainAssetEdits(Project.SourceDb, page.Commands);
        if (persisted.IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: '{page.Title}': writing what its tools edited in other assets failed");
        }

        return saved.IsOk ? persisted : saved;
    }

    /// Puts `page` back to its last save (EditorPage.DiscardChanges) and drops the live asset edits
    /// it made since. False, with everything kept, when the page could not.
    public bool DiscardPage(EditorPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.DiscardChanges())
        {
            return false;
        }

        DropAssetEdits(page.Commands);
        return true;
    }

    /// Makes `page` the active page AND brings its panel to front. SetActivePage alone does not raise
    /// a background dock tab, and a hidden page's viewport never renders. Null clears the active page
    /// and raises nothing.
    public void RevealPage(EditorPage? page)
    {
        SetActivePage(page);
        if (page != null)
        {
            OnRevealPage?.Invoke(page);
        }
    }

    public void SetActivePage(EditorPage? page)
    {
        if (m_activePage == page)
        {
            return;
        }

        m_activePage = page;
        NotifyPagesChanged();
    }

    // ---- import notifications: a step above the importer's layer, model to prefab say ----

    public void AddImportListener(ImportListener listener) => m_importListeners.Add(listener);

    public void NotifyImported(Instance instance, ImportOptions? options)
    {
        foreach (ImportListener listener in m_importListeners)
        {
            listener(instance, options);
        }
    }

    // ---- behaviour breakpoints and the execution point ----

    public void ToggleBreakpoint(string file, int line)
    {
        for (int i = 0; i < m_breakpoints.Count; i++)
        {
            if ((m_breakpoints[i].Line == line) && (m_breakpoints[i].File == file))
            {
                m_breakpoints.RemoveAt(i);
                OnBreakpointsChanged?.Invoke();
                return;
            }
        }

        m_breakpoints.Add(new ScriptBreakpoint(file, line));
        OnBreakpointsChanged?.Invoke();
    }

    public bool HasBreakpoint(string file, int line)
    {
        foreach (ScriptBreakpoint breakpoint in m_breakpoints)
        {
            if ((breakpoint.Line == line) && (breakpoint.File == file))
            {
                return true;
            }
        }

        return false;
    }

    public void SetScriptExecutionPoint(string file, int line)
    {
        ScriptExecution.File = file;
        ScriptExecution.Line = line;
        ScriptExecution.Active = true;
        m_executionPointVersion++;
    }

    public void ClearScriptExecutionPoint()
    {
        if (!ScriptExecution.Active)
        {
            return;
        }

        ScriptExecution.Active = false;
        m_executionPointVersion++;
    }

    /// SavePage's write of the page's own file.
    private Result SavePageItself(EditorPage page)
    {
        if (!page.IsAssetDeleted || (Project == null))
        {
            return page.Save();
        }

        ContentDatabase db = Project.SourceDb;
        if (db.GetInstance(page.InstanceId) != null)
        {
            // Back on disk already.
            page.ForgetAssetDeleted();
            return page.Save();
        }

        string path = page.DeletedRecordPath;
        Group group = db.RootGroup;
        string name = path;
        int slash = path.LastIndexOf('/');
        if (slash >= 0)
        {
            foreach (string part in path[..slash].Split('/'))
            {
                if (part.Length > 0)
                {
                    group = group.CreateGroup(part);
                }
            }

            name = path[(slash + 1)..];
        }

        if (group.GetInstance(name) != null)
        {
            Notify(NoticeKind.Warning,
                $"'{page.Title}' was deleted on disk and another asset is at '{path}' now: Save As keeps it.");
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        Instance? restored = group.CreateInstanceWithId(page.InstanceId, name,
            page.DeletedTypeName);
        if (restored == null)
        {
            // The group would not take the record back: the same answer as a place already taken.
            Notify(NoticeKind.Warning,
                $"'{page.Title}' was deleted on disk and its record could not be put back at '{path}': Save As keeps it.");
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        Result saved = page.Save();
        if (saved.IsError)
        {
            _ = db.DeleteInstance(restored.Id);
            return saved;
        }

        page.ForgetAssetDeleted();
        return saved;
    }

    /// The pending edits of the page whose history is `owner`, taken out of the list into
    /// `outEdits`.
    private void TakeAssetEdits(EditorCommandStack owner, List<PendingAssetEdit> outEdits)
    {
        for (int i = 0; i < m_pendingAssetEdits.Count;)
        {
            if (ReferenceEquals(m_pendingAssetEdits[i].Owner, owner))
            {
                outEdits.Add(m_pendingAssetEdits[i]);
                m_pendingAssetEdits.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
    }

    private void NotifyPagesChanged() => OnPagesChanged?.Invoke();

    private sealed class InterceptorEntry
    {
        public InterceptorEntry(ulong id, OpenAssetInterceptor fn)
        {
            Id = id;
            Fn = fn;
        }

        public ulong Id { get; }

        public OpenAssetInterceptor Fn { get; }
    }

    private sealed class ThumbnailEntry
    {
        public ThumbnailEntry(ulong id, Action<Guid> fn)
        {
            Id = id;
            Fn = fn;
        }

        public ulong Id { get; }

        public Action<Guid> Fn { get; }
    }

    private sealed class PendingAssetEdit
    {
        public PendingAssetEdit(EditorCommandStack owner, Guid id, AssetEditPersist persist)
        {
            Owner = owner;
            Id = id;
            Persist = persist;
        }

        /// The history of the page the edit belongs to: compared by reference only, never read (the
        /// page may be gone when its edits are dropped).
        public EditorCommandStack Owner { get; }

        public Guid Id { get; }

        public AssetEditPersist Persist { get; set; }
    }
}
