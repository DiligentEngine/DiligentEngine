using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.VFS;

namespace Diligent.Editor.Project;

/// What the most recent cook did: the plan's split (Planned is the dirty items, UpToDate,
/// Unbuildable, Unreadable) and the build's counts. Valid when OnCookFinished fires, until the next
/// cook finishes: the app's result toast and the MCP asset_cook read it.
public struct CookSummary
{
    public int Planned;

    public int Cooked;

    public int Failed;

    /// Not built, no fault of their own: their plugin is not loaded.
    public int Skipped;

    public int OrphansSwept;

    public int UpToDate;

    public int Unbuildable;

    /// Sources with a builder that did not read: never cooked.
    public int Unreadable;
}

/// The in editor face of the cook driver. Owns the project's sources and .cache mounts and a
/// CookDriver over the project databases, and runs cooks on a BACKGROUND thread, one at a time, the
/// build lock: the UI stays live, progress lines queue under a lock and drain on the main thread
/// from Update.
///
/// Three phases, so the UI never stalls AND nothing races: the plan on the worker, which only READS
/// the databases while their structure is frozen (every main thread structural mutation gates
/// through RunWhenIdle); PrepareProducts on the MAIN thread, the only phase that mutates the cooked
/// database, which main thread resource loads read at any time; then the builds on the worker over
/// snapshotted references.
///
/// The service also watches Sources/ through the native mount's stat sweep, polled every couple of
/// seconds from Update and when the window regains focus: an external edit queues an incremental
/// cook. And Content/, through a ContentWatcher polled about once a second and when the window
/// regains focus: a record changed, added or deleted outside the editor is taken into the source
/// database and reported (OnContentChanged), an asset that cooks cooked again. Both sweeps walk
/// every file, so with a task pool (SetTasks) they run on its lane and what they found is acted on
/// in the pool's completions, on the main thread; without one they run in Update. After every cook
/// LastCookedProducts lists the rebuilt guids for the application to hot reload.
///
/// The v1 hazard: editing a source asset WHILE a cook runs races the driver's reads; the UI
/// disables the cook triggers during a cook but does not lock edits.
///
/// THE WORKER IS A TASK, not a thread object the service owns and deletes: `JoinWorker` waits on it
/// and drops it. The flags it hands back are still `Interlocked`, because what they guard is the
/// same hand off between two threads that the Beef's were.
public sealed class EditorCookService : IDisposable
{
    private const double WatchPollSeconds = 2.0;

    /// Content/ is looked at more often than Sources/: what changes there is what open pages show.
    private const double ContentPollSeconds = 1.0;

    private readonly object m_queueLock = new object();
    private readonly List<string> m_queue = [];

    /// Worker written under the queue lock; the main thread copies at the finish.
    private readonly List<Guid> m_lastCooked = [];
    private readonly List<Guid> m_lastCookedMain = [];

    /// Main thread deferred mutations.
    private readonly List<Action> m_idleQueue = [];

    /// The merged scoped requests that arrived mid cook.
    private readonly List<Guid> m_pendingRoots = [];

    private readonly List<Guid> m_planRoots = [];

    /// Seen changed, waiting for no reader to have the databases.
    private readonly List<string> m_watchChanged = [];
    private readonly ContentChanges m_contentChanges = new ContentChanges();

    private EditorProject? m_project;
    private BuilderRegistry? m_builders;
    private NativeFileSystem? m_sources;
    private NativeFileSystem? m_cache;
    private JobSystem? m_jobs;
    private CookDriver? m_driver;

    /// Each linked plugin's recipe salt, by id (its version, and the engine's for an official
    /// one), read by the plan on the worker and changed only while no cook runs.
    private Dictionary<string, ulong> m_pluginSalts = [];

    /// The project's PluginLinksRevision, as last followed.
    private ulong m_pluginLinksRevision = ulong.MaxValue;
    private Task? m_worker;
    private int m_cooking;
    private int m_finishedPending;
    private int m_planReady;
    private ulong m_revision;

    /// The plan half main written at StartBuilds, the build half worker written, both under the
    /// queue lock.
    private CookSummary m_lastSummary;

    /// The main thread copy (LastCookSummary).
    private CookSummary m_lastSummaryMain;

    /// A RequestCook that arrived while cooking.
    private bool m_pendingCook;
    private bool m_pendingForce;
    private bool m_pendingRootsForce;

    /// Worker planned, main prepared, worker built.
    private CookPlan m_plan = new CookPlan();
    private bool m_planForce;

    /// Borrowed; the sources mount owns it.
    private IChangeSource? m_watcher;

    /// The window came back: Sources/ is looked at on the next Update, whatever the clock says.
    private bool m_sourcesPollSoon;

    /// The importers new code found under Code/ is imported with (EditorProject.AdoptNewCode, at
    /// each watch poll); null (the default) adopts nothing. Borrowed.
    private ImporterRegistry? m_importers;

    private long m_lastWatchPoll;
    private ContentWatcher? m_contentWatcher;
    private long m_lastContentPoll;

    /// The window came back: Content/ is looked at on the next Update, whatever the clock says.
    private bool m_contentPollSoon;

    /// Where the sweeps run (SetTasks); null sweeps in Update. Borrowed.
    private TaskPool? m_tasks;
    private TaskLane m_watchLane = TaskLane.Shared;

    /// A sweep in flight. What it writes on the worker for the completion to read is a list its
    /// two delegates capture, where the Beef kept it in a field to free: the collector drops it
    /// with the delegates once the completion has run or the sweep was cancelled.
    private TaskHandle? m_sourcesSweep;
    private TaskHandle? m_contentSweep;

    /// What was taken in, held read only while the content sweep compares with it, so the watcher
    /// copies it only if it changes it meanwhile; let go on the main thread when the sweep ends.
    private ContentWatcher.Snapshot? m_contentBaseline;

    /// Fired on the main thread, from Update, when a cook finishes.
    public Action? OnCookFinished { get; set; }

    /// Records changed, added or removed under Content/ by something other than the editor, the
    /// source database brought in line already: fired on the main thread from Update (or
    /// PollContent), once a batch. The removed list says where each removed record lived. Both are
    /// valid for the call.
    public Action<ContentChanges, IReadOnlyList<ContentWatcher.RemovedRecord>>? OnContentChanged
    {
        get;
        set;
    }

    /// The external contributor to the mutation lock, wired by the app: a background EXPORT reads
    /// the source database's structure and packs cooked files from its worker, so mutations and new
    /// cooks hold off exactly as during a cook.
    public Func<bool>? ExternalMutationLock { get; set; }

    /// Adds the assets the project's settings and its loaded plugins' settings name (set by the
    /// session): a plugin's content they name cooks though no record refers to it. Asked on the
    /// main thread before each whole cook.
    public Action<List<Guid>>? SettingsAssets { get; set; }

    public bool IsReady => m_driver != null;

    public bool IsCooking => Interlocked.CompareExchange(ref m_cooking, 0, 0) != 0;

    /// True while ANY background reader of the databases is in flight, a cook or an external job.
    /// Every structural mutation gate and the watcher key on THIS, not IsCooking alone.
    public bool MutationLocked => IsCooking || (ExternalMutationLock?.Invoke() ?? false);

    /// Fully quiescent: nothing in flight AND no remembered request waiting to re-issue. A "start
    /// after the cook" gate keys on THIS: between a finishing cook and its remembered re-issue
    /// there is an idle gap MutationLocked would mistake for done.
    public bool IsIdle => !MutationLocked && !m_pendingCook && (m_pendingRoots.Count == 0);

    /// Bumped when a cook finishes; the badges refresh off it.
    public ulong Revision => m_revision;

    /// The products the most recent cook rebuilt, valid once OnCookFinished fired until the next
    /// finish. The app hot reloads these through the ResourceManager.
    public IReadOnlyList<Guid> LastCookedProducts => m_lastCookedMain;

    /// The most recent cook's counts, valid when OnCookFinished fires, like LastCookedProducts.
    public CookSummary LastCookSummary => m_lastSummaryMain;

    /// The importers new code under Code/ is imported with as it appears. Borrowed: it outlives
    /// this.
    public void SetImporters(ImporterRegistry importers) => m_importers = importers;

    /// Wires to the open project. `builders` outlives the service; the executable assembles the
    /// registry before the project opens.
    public void Initialize(EditorProject project, BuilderRegistry builders)
    {
        ArgumentNullException.ThrowIfNull(project);
        Shutdown();
        m_project = project;
        m_builders = builders;
        m_sources = new NativeFileSystem(project.SourcesRoot());
        project.LinkSourceFolders(m_sources);
        m_cache = new NativeFileSystem(project.CacheRoot());
        m_jobs = new JobSystem();
        m_driver = new CookDriver(project.SourceDb, project.CookedDb, builders, m_sources, m_cache,
            m_jobs);

        // A plugin's content cooks when the project's reaches it, when it is shown (a page or a
        // thumbnail asks for it) or once it has cooked; and again when its plugin's version
        // changes.
        m_pluginLinksRevision = ulong.MaxValue;
        FollowPluginLinks();
        m_driver.SetHeldBack(instance => PluginOfContent(instance.GetPath(), out _));
        m_driver.SetRecipeSalt(instance =>
            PluginOfContent(instance.GetPath(), out string plugin)
                && m_pluginSalts.TryGetValue(plugin, out ulong salt)
                ? salt
                : 0);

        // Sources/ watched for external edits: a stat sweep, throttled from Update.
        m_watcher = m_sources.ChangeSource;
        m_watcher?.Track(string.Empty);
        m_lastWatchPoll = Stopwatch.GetTimestamp();

        // Content/ watched for outside edits: a stat sweep, throttled from Update, the editor's own
        // writes taken in silently.
        m_contentWatcher = new ContentWatcher(project);
        m_lastContentPoll = m_lastWatchPoll;
        m_contentPollSoon = false;
    }

    public void Shutdown()
    {
        WaitForSweeps(); // they read the mounts that go below
        JoinWorker();

        // Quiescent, whatever phase the join cut short: a worker joined mid plan never reaches the
        // build that clears m_cooking, and a stuck flag would make the NEXT project's first request
        // remembered forever. The deferred mutations belonged to the closed project.
        _ = Interlocked.Exchange(ref m_cooking, 0);
        _ = Interlocked.Exchange(ref m_planReady, 0);
        _ = Interlocked.Exchange(ref m_finishedPending, 0);
        m_pendingCook = false;
        m_pendingForce = false;
        m_pendingRoots.Clear();
        m_pendingRootsForce = false;
        m_idleQueue.Clear();
        m_watcher = null;
        m_watchChanged.Clear();
        m_sourcesPollSoon = false;

        // Before the project goes: it stops the project keeping writes.
        m_contentWatcher?.Dispose();
        m_contentWatcher = null;
        m_contentPollSoon = false;
        m_driver = null;
        m_jobs?.Dispose();
        m_jobs = null;
        m_cache = null;
        m_sources = null;
        m_project = null;
    }

    /// The instance's cook recipe hash, the thumbnail content key, or 0 when unknown: mid cook, the
    /// database being the worker's, or never cooked.
    public ulong RecipeHashFor(Guid id)
    {
        if (!IsReady || IsCooking)
        {
            return 0;
        }

        CookRecord? record = m_driver!.Db.Find(id);
        return ((record != null) && !record.Failed) ? record.RecipeHash : 0;
    }

    /// Kicks a background cook. A request while one is running is REMEMBERED and re-issued when it
    /// finishes; without that a save during a cook silently loses its recook. `force` rebuilds
    /// everything.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    public void RequestCook(bool force = false)
    {
        if (!IsReady)
        {
            return;
        }

        if (MutationLocked)
        {
            m_pendingCook = true;
            m_pendingForce = m_pendingForce || force;
            return;
        }

        JoinWorker();
        FollowPluginLinks();
        if (SettingsAssets != null)
        {
            List<Guid> named = [];
            SettingsAssets(named);
            m_driver!.SetHeldBackRoots(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(named));
        }

        m_planRoots.Clear();
        m_planForce = force;
        StartPlan();
    }

    /// A scoped cook: the given sources plus their dependency closure. The same three phases;
    /// merged into the pending roots when a cook is in flight, since concurrent requests for
    /// overlapping roots replay as ONE scoped cook, and a pending FULL cook supersedes.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    public void RequestCookFor(ReadOnlySpan<Guid> roots, bool force = false)
    {
        if (!IsReady || roots.IsEmpty)
        {
            return;
        }

        if (MutationLocked)
        {
            if (!m_pendingCook)
            {
                foreach (Guid id in roots)
                {
                    if (!m_pendingRoots.Contains(id))
                    {
                        m_pendingRoots.Add(id);
                    }
                }

                m_pendingRootsForce = m_pendingRootsForce || force;
            }

            return;
        }

        JoinWorker();
        FollowPluginLinks();
        m_planRoots.Clear();
        foreach (Guid id in roots)
        {
            m_planRoots.Add(id);
        }

        m_planForce = force;
        StartPlan();
    }

    /// The plugin whose linked content holds the record at `path` (Plugins/&lt;id&gt;/...), into
    /// `outPlugin`; false for one of the project's own.
    private static bool PluginOfContent(string path, out string outPlugin)
    {
        outPlugin = string.Empty;
        if (!SourcePath.AfterFolder(path, ProjectLayout.PluginContentGroup,
            out ReadOnlySpan<char> rest))
        {
            return false;
        }

        int slash = rest.IndexOf('/');
        if (slash < 0)
        {
            return false;
        }

        outPlugin = rest[..slash].ToString();
        return true;
    }

    /// Takes the project's plugin content links again when they changed: the sources mount's links
    /// and the plugins' recipe salts. Main thread, while no cook runs.
    private void FollowPluginLinks()
    {
        if ((m_project == null) || (m_sources == null)
            || (m_project.PluginLinksRevision == m_pluginLinksRevision))
        {
            return;
        }

        m_pluginLinksRevision = m_project.PluginLinksRevision;
        m_sources.UnlinkAll();
        m_project.LinkSourceFolders(m_sources);

        Dictionary<string, ulong> salts = [];
        foreach (PluginContentLink link in m_project.PluginLinks)
        {
            string key = link.Official ? $"{link.Version}|{EngineVersion.Version}" : link.Version;
            salts[link.Id] = Hashing.HashText(key);
        }

        m_pluginSalts = salts;
    }

    /// Phases 2 and 3: PrepareProducts on the main thread, then the build worker.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    public void StartBuilds()
    {
        JoinWorker();
        CookDriver driver = m_driver!;
        CookPlan plan = m_plan;
        driver.PrepareProducts(plan);
        int total = plan.Dirty.Count;
        lock (m_queueLock)
        {
            m_lastSummary = default;
            m_lastSummary.Planned = total;
            m_lastSummary.UpToDate = plan.UpToDate;
            m_lastSummary.Unbuildable = plan.Unbuildable;
            m_lastSummary.Unreadable = plan.Unreadable;
        }

        // A zero work plan runs SILENTLY: a page open or an import is cheap to request and often
        // finds everything cooked already.
        if ((total > 0) || (plan.Orphans.Count > 0))
        {
            string planned = $"cooking {total} asset(s)";
            if (plan.Orphans.Count > 0)
            {
                planned += $", sweeping {plan.Orphans.Count} orphan(s)";
            }

            Post(planned);
        }

        m_worker = StartWorker(() =>
        {
            CookProgress progress = new CookProgress
            {
                OnItem = (done, itemTotal, path, outcome) =>
                {
                    string said = (outcome == CookItemOutcome.Built)
                        ? "cooked "
                        : ((outcome == CookItemOutcome.Skipped) ? "skipped " : "FAILED ");
                    Post($"{said}{path} ({done}/{total})");
                },
            };
            CookStats stats = new CookStats();
            driver.ExecuteBuilds(plan, stats, progress);
            if ((stats.Cooked + stats.Failed + stats.Skipped + stats.OrphansSwept) > 0)
            {
                string done = $"cook finished: {stats.Cooked} cooked, {stats.Failed} failed";
                if (stats.Skipped > 0)
                {
                    done += $", {stats.Skipped} skipped";
                }

                Post(done);
            }

            lock (m_queueLock)
            {
                m_lastCooked.Clear();
                m_lastCooked.AddRange(stats.CookedProducts);
                m_lastSummary.Cooked = stats.Cooked;
                m_lastSummary.Failed = stats.Failed;
                m_lastSummary.Skipped = stats.Skipped;
                m_lastSummary.OrphansSwept = stats.OrphansSwept;
            }

            _ = Interlocked.Exchange(ref m_cooking, 0);
            _ = Interlocked.Exchange(ref m_finishedPending, 1);
        });
    }

    /// The main thread pump: drains the progress lines into `status`, the status bar and the
    /// console, and fires OnCookFinished after a cook completes.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    public void Update(Action<string>? status = null)
    {
        // The phase hand off: the plan worker finished.
        if (Interlocked.Exchange(ref m_planReady, 0) != 0)
        {
            StartBuilds();
        }

        List<string> drained = [];
        lock (m_queueLock)
        {
            drained.AddRange(m_queue);
            m_queue.Clear();
        }

        foreach (string line in drained)
        {
            GlobalLogger.Log(LogLevel.Information, $"Cook: {line}");
            status?.Invoke(line);
        }

        if (Interlocked.Exchange(ref m_finishedPending, 0) != 0)
        {
            m_revision++;
            lock (m_queueLock)
            {
                m_lastCookedMain.Clear();
                m_lastCookedMain.AddRange(m_lastCooked);
                m_lastSummaryMain = m_lastSummary;
            }

            OnCookFinished?.Invoke();
        }

        // The deferred mutations queued while the worker read snapshotted instances, and a request
        // that arrived mid cook.
        if (!MutationLocked)
        {
            if (m_idleQueue.Count > 0)
            {
                List<Action> pending = [.. m_idleQueue];
                m_idleQueue.Clear();
                foreach (Action action in pending)
                {
                    action();
                }
            }

            if (m_pendingCook)
            {
                m_pendingCook = false;
                bool force = m_pendingForce;
                m_pendingForce = false;
                m_pendingRoots.Clear();
                m_pendingRootsForce = false;
                RequestCook(force);
            }
            else if (m_pendingRoots.Count > 0)
            {
                Guid[] roots = [.. m_pendingRoots];
                m_pendingRoots.Clear();
                bool force = m_pendingRootsForce;
                m_pendingRootsForce = false;
                RequestCookFor(roots, force);
            }
        }

        // A sweep the pool dropped without its completion (cancelled by another owner): not in
        // flight any more.
        ForgetCancelledSweeps();

        // Sources/: a throttled stat sweep, where any source change queues an incremental cook.
        // Held off while ANY background reader runs, since a mid export cook would rewrite the very
        // files the export is packing.
        if ((m_watcher != null) && !MutationLocked && (m_sourcesSweep == null))
        {
            long now = Stopwatch.GetTimestamp();
            if (m_sourcesPollSoon
                || ((now - m_lastWatchPoll) >= (long)(WatchPollSeconds * Stopwatch.Frequency)))
            {
                m_sourcesPollSoon = false;
                m_lastWatchPoll = now;
                if (m_tasks != null)
                {
                    StartSourcesSweep();
                }
                else
                {
                    _ = m_watcher.Poll(m_watchChanged);
                }
            }
        }

        ActOnSourceChanges();

        // Content/, about once a second and at once when the window comes back (a pull is made with
        // the editor behind another window); never while a background reader has the databases,
        // since taking a change in changes the source database's index.
        if ((m_contentWatcher != null) && !MutationLocked && (m_contentSweep == null))
        {
            long now = Stopwatch.GetTimestamp();
            if (m_contentPollSoon
                || ((now - m_lastContentPoll) >= (long)(ContentPollSeconds * Stopwatch.Frequency)))
            {
                if (m_tasks != null)
                {
                    StartContentSweep();
                }
                else
                {
                    _ = PollContent();
                }
            }
        }
    }

    /// The editor's window regained focus: Sources/ and Content/ are looked at on the next Update,
    /// since what changed on disk changed while the user was elsewhere.
    public void PollSoon()
    {
        m_sourcesPollSoon = true;
        m_contentPollSoon = true;
    }

    /// Where the watchers' sweeps run: on `lane` of `tasks`, one at a time, what they found acted
    /// on in the completions `tasks` runs (Pump) on the main thread. Null (the default) sweeps in
    /// Update. `tasks` is BORROWED and outlives the service's project (Shutdown waits for a sweep
    /// in flight).
    public void SetTasks(TaskPool? tasks, TaskLane lane)
    {
        m_tasks = tasks;
        m_watchLane = lane;
    }

    /// Whether a sweep runs on the pool now.
    public bool IsSweeping => (m_sourcesSweep != null) || (m_contentSweep != null);

    /// One look at Content/ now, on this thread (a test drives it; Update without tasks): what has settled
    /// since is taken into the source database and goes to OnContentChanged, and an asset that
    /// cooks, changed, added or removed, has a cook asked for, as a Sources/ change does. False,
    /// with nothing looked at, while a background reader has the databases; else whether any record
    /// changed.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    public bool PollContent()
    {
        if ((m_contentWatcher == null) || MutationLocked)
        {
            return false;
        }

        m_contentPollSoon = false;
        m_lastContentPoll = Stopwatch.GetTimestamp();
        ContentWatcher.Found found = new ContentWatcher.Found();
        ContentWatcher.Sweep(m_contentWatcher.Mount, string.Empty, found.Files);
        ContentWatcher.Compare(m_contentWatcher.Baseline.Files, found);
        return TakeInContent(found);
    }

    /// What a Content/ sweep found, taken in: the source database refreshed, OnContentChanged told,
    /// a cook asked for when what changed cooks.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    private bool TakeInContent(ContentWatcher.Found found)
    {
        if (!m_contentWatcher!.Apply(found, m_contentChanges))
        {
            return false;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Content: {m_contentChanges.Added.Count} added, {m_contentChanges.Changed.Count} changed, {m_contentChanges.Removed.Count} removed outside the editor");
        OnContentChanged?.Invoke(m_contentChanges, m_contentWatcher.RemovedRecords);

        // A scene or a prefab has no builder: it stages at export and loads from its source. A
        // removed record's product is swept as an orphan by the whole plan.
        bool cooks = false;
        ContentDatabase database = m_project!.SourceDb;
        foreach (Guid id in m_contentChanges.Added)
        {
            Instance? instance = database.GetInstance(id);
            cooks |= (instance != null) && Cooks(instance.TypeName);
        }

        foreach (Guid id in m_contentChanges.Changed)
        {
            Instance? instance = database.GetInstance(id);
            cooks |= (instance != null) && Cooks(instance.TypeName);
        }

        foreach (ContentWatcher.RemovedRecord removed in m_contentWatcher.RemovedRecords)
        {
            cooks |= Cooks(removed.TypeName);
        }

        if (cooks)
        {
            RequestCook(false);
        }

        return true;
    }

    /// Defers a MAIN THREAD source database mutation, an import or a delete, until no cook is in
    /// flight; immediately when idle.
    public void RunWhenIdle(Action action)
    {
        if (action == null)
        {
            return;
        }

        if (!MutationLocked)
        {
            action();
            return;
        }

        m_idleQueue.Add(action);
    }

    public CookBadge BadgeFor(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        if (!IsReady || (m_builders == null))
        {
            return CookBadge.NoBuilder;
        }

        if (m_builders.FindByTypeName(instance.TypeName) == null)
        {
            return CookBadge.NoBuilder;
        }

        if (IsCooking)
        {
            return CookBadge.Missing;
        }

        CookRecord? record = m_driver!.Db.Find(instance.Id);
        if ((record != null) && record.Failed)
        {
            return CookBadge.Failed;
        }

        if ((record != null) && record.Skipped)
        {
            return CookBadge.Skipped;
        }

        bool productExists = m_project!.CookedDb.GetInstance(instance.Id) != null;
        return ((record != null) && productExists) ? CookBadge.Cooked : CookBadge.Missing;
    }

    public void Dispose() => Shutdown();

    /// Phase 1, the plan on the worker.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    private void StartPlan()
    {
        _ = Interlocked.Exchange(ref m_cooking, 1);
        _ = Interlocked.Exchange(ref m_planReady, 0);
        m_plan = new CookPlan();
        CookDriver driver = m_driver!;
        CookPlan plan = m_plan;
        Guid[] roots = [.. m_planRoots];
        bool force = m_planForce;
        m_worker = StartWorker(() =>
        {
            if (roots.Length == 0)
            {
                driver.Plan(plan, force);
            }
            else
            {
                driver.PlanFor(roots, plan, force);
            }

            _ = Interlocked.Exchange(ref m_planReady, 1);
        });
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    private void StartSourcesSweep()
    {
        List<string> found = [];
        IChangeSource watcher = m_watcher!; // only this sweep touches it while it runs
        m_sourcesSweep = m_tasks!.Submit("Sources sweep",
            context =>
            {
                _ = watcher.Poll(found);
                return Result.Ok;
            },
            result =>
            {
                m_sourcesSweep = null;
                m_watchChanged.AddRange(found);
                ActOnSourceChanges();
            },
            m_watchLane);
    }

    /// The Sources/ paths seen changed, acted on once no reader has the databases.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    private void ActOnSourceChanges()
    {
        if ((m_watchChanged.Count == 0) || MutationLocked)
        {
            return;
        }

        // New code an outside editor made becomes an asset before the cook takes it.
        if ((m_importers != null) && (m_project != null))
        {
            _ = m_project.AdoptNewCode([.. m_watchChanged], m_importers);
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Cook: {m_watchChanged.Count} source file(s) changed - recooking");
        m_watchChanged.Clear();
        RequestCook(false);
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads assets and writes products through the serializable registry; see open question 6.")]
    private void StartContentSweep()
    {
        m_contentPollSoon = false;
        m_lastContentPoll = Stopwatch.GetTimestamp();
        ContentWatcher.Found found = new ContentWatcher.Found();
        ContentWatcher.Snapshot baseline = m_contentWatcher!.Baseline;
        baseline.Hold();
        m_contentBaseline = baseline;
        NativeFileSystem mount = m_contentWatcher.Mount;
        m_contentSweep = m_tasks!.Submit("Content sweep",
            context =>
            {
                ContentWatcher.Sweep(mount, string.Empty, found.Files);
                ContentWatcher.Compare(baseline.Files, found);
                return Result.Ok;
            },
            result =>
            {
                m_contentSweep = null;
                baseline.Release(); // the work has ended
                m_contentBaseline = null;

                // A reader that took the databases meanwhile: this look goes, and the next one
                // after it is done sees the same.
                if ((m_contentWatcher != null) && !MutationLocked)
                {
                    _ = TakeInContent(found);
                }
            },
            m_watchLane);
    }

    /// Cancels a sweep in flight and waits for it, its completion never running.
    private void WaitForSweeps()
    {
        if (m_sourcesSweep != null)
        {
            m_sourcesSweep.Cancel();
            m_tasks!.Wait(m_sourcesSweep);
        }

        if (m_contentSweep != null)
        {
            m_contentSweep.Cancel();
            m_tasks!.Wait(m_contentSweep);
        }

        ForgetCancelledSweeps();
    }

    /// A sweep ended cancelled: its completion will not run, so it is not in flight any more.
    private void ForgetCancelledSweeps()
    {
        if ((m_sourcesSweep != null) && m_sourcesSweep.IsCancelled && m_sourcesSweep.IsEnded)
        {
            m_sourcesSweep = null;
        }

        if ((m_contentSweep != null) && m_contentSweep.IsCancelled && m_contentSweep.IsEnded)
        {
            m_contentSweep = null;
            m_contentBaseline!.Release();
            m_contentBaseline = null;
        }
    }

    private bool Cooks(string typeName) =>
        (m_builders != null) && (m_builders.FindByTypeName(typeName) != null);

    private void Post(string message)
    {
        lock (m_queueLock)
        {
            m_queue.Add(message);
        }
    }

    /// A phase on a thread of its own. Not the shared pool's: a cook runs long and blocks, and where
    /// other work has every pool thread it would wait to start with nothing to say why.
    private static Task StartWorker(Action phase) =>
        Task.Factory.StartNew(phase, CancellationToken.None, TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

    private void JoinWorker()
    {
        Task? worker = m_worker;
        m_worker = null;
        worker?.Wait();
    }
}
