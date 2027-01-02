namespace Diligent.Resource;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

/// Binds identities to runtime products over a content database, caching the handles and
/// rebuilding them on demand.
///
/// It takes ONE database. Whether a host runs a single database or an authoring one and a cooked
/// one is the host's business, decided when it wires up a cook driver; nothing here knows the
/// difference.
///
/// It OWNS every handle it caches, and disposing it disposes them: a product's release is
/// deterministic because a product owns GPU objects (decision 14, answered on ResourceHandle).
/// Factories are borrowed and must outlive it.
public sealed class ResourceManager : IDisposable
{
    /// Comfortably more than the frames a renderer can have in flight at once.
    private const uint GraveFrames = 8;

    /// What an application releases after: about ten seconds at sixty frames, so a spawn by id
    /// that holds nothing between spawns still finds it loaded.
    public const uint ApplicationUnusedFrames = 600;

    private readonly IContentDatabase m_database;

    /// The content paths a Find warned about, so each is said once.
    private readonly HashSet<string> m_warnedPaths = [];

    /// The pool async decodes run on, never the frame's job system, so a big load does not hold
    /// the workers the frame's fan out needs. Optional: with none, an asynchronous bind degrades
    /// to a synchronous one and every caller keeps working. Borrowed: it outlives this.
    private readonly TaskPool? m_tasks;

    private readonly int m_mainThreadId;
    private readonly Dictionary<Guid, ResourceHandle> m_handles = [];
    private readonly Dictionary<ulong, IResourceFactory> m_factories = [];

    /// Which resources a build consumed, and the reverse. The reverse is what a reload walks:
    /// rebuilding a child has to rebuild whatever was built from it.
    private readonly Dictionary<Guid, List<Guid>> m_dependencies = [];
    private readonly Dictionary<Guid, List<Guid>> m_dependents = [];

    /// What is building right now, so a factory that binds a child records the edge without being
    /// asked to.
    private readonly List<Guid> m_buildStack = [];

    /// Loads in flight, and the decodes waiting to be turned into products. The pending map is
    /// main-thread only; the completed list is written by workers, so it is locked.
    private readonly Dictionary<Guid, PendingLoad> m_pending = [];
    private readonly List<CompletedDecode> m_completed = [];
    private readonly object m_completedLock = new object();

    /// Products a rebuild replaced, waiting out the frames that may still reference them.
    private readonly List<Grave> m_graveyard = [];

    /// Collections each loaded resource nothing holds has gone unused.
    private readonly Dictionary<Guid, uint> m_unused = [];

    /// What holds resources from outside the manager without a retained proxy: each adds the ids
    /// it uses (a scene, the ids its components' references name).
    private readonly List<(ulong Id, Action<HashSet<Guid>> Fn)> m_holders = [];

    /// PendingLoad.Serial.
    private ulong m_loadSerial;

    /// While set, Ref binds route through the async path.
    private bool m_asyncBinds;

    /// SetUnusedFrames; 0 never releases.
    private uint m_unusedFrames;

    /// ProductGeneration.
    private ulong m_productGeneration;

    private ulong m_nextHolderId = 1;

    /// Which ids the database lacks only because they wait to be built (the editor: an asset with
    /// a source and no cooked product yet); null: every id the database lacks is a broken
    /// reference.
    private Func<Guid, bool>? m_awaitsBuild;

    private bool m_disposed;

    /// The constructing thread is the main one: finalizing and pumping happen there.
    public ResourceManager(IContentDatabase database, TaskPool? tasks = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        m_database = database;
        m_tasks = tasks;
        m_mainThreadId = Environment.CurrentManagedThreadId;
    }

    /// Whether a bind of a product type no factory builds is logged, as a host wiring error. Off
    /// for a manager that only collects references (it has no factories by design, and every bind
    /// landing unresolved is the answer it wants, not a fault to report).
    public bool ReportsMissingFactories { get; set; } = true;

    /// The backing database, for a caller resolving a content PATH to an identity before binding
    /// it.
    public IContentDatabase Database => m_database;

    public int HandleCount => m_handles.Count;

    /// How many loads are still decoding or waiting to be finalized. A loading screen reads this
    /// to show progress.
    public int PendingCount => m_pending.Count;

    /// While enabled, Ref.Bind routes through BindAsync rather than Bind.
    ///
    /// A scene load turns this on around resolving its resources so the whole set decodes on
    /// workers; the caller then pumps to completion. Off by default, so every existing bind stays
    /// synchronous. AsyncBindScope is the way to set it.
    public bool AsyncBindsEnabled => m_asyncBinds;

    /// Raised whenever a handle's product changes (built, rebuilt, loaded, flushed, evicted,
    /// released): a holder that caches what its references resolved to compares it once a frame,
    /// and looks at its references again only when it moved. A reload or a late load swaps the
    /// product behind a reference without touching what holds the reference.
    public ulong ProductGeneration => m_productGeneration;

    /// The collections a loaded resource nothing holds stays loaded for before it is released
    /// (0: never).
    public uint UnusedFrames => m_unusedFrames;

    /// How many products are waiting out their frames. For tests and for a memory report.
    public int GraveyardCount => m_graveyard.Count;

    public int FactoryCount => m_factories.Count;

    /// Every registered factory, in no particular order: a tripwire, a schema join.
    public IEnumerable<IResourceFactory> Factories => m_factories.Values;

    /// How many resources have a product now.
    public int LoadedCount
    {
        get
        {
            int count = 0;
            foreach (ResourceHandle handle in m_handles.Values)
            {
                if (handle.Product is not null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// Names the ids not in the database that only wait to be built. Their binds land Unbuilt
    /// without a warning each, since the host reports the wait once; an id it does not name is a
    /// broken reference, still warns and lands Failed. Null: every id the database lacks warns.
    public void SetAwaitsBuild(Func<Guid, bool>? awaits) => m_awaitsBuild = awaits;

    /// Registers a factory. Registering a product type twice replaces the first, which is how a
    /// host overrides a default.
    public void AddFactory(IResourceFactory? factory)
    {
        if (factory is not null)
        {
            m_factories[factory.ProductTypeId] = factory;
        }
    }

    /// Forgets a factory if it is the one registered for its product type: its owner is about to
    /// destroy it while this manager lives on.
    public void RemoveFactory(IResourceFactory? factory)
    {
        if (factory is not null
            && m_factories.TryGetValue(factory.ProductTypeId, out IResourceFactory? registered)
            && ReferenceEquals(registered, factory))
        {
            _ = m_factories.Remove(factory.ProductTypeId);
        }
    }

    /// Takes the factory for a product type out, because its code is about to go (the plugin that
    /// declared it is unloading). A load of its product still decoding is finished first, since
    /// the decode runs that factory. Then every product it made is released, including those
    /// parked for the frames in flight: they are the plugin's objects, and the plugin may go
    /// next. The handles stay bound and Unloaded, so a held reference reads null. A bind with no
    /// factory then reports it, and one made after the factory is added again rebuilds.
    public void RemoveFactory(Type productType)
    {
        ArgumentNullException.ThrowIfNull(productType);

        ulong productTypeId = ProductTypeIdOf(productType);
        if (!m_factories.ContainsKey(productTypeId))
        {
            return;
        }

        List<Guid> made = [];
        foreach (KeyValuePair<Guid, ResourceHandle> entry in m_handles)
        {
            if (entry.Value.ProductTypeId == productTypeId)
            {
                made.Add(entry.Key);
            }
        }

        foreach (Guid id in made)
        {
            if (m_pending.ContainsKey(id))
            {
                CompletePending(id);
            }
        }

        // Released below, with the maps consistent.
        List<object> released = [];
        foreach (Guid id in made)
        {
            if (!m_handles.TryGetValue(id, out ResourceHandle? handle))
            {
                continue;
            }

            ClearForwardDependencies(id);

            object? product = handle.Detach(null);
            if (product is not null)
            {
                released.Add(product);
            }

            handle.SetState(ResourceState.Unloaded);
        }

        for (int i = m_graveyard.Count - 1; i >= 0; i--)
        {
            object? product = m_graveyard[i].Product;
            if (product is not null && productType.IsInstanceOfType(product))
            {
                released.Add(product);
                m_graveyard.RemoveAt(i);
            }
        }

        _ = m_factories.Remove(productTypeId);

        if (made.Count != 0)
        {
            m_productGeneration++; // a holder's product changed
        }

        foreach (object product in released)
        {
            (product as IDisposable)?.Dispose();
        }
    }

    /// The stable id for a product type, which is what factories are keyed on.
    public static ulong ProductTypeIdOf<T>()
        where T : class => ProductTypeIdOf(typeof(T));

    public static ulong ProductTypeIdOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return TypeId.Of(type.FullName ?? type.Name);
    }

    // ---- binding ----

    /// Binds an identity to a handle producing this type, building it if the cache has none. The
    /// handle is cached, so binding the same identity twice shares one product.
    public Proxy<T> Bind<T>(Guid id)
        where T : class => new Proxy<T>(BindHandle(ProductTypeIdOf<T>(), id));

    public ResourceHandle BindHandle(ulong productTypeId, Guid id)
    {
        // A factory that binds while a build is in flight is naming a dependency of the thing
        // being built.
        if (m_buildStack.Count != 0)
        {
            RecordDependency(m_buildStack[^1], id);
        }

        if (m_handles.TryGetValue(id, out ResourceHandle? cached))
        {
            // A SYNCHRONOUS bind of an identity that is decoding must hand back a finished
            // product, so the decode is completed inline rather than returned as pending.
            if (cached.State == ResourceState.Pending)
            {
                CompletePending(id);
                return cached;
            }

            // A handle that was flushed is rebuilt in place, so proxies that survived the flush
            // recover rather than staying dead.
            if (cached.Product is null)
            {
                BuildInto(cached, productTypeId, id);
            }

            return cached;
        }

        ResourceHandle handle = new ResourceHandle();

        // Cached BEFORE the build, so a cyclic dependency finds the handle rather than recursing
        // until the stack runs out.
        m_handles[id] = handle;
        BuildInto(handle, productTypeId, id);
        return handle;
    }

    // ---- by content path: the asset as the project names it ("Audio/Jump") ----
    // The cook keeps the paths, so a path resolves in a player as in the editor. What a game names
    // only by path is seen by no scene, so an export that keeps only what scenes reach drops it
    // unless it is flagged Always Export.

    /// The identity of the content at `path`; Guid.Empty when there is nothing there.
    public Guid IdAt(string path) => m_database.GetInstanceByPath(path)?.Id ?? Guid.Empty;

    /// Whether the content at `path` makes a T, its cooked form read by a factory of T's; false
    /// when there is nothing there. Says nothing and builds nothing.
    public bool Makes<T>(string path)
        where T : class
    {
        Instance? instance = m_database.GetInstanceByPath(path);
        return (instance is not null) && (ProductTypeIdFor(instance.Id) == ProductTypeIdOf<T>());
    }

    /// Binds the content at `path` as a T, as Bind does by id. An empty proxy when there is
    /// nothing there, it makes something else, or it would not build, each said once per path: a
    /// caller never faults over content.
    public Proxy<T> Find<T>(string path)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(path);
        Instance? instance = m_database.GetInstanceByPath(path);
        if (instance is null)
        {
            WarnPathOnce(path, "there is no content at this path");
            return default;
        }

        if (ProductTypeIdFor(instance.Id) != ProductTypeIdOf<T>())
        {
            WarnPathOnce(path, $"it is not a {typeof(T).Name}");
            return default;
        }

        Proxy<T> proxy = Bind<T>(instance.Id);
        if (proxy.Get is null)
        {
            WarnPathOnce(path, $"the {typeof(T).Name} would not load, so it may be uncooked");
        }

        return proxy;
    }

    private void WarnPathOnce(string path, string reason)
    {
        if (m_warnedPaths.Add(path))
        {
            GlobalLogger.Log(LogLevel.Warning, $"Resource: nothing found at '{path}': {reason}");
        }
    }

    /// The handle for an identity if one is cached, without building anything.
    public ResourceHandle? FindHandle(Guid id) =>
        m_handles.TryGetValue(id, out ResourceHandle? handle) ? handle : null;

    // ---- asynchronous binding ----

    /// Binds without waiting: the handle comes back immediately as Pending with no product, the
    /// decode runs on a worker, and Pump turns it into a product a frame or two later.
    ///
    /// Degrades to a synchronous, immediately ready bind when there is no task pool, no instance,
    /// no factory, or a factory that has not opted into the two stage path. Binding the same
    /// identity twice while it is in flight shares the one load.
    public Proxy<T> BindAsync<T>(Guid id)
        where T : class => new Proxy<T>(BindHandleAsync(ProductTypeIdOf<T>(), id));

    /// The product type a registered factory makes from an id's cooked form, the instance asked
    /// rather than a list of types; 0 when there is no such instance or no factory reads its form.
    public ulong ProductTypeIdFor(Guid id)
    {
        Instance? instance = m_database.GetInstance(id);
        if (instance is null)
        {
            return 0;
        }

        IResourceFactory? factory = FactoryReading(instance.TypeName);
        return factory?.ProductTypeId ?? 0;
    }

    /// Whether the factory registered to read records stored as this type name declares them
    /// authored (IResourceFactory.ReadsAuthoredRecord); false when no factory reads them. What a
    /// LayeredContentDatabase this manager reads through asks before letting its fallback answer:
    /// it is asked at each lookup, so a factory added or removed later changes the answer.
    public bool ReadsAuthoredRecord(string storedTypeName)
    {
        IResourceFactory? factory = FactoryReading(storedTypeName);
        return factory is not null && factory.ReadsAuthoredRecord;
    }

    /// BindHandleAsync of an id as whatever its cooked form makes (ProductTypeIdFor); null when
    /// nothing reads it. What a loader warming a set of resources it knows only by id calls.
    public ResourceHandle? BindAsyncAny(Guid id)
    {
        ulong product = ProductTypeIdFor(id);
        return product != 0 ? BindHandleAsync(product, id) : null;
    }

    public ResourceHandle BindHandleAsync(ulong productTypeId, Guid id)
    {
        if (m_buildStack.Count != 0)
        {
            RecordDependency(m_buildStack[^1], id);
        }

        if (m_handles.TryGetValue(id, out ResourceHandle? cached))
        {
            // A live product or a load already in flight is shared as it is.
            if (cached.Product is not null || cached.State == ResourceState.Pending)
            {
                return cached;
            }

            StartAsyncBuild(cached, productTypeId, id);
            return cached;
        }

        ResourceHandle handle = new ResourceHandle();
        m_handles[id] = handle;
        StartAsyncBuild(handle, productTypeId, id);
        return handle;
    }

    public void SetAsyncBinds(bool enabled) => m_asyncBinds = enabled;

    /// Finalizes what has finished decoding, on the MAIN thread, oldest first, until the budget is
    /// spent. Tick once a frame BEFORE the subsystems update, so anything spawned this frame sees
    /// a ready resource.
    ///
    /// With a pool of no workers, which is the single-threaded case, it also drives queued decodes
    /// inline: nothing else is going to run them.
    public void Pump(double budgetSeconds = 0.002)
    {
        AssertMainThread();

        long started = Stopwatch.GetTimestamp();
        double Elapsed() => (double)(Stopwatch.GetTimestamp() - started) / Stopwatch.Frequency;

        while (true)
        {
            CompletedDecode entry = default;
            bool have = false;

            lock (m_completedLock)
            {
                if (m_completed.Count != 0)
                {
                    entry = m_completed[0];
                    m_completed.RemoveAt(0);
                    have = true;
                }
            }

            if (!have)
            {
                // Nothing has run the decode, and with no workers nothing will. Driving one
                // inline is still subject to the budget: a single frame must not be spent
                // decoding a whole scene.
                if (m_tasks is not null && m_tasks.WorkerCount == 0 && Elapsed() < budgetSeconds
                    && DriveOneInlineDecode())
                {
                    continue;
                }

                break;
            }

            FinalizeCompleted(entry);

            // Checked AFTER finalizing, so a budget of zero still makes progress: a pump that can
            // never finalize anything is a load that never completes.
            if (Elapsed() >= budgetSeconds)
            {
                break;
            }
        }

        ReapPending();
    }

    /// Blocks until every load in flight has finalized. For a loading screen or a test, never for
    /// the per-frame path.
    public void WaitAll()
    {
        AssertMainThread();

        // Bounded, because finalizing can start new loads: a composite that binds a child
        // asynchronously adds to the very set being drained.
        for (int guard = 0; guard < 4096; guard++)
        {
            bool outstanding = false;

            if (m_tasks is not null)
            {
                foreach (PendingLoad load in new List<PendingLoad>(m_pending.Values))
                {
                    if (!load.Finalized && load.Task is not null)
                    {
                        outstanding = true;

                        // A pool of no workers runs an unstarted decode here.
                        m_tasks.Wait(load.Task);
                    }
                }
            }

            Pump(double.MaxValue);

            if (m_pending.Count == 0 || !outstanding)
            {
                break;
            }
        }
    }

    // ---- reload ----

    /// Rebuilds a resource, and then everything built from it.
    ///
    /// Holders see the new product without being told: they hold the handle, and the handle is
    /// what changed.
    public void Reload(Guid id)
    {
        List<Guid> visited = [];
        ReloadRecursive(id, visited);
    }

    /// Takes a resource out of service because what it was built from is gone (its record
    /// deleted): the handle is marked Failed and KEPT registered, so a held proxy reads null
    /// rather than dangling, and the product is parked for the frames in flight as a reload's
    /// replaced product is. A record that comes back under the same identity revives this same
    /// handle through Reload (or a later bind, which rebuilds a handle with no product). What was
    /// built from it keeps its edge, so it rebuilds with that reload. An identity with no handle
    /// is left alone.
    public void Evict(Guid id)
    {
        if (!m_handles.TryGetValue(id, out ResourceHandle? handle))
        {
            return;
        }

        // A load in flight would land its product after this and undo it, so it is finished
        // first, as a synchronous bind of it would be.
        if (handle.State == ResourceState.Pending)
        {
            CompletePending(id);
        }

        ClearForwardDependencies(id);
        Bury(handle.Detach(null));
        m_productGeneration++; // a holder's product changed
        handle.SetState(ResourceState.Failed);
    }

    /// Drops a product without dropping its handle, so proxies stay valid and the next bind
    /// rebuilds in place.
    public void Flush(Guid id)
    {
        if (m_handles.TryGetValue(id, out ResourceHandle? handle))
        {
            handle.Replace(null);
            m_productGeneration++; // a holder's product changed
            handle.SetState(ResourceState.Unloaded);
        }
    }

    // ---- releasing what nothing holds ----

    /// The collections a loaded resource nothing holds stays loaded for before it is released (0:
    /// never). A spawn by id that holds nothing between spawns finds it still loaded; one left
    /// alone this long is unloaded, and a later bind builds it again.
    public void SetUnusedFrames(uint frames) => m_unusedFrames = frames;

    /// Adds a holder, asked before anything is released to add the ids it uses to the set it is
    /// handed. The id removes it.
    public ulong AddHolder(Action<HashSet<Guid>> holder)
    {
        ArgumentNullException.ThrowIfNull(holder);
        m_holders.Add((m_nextHolderId, holder));
        return m_nextHolderId++;
    }

    public void RemoveHolder(ulong id)
    {
        for (int i = 0; i < m_holders.Count; i++)
        {
            if (m_holders[i].Id == id)
            {
                m_holders.RemoveAt(i);
                return;
            }
        }
    }

    /// Releases a handle nothing outside the cache is holding, and returns whether it did.
    ///
    /// "Nothing outside" is the handle's hold count, which a stored proxy or a ResourceHold
    /// raises. Beef asked the same question of its weak reference count, where the cache itself
    /// counted as one.
    public bool Purge(Guid id)
    {
        if (!m_handles.TryGetValue(id, out ResourceHandle? handle))
        {
            return false;
        }

        if (handle.Holds > 0)
        {
            return false;
        }

        _ = m_handles.Remove(id);
        ClearForwardDependencies(id);
        handle.Dispose();
        return true;
    }

    /// Every cached resource nothing outside is holding. Returns how many went.
    public int PurgeUnreferenced()
    {
        List<Guid> candidates = [];
        foreach (KeyValuePair<Guid, ResourceHandle> entry in m_handles)
        {
            if (entry.Value.Holds == 0)
            {
                candidates.Add(entry.Key);
            }
        }

        int purged = 0;
        foreach (Guid id in candidates)
        {
            if (Purge(id))
            {
                purged++;
            }
        }

        return purged;
    }

    /// What a resource consumed when it was last built.
    public void GetDependencies(Guid id, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        outIds.Clear();
        if (m_dependencies.TryGetValue(id, out List<Guid>? edges))
        {
            outIds.AddRange(edges);
        }
    }

    /// What was built from a resource, which is what a reload has to follow.
    public void GetDependents(Guid id, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        outIds.Clear();
        if (m_dependents.TryGetValue(id, out List<Guid>? edges))
        {
            outIds.AddRange(edges);
        }
    }

    // ---- diagnostics ----

    /// Whether a factory is registered for a product type.
    public bool HasFactory(ulong productTypeId) => m_factories.ContainsKey(productTypeId);

    /// The identities the cache holds a handle for but no product.
    ///
    /// What editor tooling cooks from: a bind that failed because nothing has built that resource
    /// yet leaves a handle behind, and the list of those IS the work queue. They heal off the list
    /// as they build, so a cook run empties it rather than being told separately what to do.
    public void CollectUnresolved(List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        foreach (KeyValuePair<Guid, ResourceHandle> entry in m_handles)
        {
            if (entry.Value.Product is null)
            {
                outIds.Add(entry.Key);
            }
        }
    }

    /// Appends the ids reached from `roots`, the roots and what their builds bound in turn, that
    /// were requested but have no product: what a view built over those roots still misses,
    /// including references only a product names (a terrain's splat weights).
    public void CollectUnresolvedUnder(IReadOnlyList<Guid> roots, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(outIds);

        HashSet<Guid> visited = [];
        Queue<Guid> queue = new Queue<Guid>(roots);
        while (queue.Count > 0)
        {
            Guid id = queue.Dequeue();
            if (!visited.Add(id))
            {
                continue;
            }

            // Never bound: nothing it built, nothing it waits on.
            if (!m_handles.TryGetValue(id, out ResourceHandle? handle))
            {
                continue;
            }

            if (handle.Product is null)
            {
                outIds.Add(id);
            }

            if (m_dependencies.TryGetValue(id, out List<Guid>? dependencies))
            {
                foreach (Guid dependency in dependencies)
                {
                    queue.Enqueue(dependency);
                }
            }
        }
    }

    /// What the cache is holding, one row per product type, unsorted.
    ///
    /// Measure before designing eviction. Unreferenced counts the handles whose product exists and
    /// that NOTHING outside the cache holds, which is exactly what a purge would release.
    public void ReportLiveProducts(List<LiveProductRow> outRows)
    {
        ArgumentNullException.ThrowIfNull(outRows);

        outRows.Clear();

        foreach (ResourceHandle handle in m_handles.Values)
        {
            int rowIndex = -1;
            for (int i = 0; i < outRows.Count; i++)
            {
                if (outRows[i].ProductTypeId == handle.ProductTypeId)
                {
                    rowIndex = i;
                    break;
                }
            }

            if (rowIndex < 0)
            {
                outRows.Add(new LiveProductRow { ProductTypeId = handle.ProductTypeId });
                rowIndex = outRows.Count - 1;
            }

            LiveProductRow row = outRows[rowIndex];

            if (handle.State == ResourceState.Pending)
            {
                row.Pending++;
            }
            else if (handle.Product is not null)
            {
                row.Live++;

                // Cache-only is a question about the HOLD count: a stored proxy raises it, and
                // the cache itself does not.
                if (handle.Holds == 0)
                {
                    row.Unreferenced++;
                }
            }
            else
            {
                row.Failed++;
            }

            outRows[rowIndex] = row;
        }
    }

    // ---- garbage ----

    /// Ages the parked products and releases the ones no frame can still be referencing, then
    /// releases what nothing has held for UnusedFrames collections.
    ///
    /// Ticked once a frame by the host. Without it a hot reload frees a product's GPU objects
    /// while a frame that was recorded against them is still executing.
    public void CollectGarbage()
    {
        // Taken OUT of the member first. Releasing a product runs its Dispose, which can RE-ENTER
        // the manager: a dying composite drops its child proxies, and that bookkeeping can park
        // more products. Mutating the list a loop is walking is the crash a mass reload produces,
        // when hundreds of products age out together.
        List<Grave> graves = [.. m_graveyard];
        m_graveyard.Clear();

        List<object> dropped = [];
        foreach (Grave grave in graves)
        {
            if (grave.FramesLeft <= 1)
            {
                if (grave.Product is not null)
                {
                    dropped.Add(grave.Product);
                }

                continue;
            }

            m_graveyard.Add(new Grave
            {
                Product = grave.Product,
                FramesLeft = grave.FramesLeft - 1,
            });
        }

        // Released only after the walk, so a Dispose that parks something new adds to the NEXT
        // collection rather than to the one in progress.
        foreach (object product in dropped)
        {
            (product as IDisposable)?.Dispose();
        }

        ReleaseUnused();
    }

    /// Ends the decodes still out, so none is holding this manager when it goes, then releases
    /// every handle and everything parked.
    ///
    /// Beef did this in a destructor. The product release is the reason this is explicit: a
    /// product owns GPU objects, and the host tears those down right after.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        // One not yet started is dropped, one running is waited for. Their results are discarded
        // rather than finalized, because finalizing would touch factories and the GPU during
        // teardown.
        if (m_tasks is not null)
        {
            foreach (PendingLoad load in m_pending.Values)
            {
                load.Task?.Cancel();
            }

            foreach (PendingLoad load in m_pending.Values)
            {
                if (load.Task is not null)
                {
                    m_tasks.Wait(load.Task);
                }
            }
        }

        m_pending.Clear();

        lock (m_completedLock)
        {
            foreach (CompletedDecode entry in m_completed)
            {
                (entry.Decoded as IDisposable)?.Dispose();
            }

            m_completed.Clear();
        }

        foreach (ResourceHandle handle in m_handles.Values)
        {
            handle.Dispose();
        }

        m_handles.Clear();

        // Whatever is still parked goes now: there is no next frame to wait for, and the GPU
        // objects it was being kept alive for are being torn down too.
        foreach (Grave grave in m_graveyard)
        {
            (grave.Product as IDisposable)?.Dispose();
        }

        m_graveyard.Clear();
        m_dependencies.Clear();
        m_dependents.Clear();
    }

    /// The registered factory whose cooked form is stored as this type name, or null.
    private IResourceFactory? FactoryReading(string storedTypeName)
    {
        foreach (IResourceFactory factory in m_factories.Values)
        {
            Type? type = factory.CookedType;
            if (type is null)
            {
                continue;
            }

            if (type.FullName == storedTypeName)
            {
                return factory;
            }
        }

        return null;
    }

    /// Whether a loaded resource is held: a stored proxy (the hold count), a load in flight, or a
    /// dependent built from it that is loaded. The holders are asked separately, once, for the
    /// resources this finds unheld for long enough.
    private bool IsHeld(Guid id, ResourceHandle handle)
    {
        if (handle.Holds > 0 || handle.State == ResourceState.Pending
            || m_pending.ContainsKey(id))
        {
            return true;
        }

        if (m_dependents.TryGetValue(id, out List<Guid>? dependents))
        {
            foreach (Guid dependent in dependents)
            {
                if (m_handles.TryGetValue(dependent, out ResourceHandle? parent)
                    && (parent.Product is not null || parent.State == ResourceState.Pending))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// Releases the loaded resources nothing has held for UnusedFrames collections: each one's
    /// product is parked for the frames in flight and its handle KEPT, empty and Unloaded, so a
    /// reference that still points at it reads null and a later bind builds it again in place.
    /// Releasing a product drops its own edges, so what it was built from follows in later
    /// collections.
    private void ReleaseUnused()
    {
        if (m_unusedFrames == 0)
        {
            return;
        }

        List<Guid> due = [];
        foreach (KeyValuePair<Guid, ResourceHandle> entry in m_handles)
        {
            if (entry.Value.Product is null || IsHeld(entry.Key, entry.Value))
            {
                _ = m_unused.Remove(entry.Key);
                continue;
            }

            uint idle = m_unused.TryGetValue(entry.Key, out uint seen) ? seen + 1 : 1;
            m_unused[entry.Key] = idle;

            if (idle >= m_unusedFrames)
            {
                due.Add(entry.Key);
            }
        }

        if (due.Count == 0)
        {
            return;
        }

        // The holders, asked once for the whole batch.
        HashSet<Guid> held = [];
        foreach ((ulong Id, Action<HashSet<Guid>> Fn) holder in m_holders)
        {
            holder.Fn(held);
        }

        foreach (Guid id in due)
        {
            _ = m_unused.Remove(id);

            if (held.Contains(id) || !m_handles.TryGetValue(id, out ResourceHandle? handle))
            {
                continue;
            }

            ClearForwardDependencies(id);
            Bury(handle.Detach(null));
            m_productGeneration++; // a holder's product changed
            handle.SetState(ResourceState.Unloaded);
        }
    }

    private void Bury(object? product)
    {
        if (product is null)
        {
            return;
        }

        m_graveyard.Add(new Grave { Product = product, FramesLeft = GraveFrames });
    }

    private void BuildInto(ResourceHandle handle, ulong productTypeId, Guid id)
    {
        // A rebuild may resolve different children than last time, so the old outgoing edges go
        // and are recorded fresh during this build.
        ClearForwardDependencies(id);
        handle.SetProductTypeId(productTypeId);

        // Parked rather than released: a GPU product owns views and buffers that frames still in
        // flight may reference, and freeing it the instant a hot reload lands is a use after free
        // on the GPU side. CollectGarbage releases it a few frames later.
        Bury(handle.Detach(null));
        m_productGeneration++; // a holder's product changed

        Instance? instance = m_database.GetInstance(id);
        if (instance is null)
        {
            // A broken reference rather than a wiring mistake: the identity names nothing in the
            // database. Named, because a silently null handle is very hard to diagnose from the
            // symptom. One the host says only waits to be built (an editor's first cook) the host
            // reports, once, rather than each bind.
            if (m_awaitsBuild is not null && m_awaitsBuild(id))
            {
                GlobalLogger.Log(LogLevel.Debug,
                    $"Resource: bind waits, {id} is not built yet");
                handle.SetState(ResourceState.Unbuilt);
                return;
            }

            GlobalLogger.Log(LogLevel.Warning,
                $"Resource: bind failed, no content instance for {id}");
            handle.SetState(ResourceState.Failed);
            return;
        }

        if (!m_factories.TryGetValue(productTypeId, out IResourceFactory? factory))
        {
            // A HOST wiring error, not a data error: nothing registered a factory for this
            // product type.
            if (ReportsMissingFactories)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Resource: no factory registered for product type {productTypeId}");
            }

            handle.SetState(ResourceState.Failed);
            return;
        }

        m_buildStack.Add(id);
        object? product = factory.Create(this, instance);
        m_buildStack.RemoveAt(m_buildStack.Count - 1);

        handle.Replace(product);
        m_productGeneration++; // a holder's product changed
        handle.SetState(product is not null ? ResourceState.Ready : ResourceState.Failed);
    }

    private void ReloadRecursive(Guid id, List<Guid> visited)
    {
        // The guard is against cycles, which a composite resource graph can have.
        if (visited.Contains(id))
        {
            return;
        }

        visited.Add(id);

        if (m_handles.TryGetValue(id, out ResourceHandle? handle))
        {
            // A decode in flight read the content before this reload: it is cancelled, or it
            // would land after the rebuild and put the old product back. Cancelled rather than
            // waited for, so a dependent reloading as a child settles never stalls on its own
            // decode.
            if (m_pending.TryGetValue(id, out PendingLoad? pending))
            {
                pending.Superseded = true;
            }

            BuildInto(handle, handle.ProductTypeId, id);
        }

        // Snapshotted, because rebuilding a dependent rewrites the very list being walked.
        List<Guid> dependents = [];
        GetDependents(id, dependents);

        foreach (Guid dependent in dependents)
        {
            ReloadRecursive(dependent, visited);
        }
    }

    // ---- asynchronous internals ----

    private void StartAsyncBuild(ResourceHandle handle, ulong productTypeId, Guid id)
    {
        handle.SetProductTypeId(productTypeId);

        Instance? instance = m_database.GetInstance(id);
        _ = m_factories.TryGetValue(productTypeId, out IResourceFactory? factory);

        // Anything missing, and this is just a synchronous build.
        if (m_tasks is null || instance is null || factory is null || !factory.SupportsAsync)
        {
            BuildInto(handle, productTypeId, id);
            return;
        }

        handle.Replace(null);
        m_productGeneration++; // a holder's product changed
        handle.SetState(ResourceState.Pending);

        // A rebuild resolves its children again, so the old edges go now.
        ClearForwardDependencies(id);

        PendingLoad pending = new PendingLoad
        {
            Handle = handle,
            Id = id,
            Serial = ++m_loadSerial,
        };

        ulong serial = pending.Serial;
        m_pending[id] = pending;

        // The task touches only what is safe to touch from a worker: the factory and instance,
        // which outlive the load, and the identity by value. It never reads the handle or either
        // map; those stay on the main thread. The result is handed back through the locked list,
        // and this manager's own Pump finalizes it, so the task needs no completion of the pool's.
        // Its handle lets WaitAll and the synchronous upgrade wait on this decode.
        pending.Task = m_tasks.Submit(instance.Name, context =>
        {
            object? decoded = factory.DecodeStage(instance);

            lock (m_completedLock)
            {
                m_completed.Add(new CompletedDecode
                {
                    Id = id,
                    Serial = serial,
                    Handle = handle,
                    Factory = factory,
                    Decoded = decoded,
                });
            }

            return Result.Ok;
        });
    }

    /// Turns one decoded entry into its product, on the main thread.
    private void FinalizeCompleted(CompletedDecode entry)
    {
        // A decode whose load was replaced (another load of the id began) or superseded (a reload
        // built the product since) is dropped: landing, it would put back what the newer build
        // replaced.
        if (!m_pending.TryGetValue(entry.Id, out PendingLoad? current)
            || current.Serial != entry.Serial || current.Superseded)
        {
            if (current is not null && current.Serial == entry.Serial)
            {
                current.Finalized = true;
            }

            (entry.Decoded as IDisposable)?.Dispose();
            return;
        }

        object? product = null;
        if (entry.Decoded is not null)
        {
            // On the build stack, so a child bound during finalize records its edge.
            m_buildStack.Add(entry.Id);
            product = entry.Factory.FinalizeStage(this, entry.Decoded);
            m_buildStack.RemoveAt(m_buildStack.Count - 1);
        }

        entry.Handle.Replace(product);
        m_productGeneration++; // a holder's product changed
        entry.Handle.SetState(product is not null ? ResourceState.Ready : ResourceState.Failed);

        if (m_pending.TryGetValue(entry.Id, out PendingLoad? record))
        {
            record.Finalized = true;
        }

        if (product is null)
        {
            return;
        }

        // On the MAIN thread, because this runs inside Pump: a callback that touches the scene or
        // the renderer has to, and a decode thread cannot. Fired before the dependents cascade, so
        // a caller waiting on this resource sees it ready before anything built from it starts
        // rebuilding.
        entry.Handle.FireOnReady();

        // A child settling revives whatever was built while it was still pending, through the same
        // edge a reload uses. A composite built against a child that had no product yet is
        // rebuilt now that there is one, so the result composes rather than staying half empty.
        List<Guid> dependents = [];
        GetDependents(entry.Id, dependents);

        if (dependents.Count == 0)
        {
            return;
        }

        // The rebuild runs with ASYNC binds on whatever the caller's mode is. A material reloading
        // for its first texture must not block complete its other, still pending textures: a
        // synchronous bind of a pending id waits out that decode and then finalizes everything
        // decoded so far, which reloads more materials, nested. Pending slots stay skipped, and
        // each one reloads again when it settles, which is the pop the composition is designed
        // around.
        bool previousAsync = m_asyncBinds;
        m_asyncBinds = true;

        try
        {
            foreach (Guid dependent in dependents)
            {
                Reload(dependent);
            }
        }
        finally
        {
            m_asyncBinds = previousAsync;
        }
    }

    /// Completes a load in flight and finalizes it, for a synchronous bind of an identity that is
    /// still decoding.
    private void CompletePending(Guid id)
    {
        if (m_pending.TryGetValue(id, out PendingLoad? record) && m_tasks is not null
            && record.Task is not null)
        {
            m_tasks.Wait(record.Task); // a pool of no workers runs it here
        }

        // Finalize THIS id alone. Draining every decoded entry here, which an unbounded Pump does,
        // made one synchronous bind pay for the whole burst's finalizes, GPU uploads included, on
        // the caller's thread; the rest keep their turn in Pump.
        CompletedDecode entry = default;
        bool have = false;

        lock (m_completedLock)
        {
            for (int i = 0; i < m_completed.Count; i++)
            {
                if (m_completed[i].Id == id)
                {
                    entry = m_completed[i];
                    m_completed.RemoveAt(i);
                    have = true;
                    break;
                }
            }
        }

        if (have)
        {
            FinalizeCompleted(entry);
            ReapPending();
            return;
        }

        // Not in the completed queue, which a foreign wait racing it can cause: drain.
        Pump(double.MaxValue);
    }

    /// Runs one queued decode on this thread, for a pool with no workers.
    private bool DriveOneInlineDecode()
    {
        foreach (PendingLoad load in new List<PendingLoad>(m_pending.Values))
        {
            if (!load.Finalized && load.Task is not null && !load.Task.IsEnded)
            {
                m_tasks!.Wait(load.Task);
                return true;
            }
        }

        return false;
    }

    /// Drops the records of loads that have finalized and whose decode has ended. Finalized alone
    /// is not enough: the worker queues its result under the completed lock and is still on its
    /// way out when the main thread can already take the result.
    private void ReapPending()
    {
        List<Guid> done = [];
        foreach (KeyValuePair<Guid, PendingLoad> entry in m_pending)
        {
            if (entry.Value.Finalized && (entry.Value.Task is null || entry.Value.Task.IsEnded))
            {
                done.Add(entry.Key);
            }
        }

        foreach (Guid id in done)
        {
            _ = m_pending.Remove(id);
        }
    }

    /// Finalizing touches factories and, through them, the GPU. Both belong to one thread.
    private void AssertMainThread() =>
        Debug.Assert(Environment.CurrentManagedThreadId == m_mainThreadId,
            "the resource manager must be pumped on the thread that created it");

    // ---- dependency edges ----

    private void RecordDependency(Guid dependent, Guid dependency)
    {
        if (dependent == dependency)
        {
            return;
        }

        AddEdge(m_dependencies, dependent, dependency);
        AddEdge(m_dependents, dependency, dependent);
    }

    /// Drops a resource's outgoing edges and the matching reverse entries.
    private void ClearForwardDependencies(Guid id)
    {
        if (!m_dependencies.TryGetValue(id, out List<Guid>? edges))
        {
            return;
        }

        foreach (Guid dependency in edges)
        {
            if (m_dependents.TryGetValue(dependency, out List<Guid>? reverse))
            {
                _ = reverse.Remove(id);
            }
        }

        edges.Clear();
    }

    private static void AddEdge(Dictionary<Guid, List<Guid>> map, Guid key, Guid value)
    {
        if (!map.TryGetValue(key, out List<Guid>? edges))
        {
            edges = [];
            map[key] = edges;
        }

        if (!edges.Contains(value))
        {
            edges.Add(value);
        }
    }
}
