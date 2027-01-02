namespace Diligent.Editor.Core;

using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Image.IO;
using Diligent.VFS;

/// The instance a guid names, for the thumbnails.
public delegate Instance? ThumbnailResolve(Guid id);

/// The cook's recipe hash for a guid, or nought when it has none yet.
public delegate ulong ThumbnailContentHash(Guid id);

/// Whether a cook is running or waiting to.
public delegate bool ThumbnailCookBusy();

/// Asset thumbnails: resolves a content instance's guid to a small preview drawable. Icon first
/// display is the CONSUMER's job; Get returns null until a thumbnail exists and OnThumbnailReady
/// fires the swap in. Nothing here blocks the UI.
///
/// Per asset type generators, registered by the app, unknown types keeping their icon, run on the
/// task pool's light lane; results land in a content keyed disk cache,
/// &lt;project&gt;/.cache/thumbs/&lt;guid&gt;-&lt;recipeHash&gt;.png, a stale hash detected by the file name and
/// replaced, deleting the directory always safe, and in a map of drawables.
///
/// Threading: Get, Invalidate and OnThumbnailReady are MAIN thread; generation and PNG IO run on the
/// light worker; completion fires on the main thread from the pool's Pump. An in flight job owns a
/// slot both closures see, so a Reset mid flight is safe: the slot's alive flag is cleared and the
/// completion does nothing with it.
///
/// One per open project: the app Configures it on open and Resets it on close.
public sealed class ThumbnailService
{
    /// The thumbnail edge, square; the generators letterbox to it.
    public const uint ThumbnailSize = 128;

    /// The scheduling budget: at most this many loads in flight, so a bind sweep over a big folder
    /// trickles instead of flooding the light lane; the NEXT Get for a skipped id schedules it once a
    /// slot frees, every bind re-querying.
    public const int MaxInFlight = 8;

    private readonly List<IThumbnailGenerator> m_generators = [];
    private readonly List<ISceneThumbnailGenerator> m_sceneGenerators = [];

    /// Removed generators a load or the stage may still use: a load still running must not publish
    /// what a generator the plugin took away drew, so they are held here until nothing uses them.
    /// The Beef also freed them here; the collector does that part.
    private readonly List<IThumbnailGenerator> m_retiredGenerators = [];
    private readonly List<ISceneThumbnailGenerator> m_retiredSceneGenerators = [];

    /// By generator, the loads using it not yet completed, a Reset's abandoned ones too: what a
    /// retired generator waits on. A load whose task was cancelled never completes; its generator
    /// then stays retired for the service's life.
    private readonly List<LoadCount> m_loadsUsing = [];

    private readonly Dictionary<Guid, GUI.ImageDrawable?> m_entries = [];
    private readonly List<JobSlot> m_inFlight = [];
    private readonly Queue<SceneThumbnailJob> m_sceneQueue = new Queue<SceneThumbnailJob>();

    private string m_cacheDirectory = string.Empty;
    private NativeFileSystem? m_sources;
    private ThumbnailResolve? m_resolve;
    private ThumbnailContentHash? m_contentHash;

    /// Whether a cook runs or waits to; null: never.
    private ThumbnailCookBusy? m_cookBusy;

    /// The pool and lane its loads and writes run on; null: not configured.
    private TaskPool? m_tasks;
    private TaskLane m_lane = TaskLane.Shared;

    /// The generator of the job the stage took; null while none is out.
    private ISceneThumbnailGenerator? m_activeSceneGenerator;
    private bool m_sceneJobActive;
    private Guid m_activeSceneJob;

    /// The swap in signal: a thumbnail for this guid became available. MAIN thread.
    public Action<Guid>? OnThumbnailReady { get; set; }

    public int GeneratorCount => m_generators.Count;

    public int SceneGeneratorCount => m_sceneGenerators.Count;

    public int CachedCount => m_entries.Count;

    public int QueuedSceneJobs => m_sceneQueue.Count + (m_sceneJobActive ? 1 : 0);

    public void RegisterGenerator(IThumbnailGenerator generator) => m_generators.Add(generator);

    public void RegisterSceneGenerator(ISceneThumbnailGenerator generator) =>
        m_sceneGenerators.Add(generator);

    /// Removes a generator registered above (a plugin's, as it unloads): its types fall back to
    /// their icons. A worker still generating with it finishes first, and what it drew is not
    /// published; the generator is let go of once no load uses it. Main thread.
    public void RemoveGenerator(IThumbnailGenerator generator)
    {
        // Its loads still run on the worker; their results are dropped, as after a Reset.
        for (int i = m_inFlight.Count - 1; i >= 0; i--)
        {
            if (m_inFlight[i].Generator == generator)
            {
                m_inFlight[i].ServiceAlive = false;
                m_inFlight.RemoveAt(i);
            }
        }

        if (m_generators.Remove(generator))
        {
            m_retiredGenerators.Add(generator);
        }

        // What it drew goes; the types it covered show their icons.
        m_entries.Clear();
        FreeRetiredGenerators();
    }

    /// Removes a GPU generator: its queued jobs go, and it is let go of once no job is out; a job
    /// the stage took drops its result.
    public void RemoveSceneGenerator(ISceneThumbnailGenerator generator)
    {
        int queued = m_sceneQueue.Count;
        for (int i = 0; i < queued; i++)
        {
            SceneThumbnailJob job = m_sceneQueue.Dequeue();
            if (job.Generator != generator)
            {
                m_sceneQueue.Enqueue(job);
            }
        }

        if (m_sceneGenerators.Remove(generator))
        {
            m_retiredSceneGenerators.Add(generator);
        }

        m_entries.Clear();
        FreeRetiredGenerators();
    }

    /// Project open wiring: where the cache lives, how to resolve instances, the task lane, the
    /// content hash source and the sources root. Previous state is dropped.
    public void Configure(string cacheDirectory, ThumbnailResolve resolve, TaskPool tasks,
        TaskLane lane, ThumbnailContentHash? contentHash, string sourcesRoot)
    {
        Reset();
        m_cacheDirectory = cacheDirectory;
        m_resolve = resolve;
        m_tasks = tasks;
        m_lane = lane;
        m_contentHash = contentHash;
        m_sources = new NativeFileSystem(sourcesRoot);
    }

    /// Project close: drops the cache and detaches. An in flight job completes harmlessly against
    /// its slot.
    public void Reset()
    {
        foreach (JobSlot slot in m_inFlight)
        {
            slot.ServiceAlive = false;
        }

        m_inFlight.Clear();
        m_sceneQueue.Clear();
        m_sceneJobActive = false;
        m_activeSceneJob = Guid.Empty;
        m_activeSceneGenerator = null;
        FreeRetiredGenerators();
        m_entries.Clear();
        m_cacheDirectory = string.Empty;
        m_resolve = null;
        m_contentHash = null;
        m_cookBusy = null;
        m_tasks = null;
        m_sources = null;
    }

    /// The resolved thumbnail, or null when none exists yet and the caller keeps its type icon. A
    /// miss schedules a load or a generate on the light lane and OnThumbnailReady fires when the swap
    /// in is ready. Main thread only.
    public GUI.Drawable? Get(Guid id)
    {
        if ((id == Guid.Empty) || (m_tasks == null) || (m_resolve == null))
        {
            return null;
        }

        if (m_entries.TryGetValue(id, out GUI.ImageDrawable? known))
        {
            return known;
        }

        ScheduleLoad(id);
        return null;
    }

    /// Drops a cached thumbnail, on a cook or an import; the next Get regenerates. The hash named
    /// files make even a missed invalidation self healing.
    public void Invalidate(Guid id) => m_entries.Remove(id);

    /// Drops the whole cache, a cook having finished and the hashes moved. An unchanged asset
    /// reloads from its unchanged file, cheap; a changed one regenerates.
    public void InvalidateAll() => m_entries.Clear();

    /// Whether a cook is running or waiting to: a document named by its generator's hash waits then,
    /// as an asset with no recipe hash does, since its dependencies' recipe hashes read nought until
    /// the cook finishes. Configure and Reset drop it, so it is set after Configure. Null (the
    /// default): never.
    public void SetCookBusy(ThumbnailCookBusy? busy) => m_cookBusy = busy;

    // ---- the GPU lane, driven by the stage one job at a time ----

    /// The next queued GPU job, or an empty one. The job stays taken until AcceptSceneResult for its
    /// id; a second call while one is out returns empty, the one in flight rule.
    public SceneThumbnailJob TakeSceneJob()
    {
        if (m_sceneJobActive || (m_sceneQueue.Count == 0))
        {
            return default;
        }

        SceneThumbnailJob job = m_sceneQueue.Dequeue();
        m_sceneJobActive = true;
        m_activeSceneJob = job.Id;
        m_activeSceneGenerator = job.Generator;
        return job;
    }

    /// The stage finished, or failed, the active job: published exactly like a CPU generate, the PNG
    /// on the light lane, the entry, OnThumbnailReady. A failure caches a negative so Get stops
    /// rescheduling until Invalidate.
    public void AcceptSceneResult(Guid id, Diligent.Image.Image pixels, bool ok)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        // Only the ACTIVE job may complete; a Reset between Take and Accept cleared the flag and the
        // result is dropped.
        if (!m_sceneJobActive || (m_activeSceneJob != id))
        {
            return;
        }

        bool retired = (m_activeSceneGenerator != null)
            && m_retiredSceneGenerators.Contains(m_activeSceneGenerator);
        m_sceneJobActive = false;
        m_activeSceneJob = Guid.Empty;
        m_activeSceneGenerator = null;
        FreeRetiredGenerators();
        if (retired)
        {
            // Its generator was removed while the stage drew: nothing to publish.
            return;
        }

        if (!ok)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Thumbnails: stage render failed for {id} (cached negative)");
            Store(id, null);
            return;
        }

        // Persisted on the light lane, the PNG encode off the main thread, and published now: the
        // drawable owns its pixels, so the UI swaps in before the file lands.
        ulong hash = HashFor(id);
        TaskPool? tasks = m_tasks;
        if ((hash != 0) && (tasks != null))
        {
            Diligent.Image.Image file = new Diligent.Image.Image(pixels.Width, pixels.Height, pixels.Format,
                pixels.PixelData);
            file.SetColorSpace(pixels.ColorSpace);
            string path = CachePathFor(id, hash);
            _ = tasks.Submit("Writing a thumbnail", task =>
            {
                _ = ImageIO.SaveImage(file, path, ImageFileFormat.PNG);
                return Result.Ok;
            },
            null, m_lane);
        }

        Store(id, new GUI.ImageDrawable(pixels));
        OnThumbnailReady?.Invoke(id);
    }

    /// The active job waits for a cook (its generator returned WaitingForCook): nothing is drawn or
    /// cached, and the entry left is a quiet wait the cook's InvalidateAll drops, so the next Get
    /// after the cook queues it again.
    public void DeferSceneJob(Guid id)
    {
        if (!m_sceneJobActive || (m_activeSceneJob != id))
        {
            return;
        }

        bool retired = (m_activeSceneGenerator != null)
            && m_retiredSceneGenerators.Contains(m_activeSceneGenerator);
        m_sceneJobActive = false;
        m_activeSceneJob = Guid.Empty;
        m_activeSceneGenerator = null;
        if (!retired)
        {
            Store(id, null);
        }

        FreeRetiredGenerators();
    }

    // ---- the light lane ----

    /// LIGHT worker: the disk cache first, else generate and persist.
    private static void Produce(JobSlot slot)
    {
        if ((slot.DiskPath.Length > 0) && ImageIO.LoadImage(slot.DiskPath, slot.Pixels).IsOk)
        {
            slot.Ok = true;
            return;
        }

        // The READ happens here, on the worker: the header Prepare composed, then whatever the stream
        // it opened holds. This is the whole point of the split.
        if (slot.Generator != null)
        {
            slot.Payload.Clear();
            slot.Payload.AddRange(slot.Prepared.Header);
            IStream? stream = slot.Prepared.Stream;
            if (stream != null)
            {
                int size = (int)stream.Size();
                if (size > 0)
                {
                    byte[] bytes = new byte[size];
                    if (stream.Read(bytes) != size)
                    {
                        slot.Negative = true;
                        return;
                    }

                    slot.Payload.AddRange(bytes);
                }
            }
        }

        if ((slot.Generator == null) || ((slot.Payload.Count == 0) && (slot.DiskPath.Length > 0)))
        {
            // A load only slot whose file would not load, or a file that existed at schedule time and
            // is stale or corrupt: delete it and retry fully next Get.
            slot.StaleDiskFile = true;
            return;
        }

        if (slot.Generator.Generate(slot.Payload.ToArray(), slot.Pixels).IsError)
        {
            slot.Negative = true;
            return;
        }

        slot.Ok = true;
        if (slot.DiskPath.Length > 0)
        {
            _ = ImageIO.SaveImage(slot.Pixels, slot.DiskPath, ImageFileFormat.PNG);
        }
    }

    private void ScheduleLoad(Guid id)
    {
        TaskPool tasks = m_tasks!;
        if (m_inFlight.Count >= MaxInFlight)
        {
            return;
        }

        foreach (JobSlot flight in m_inFlight)
        {
            if (flight.Id == id)
            {
                return;
            }
        }

        Instance? instance = m_resolve!(id);
        if (instance == null)
        {
            Store(id, null);
            return;
        }

        IThumbnailGenerator? generator = GeneratorFor(instance.TypeName);
        ISceneThumbnailGenerator? sceneGenerator =
            (generator == null) ? SceneGeneratorFor(instance.TypeName) : null;
        if ((generator == null) && (sceneGenerator == null))
        {
            Store(id, null);
            return;
        }

        JobSlot slot = new JobSlot { Id = id, Generator = generator };

        // An unknown content hash, mid cook or no record yet, is RAM only: never a cache file that
        // can never match again. The cook finished invalidation regenerates with the real hash and
        // THEN persists.
        ulong hash = HashFor(id);
        if (hash != 0)
        {
            slot.DiskPath = CachePathFor(id, hash);
        }

        bool diskHit = (slot.DiskPath.Length > 0) && FileSystem.FileExists(slot.DiskPath);

        if (generator == null)
        {
            // A GPU generated type with no cached file goes to the scene queue; a cached file loads
            // on the light lane like any other, a stale one self healing through the StaleDiskFile
            // path which then queues the GPU job.
            if (!diskHit)
            {
                if (hash == 0)
                {
                    // Not cooked yet (a new project's first cook still running): the stage would bind
                    // a product that is not there and fail. Wait quietly; the cook finished
                    // InvalidateAll drops this entry and the next Get queues the job.
                    Store(id, null);
                    return;
                }

                if (m_activeSceneJob == id)
                {
                    return;
                }

                foreach (SceneThumbnailJob queued in m_sceneQueue)
                {
                    if (queued.Id == id)
                    {
                        return;
                    }
                }

                m_sceneQueue.Enqueue(new SceneThumbnailJob { Id = id, Generator = sceneGenerator });
                return;
            }
        }
        else if (!diskHit)
        {
            // MAIN thread Prepare: the worker never touches the content database. A failure is a
            // negative entry, logged once here rather than every frame.
            Result prepared = generator.Prepare(instance, m_sources!, slot.Prepared);
            if (prepared.IsError)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Thumbnails: prepare failed for '{instance.Name}' ({instance.TypeName}): {prepared.Error}");
                Store(id, null);
                return;
            }
        }

        m_inFlight.Add(slot);
        if (generator != null)
        {
            CountLoad(generator, 1);
        }

        _ = tasks.Submit("Loading a thumbnail", task =>
        {
            Produce(slot);
            return Result.Ok;
        },
        result => CompleteLoad(slot), m_lane);
    }

    /// Main thread. The service may have been Reset mid flight; the slot's flag is the guard.
    ///
    /// THE BEEF FREED THE SLOT WITH THE COMPLETION, run or not, because a cancelled task's
    /// completion never runs and the slot would have leaked. Nothing frees it here, so a cancelled
    /// load's count is never given back either: that is what the comment on m_loadsUsing says, and
    /// it is the Beef's behaviour too (its cancelled load's CountLoad never ran).
    private void CompleteLoad(JobSlot slot)
    {
        if (slot.Generator != null)
        {
            CountLoad(slot.Generator, -1);
        }

        FreeRetiredGenerators();
        if (!slot.ServiceAlive)
        {
            return;
        }

        _ = m_inFlight.Remove(slot);
        if (slot.Ok)
        {
            Store(slot.Id, new GUI.ImageDrawable(slot.Pixels));
            OnThumbnailReady?.Invoke(slot.Id);
        }
        else if (slot.StaleDiskFile)
        {
            // The unloadable file goes and NOTHING is cached: the next Get takes the full path and
            // overwrites it.
            GlobalLogger.Log(LogLevel.Warning,
                $"Thumbnails: stale cache file replaced for {slot.Id}");
            _ = FileSystem.DeleteFile(slot.DiskPath);
        }
        else
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Thumbnails: generate failed for {slot.Id} (cached negative)");
            Store(slot.Id, null);
        }
    }

    /// Lets go of the removed generators nothing uses any more: no load holds a CPU one, and the
    /// stage's job is not a GPU one's.
    private void FreeRetiredGenerators()
    {
        for (int i = m_retiredGenerators.Count - 1; i >= 0; i--)
        {
            if (LoadsUsing(m_retiredGenerators[i]) == 0)
            {
                m_retiredGenerators.RemoveAt(i);
            }
        }

        for (int i = m_retiredSceneGenerators.Count - 1; i >= 0; i--)
        {
            if (!m_sceneJobActive || (m_activeSceneGenerator != m_retiredSceneGenerators[i]))
            {
                m_retiredSceneGenerators.RemoveAt(i);
            }
        }
    }

    private void CountLoad(IThumbnailGenerator generator, int change)
    {
        for (int i = 0; i < m_loadsUsing.Count; i++)
        {
            if (m_loadsUsing[i].Generator != generator)
            {
                continue;
            }

            int uses = m_loadsUsing[i].Uses + change;
            if (uses <= 0)
            {
                m_loadsUsing.RemoveAt(i);
            }
            else
            {
                m_loadsUsing[i] = new LoadCount(generator, uses);
            }

            return;
        }

        if (change > 0)
        {
            m_loadsUsing.Add(new LoadCount(generator, change));
        }
    }

    private int LoadsUsing(IThumbnailGenerator generator)
    {
        foreach (LoadCount entry in m_loadsUsing)
        {
            if (entry.Generator == generator)
            {
                return entry.Uses;
            }
        }

        return 0;
    }

    /// Inserts or replaces the entry; a null drawable is the negative cache.
    private void Store(Guid id, GUI.ImageDrawable? drawable) => m_entries[id] = drawable;

    private IThumbnailGenerator? GeneratorFor(string typeName)
    {
        List<string> names = [];
        foreach (IThumbnailGenerator generator in m_generators)
        {
            names.Clear();
            generator.AssetTypeNames(names);
            foreach (string covered in names)
            {
                if (AssetTypeNames.Matches(typeName, covered))
                {
                    return generator;
                }
            }
        }

        return null;
    }

    private ISceneThumbnailGenerator? SceneGeneratorFor(string typeName)
    {
        List<string> names = [];
        foreach (ISceneThumbnailGenerator generator in m_sceneGenerators)
        {
            names.Clear();
            generator.AssetTypeNames(names);
            foreach (string covered in names)
            {
                if (AssetTypeNames.Matches(typeName, covered))
                {
                    return generator;
                }
            }
        }

        return null;
    }

    /// What names an asset's cache file: the cook's recipe hash, else (a document no builder cooks: a
    /// scene, a prefab) its GPU generator's ContentHash with the recipe hashes of the assets it
    /// shows; nought when neither knows it yet, or while a cook runs for such a document.
    private ulong HashFor(Guid id)
    {
        ulong recipe = (m_contentHash != null) ? m_contentHash(id) : 0;
        if (recipe != 0)
        {
            return recipe;
        }

        Instance? instance = m_resolve?.Invoke(id);
        if ((instance == null) || (GeneratorFor(instance.TypeName) != null))
        {
            return 0;
        }

        ISceneThumbnailGenerator? generator = SceneGeneratorFor(instance.TypeName);
        if (generator == null)
        {
            return 0;
        }

        ulong hash = generator.ContentHash(instance);
        if (hash == 0)
        {
            return 0;
        }

        // What it shows goes into the name, so a cook that makes or remakes one names a new file: an
        // image drawn before they were cooked is never served again. Those hashes read nought while a
        // cook runs, so the document waits for it, as an asset with no recipe hash does.
        if ((m_cookBusy != null) && m_cookBusy())
        {
            return 0;
        }

        List<Guid> shown = [];
        generator.Dependencies(instance, shown);
        foreach (Guid dependency in shown)
        {
            ulong shownRecipe = (m_contentHash != null) ? m_contentHash(dependency) : 0;
            hash = Hashing.HashBytes(dependency.ToByteArray(), hash);
            hash = Hashing.HashBytes(BitConverter.GetBytes(shownRecipe), hash);
        }

        // Nought means unknown.
        return (hash != 0) ? hash : 1;
    }

    private string CachePathFor(Guid id, ulong hash) =>
        string.Create(CultureInfo.InvariantCulture, $"{m_cacheDirectory}/{id}-{hash}.png");

    /// The slot both closures hold. The flags are main thread; the worker touches only Pixels, Ok,
    /// Negative and StaleDiskFile.
    private sealed class JobSlot
    {
        public Guid Id;

        /// Cleared by Reset; the completion then does nothing.
        public bool ServiceAlive = true;

        public bool Ok;

        /// Cache "no thumbnail".
        public bool Negative;

        /// The disk cache failed to load AND there is no payload to regenerate from, Prepare having
        /// been skipped because the file existed: delete it, retry fully next Get.
        public bool StaleDiskFile;

        /// The worker's output; handed to the drawable on success.
        public Diligent.Image.Image Pixels { get; } = new Diligent.Image.Image();

        public List<byte> Payload { get; } = [];

        /// What Prepare handed over: the header, and a stream the WORKER drains into Payload.
        public ThumbnailPrepared Prepared { get; } = new ThumbnailPrepared();

        /// Empty is RAM only: an unknown content hash.
        public string DiskPath = string.Empty;

        /// The generators live on the service. Null on a load only slot.
        public IThumbnailGenerator? Generator;
    }

    private readonly struct LoadCount
    {
        public LoadCount(IThumbnailGenerator generator, int uses)
        {
            Generator = generator;
            Uses = uses;
        }

        public IThumbnailGenerator Generator { get; }

        public int Uses { get; }
    }
}
