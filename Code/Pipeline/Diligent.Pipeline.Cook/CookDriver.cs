using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Pipeline.Cook;

/// Plans and runs a cook.
///
/// The split into a plan and an execution, and the further split of the execution into a MAIN
/// THREAD phase and a worker phase, is not decoration. The content databases' group trees and
/// identity indices are not safe to touch from two threads, so everything that mutates them happens
/// in one place, on the thread that owns them, before any worker starts.
///
/// The incident behind that: planning and sweeping on the worker while the main thread imported and
/// deleted produced garbage deserialisation, and it looked like a content corruption bug rather
/// than a race.
public sealed partial class CookDriver
{
    /// The depth past which a read dependency chain is treated as a cycle.
    private const int MaxDepth = 64;

    private readonly ContentDatabase m_sourceDb;
    private readonly ContentDatabase m_cookedDb;
    private readonly BuilderRegistry m_builders;

    /// Nullable: a project whose data is all embedded has no source files.
    private readonly IFileSystem? m_sources;

    /// Nullable: a one shot cook and a test both run without persistence.
    private readonly IFileSystem? m_cache;

    /// BORROWED from the caller: the cook fans its own asset batch out over this, and hands it to
    /// every build through the context so a builder whose work splits, a texture's block rows, uses
    /// it rather than standing up a pool per asset.
    private readonly JobSystem? m_jobs;

    private readonly CookDb m_db = new CookDb();

    private readonly Dictionary<Guid, ulong> m_recipeMemo = [];
    private readonly Dictionary<Guid, List<CookFileMemo>> m_pendingMemos = [];

    /// The lock the worker phase takes to touch a record, which the Beef held as a Monitor.
    private readonly object m_recordLock = new object();

    private CookTarget m_target = CookTarget.Host;

    /// SetHeldBack; null: nothing held back.
    private Func<Instance, bool>? m_heldBack;

    /// SetHeldBackRoots.
    private readonly List<Guid> m_heldBackRoots = [];

    /// SetRecipeSalt; null: nothing folded.
    private Func<Instance, ulong>? m_recipeSalt;

    private ContentDatabase? m_hostCookedDb;
    private CookDb? m_hostRecords;

    public CookDriver(ContentDatabase sourceDb, ContentDatabase cookedDb,
        BuilderRegistry builders, IFileSystem? sourcesMount, IFileSystem? cacheMount,
        JobSystem? jobs = null)
    {
        m_sourceDb = sourceDb;
        m_cookedDb = cookedDb;
        m_builders = builders;
        m_sources = sourcesMount;
        m_cache = cacheMount;
        m_jobs = jobs;

        if (m_cache != null)
        {
            m_db.Load(m_cache);
        }
    }

    public CookDb Db => m_db;

    /// Records a whole-project Plan holds back (a plugin's content in the editor): one is planned
    /// only when the dependencies of what is planned reach it, or when it has a cook record (it
    /// cooked before, reached or shown), which keeps it fresh. PlanFor plans what it is asked for
    /// whatever this says. Null (the default), nothing is held back.
    public void SetHeldBack(Func<Instance, bool>? heldBack) => m_heldBack = heldBack;

    /// Records a held-back Plan treats as reached though nothing it plans refers to them (what the
    /// project's or a plugin's settings name), with what they reach in turn. Copied.
    public void SetHeldBackRoots(ReadOnlySpan<Guid> roots)
    {
        m_heldBackRoots.Clear();
        m_heldBackRoots.AddRange(roots);
    }

    /// A value folded into each record's recipe (a plugin's version, for its content), so a change
    /// to it cooks the record again. Null (the default) folds nothing.
    public void SetRecipeSalt(Func<Instance, ulong>? salt) => m_recipeSalt = salt;

    /// The export target this driver cooks for.
    ///
    /// It SALTS the recipe of a variant builder, so a texture re-cooks per target, and reaches every
    /// build through the context. Set it before planning.
    public CookTarget Target
    {
        get => m_target;
        set => m_target = value;
    }

    /// The reusable per target cook step: cooks `sourceDb` for `target` into `targetCookedDb`,
    /// carrying platform invariant products forward from the already cooked host database, gated by
    /// the host's records, instead of cooking them again. `targetCache` is the target's own cook
    /// records mount. The cooker's --target and the web export both drive this; `force` re-cooks
    /// everything.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads and writes assets through the serializable registry; see open question 6.")]
    public static void CookForTarget(ContentDatabase sourceDb, ContentDatabase targetCookedDb,
        ContentDatabase hostCookedDb, CookDb hostRecords, BuilderRegistry builders,
        IFileSystem? sources, IFileSystem? targetCache, CookTarget target, CookStats outStats,
        JobSystem? jobs = null, bool force = false, CookProgress? progress = null)
    {
        CookDriver driver = new CookDriver(sourceDb, targetCookedDb, builders, sources,
            targetCache, jobs)
        {
            Target = target,
        };
        driver.SetCopyForwardSource(hostCookedDb, hostRecords);
        CookPlan plan = new CookPlan();
        driver.Plan(plan, force);
        driver.Execute(plan, outStats, progress);
    }

    /// Turns on platform invariant copy forward: cooking a per target database, an INVARIANT product
    /// whose recipe matches the host's is copied rather than cooked again.
    ///
    /// The host's already loaded records are what gate the copy: matching recipes on an unsalted
    /// builder mean identical inputs, so the host's bytes are exactly what this cook would produce.
    public void SetCopyForwardSource(ContentDatabase hostCookedDb, CookDb hostRecords)
    {
        m_hostCookedDb = hostCookedDb;
        m_hostRecords = hostRecords;
    }

    // ==================== planning ====================

    /// The dirty set for the whole project, plus the orphans.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A plan reads assets through the serializable registry; see open question 6.")]
    public void Plan(CookPlan outPlan, bool force = false)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        m_recipeMemo.Clear();
        ClearScans();

        List<Instance> instances = [];
        CollectInstances(m_sourceDb.RootGroup, instances);

        Dictionary<Guid, int> levels = [];
        if (m_heldBack == null)
        {
            foreach (Instance instance in instances)
            {
                PlanInstance(instance, force, outPlan, levels, null);
            }
        }
        else
        {
            // What is not held back plans, and so does a held-back record that cooked before; the
            // rest waits until the dependencies of what planned reach it.
            Dictionary<Guid, Instance> waiting = [];
            List<Guid> queue = [.. m_heldBackRoots];
            foreach (Instance instance in instances)
            {
                if (m_heldBack(instance) && (m_db.Find(instance.Id) == null))
                {
                    waiting[instance.Id] = instance;
                    continue;
                }

                AssetDependencies deps = new AssetDependencies();
                PlanInstance(instance, force, outPlan, levels, deps);
                queue.AddRange(deps.Reads);
                queue.AddRange(deps.References);
            }

            for (int head = 0; (head < queue.Count) && (waiting.Count != 0); head++)
            {
                if (!waiting.Remove(queue[head], out Instance? reached))
                {
                    continue;
                }

                AssetDependencies deps = new AssetDependencies();
                PlanInstance(reached, force, outPlan, levels, deps);
                queue.AddRange(deps.Reads);
                queue.AddRange(deps.References);
            }

            outPlan.HeldBack = waiting.Count;
        }

        SortByLevel(outPlan.Dirty);

        // The orphan sweep: records whose source instance is gone.
        m_db.ForEach(record =>
        {
            if (m_sourceDb.GetInstance(record.Source) == null)
            {
                outPlan.Orphans.Add(record.Source);
            }
        });
    }

    /// A SCOPED plan: the requested roots plus their dependency closure, transitively, so a
    /// material's textures cook with it.
    ///
    /// `force` re-cooks the ROOTS whatever their state; a dependency reached through the closure
    /// keeps its normal clean check. No orphan sweep, which is a whole project concern. This is what
    /// lets a large project cook one group at a time rather than all of it.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A plan reads assets through the serializable registry; see open question 6.")]
    public void PlanFor(ReadOnlySpan<Guid> roots, CookPlan outPlan, bool force = false)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        m_recipeMemo.Clear();
        ClearScans();

        List<Guid> queue = [];
        foreach (Guid id in roots)
        {
            queue.Add(id);
        }

        Dictionary<Guid, int> levels = [];
        int head = 0;
        while (head < queue.Count)
        {
            Guid id = queue[head++];
            if (outPlan.Reachable.Contains(id))
            {
                continue;
            }

            outPlan.Reachable.Add(id);

            Instance? instance = m_sourceDb.GetInstance(id);
            if (instance == null)
            {
                continue;
            }

            bool isRoot = false;
            foreach (Guid root in roots)
            {
                if (root == id)
                {
                    isRoot = true;
                    break;
                }
            }

            AssetDependencies deps = new AssetDependencies();
            PlanInstance(instance, force && isRoot, outPlan, levels, deps);
            foreach (Guid dep in deps.Reads)
            {
                queue.Add(dep);
            }

            foreach (Guid dep in deps.References)
            {
                queue.Add(dep);
            }
        }

        SortByLevel(outPlan.Dirty);
    }

    private static void CollectInstances(Group? group, List<Instance> outInstances)
    {
        if (group == null)
        {
            return;
        }

        foreach (Instance instance in group.Instances)
        {
            outInstances.Add(instance);
        }

        foreach (Group child in group.Groups)
        {
            CollectInstances(child, outInstances);
        }
    }

    /// Scans one source instance and appends it when dirty.
    ///
    /// `outDeps`, when given, receives its dependencies even if it was CLEAN: a scoped plan walks
    /// the closure through clean items too, since something dirty may sit beneath one.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A plan reads assets through the serializable registry; see open question 6.")]
    private void PlanInstance(Instance instance, bool force, CookPlan plan,
        Dictionary<Guid, int> levels, AssetDependencies? outDeps)
    {
        IAssetBuilder? builder = m_builders.FindByTypeName(instance.TypeName);
        if (builder == null)
        {
            if (m_builders.IsStaged(instance.TypeName))
            {
                plan.Staged++;
            }
            else
            {
                plan.Unbuildable++;
            }

            return;
        }

        CookItem item = new CookItem
        {
            Source = instance.Id,
            Path = instance.GetPath(),
            Builder = builder,
        };

        PlannedScan scan = ScanOf(instance, builder);
        if (!scan.Readable)
        {
            if (scan.NotAsset)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Cook: '{item.Path}' has a builder but is not an asset");
            }
            else
            {
                // An unknown type identity, or a source written under a data version this build
                // does not support. The STORED identity goes into the message so the failure is
                // debuggable from the log alone.
                string why = "failed to deserialize. Its stored type is "
                    + $"'{instance.TypeName}' and its identity {instance.Id}, which usually means "
                    + "an unknown type name or a stale record. Delete and re-import if re-cooking "
                    + "does not recover it";
                GlobalLogger.Log(LogLevel.Warning, $"Cook: '{item.Path}' {why}");
            }

            plan.Unreadable++;
            return;
        }

        CopyDeps(scan.Deps, item.Deps);
        item.Scan.CopyFrom(scan.Memo);
        if (outDeps != null)
        {
            CopyDeps(item.Deps, outDeps);
        }

        item.RecipeHash = ComputeRecipe(instance, builder, scan, 0);
        item.Level = ReadDepth(item.Source, item.Deps, levels, 0);

        CookRecord? record = m_db.Find(item.Source);
        bool productExists = m_cookedDb.GetInstance(item.Source) != null;

        // A skipped record is clean while its recipe holds: what its builder waits for is in the
        // recipe (IAssetBuilder.Build), so it cooks once that arrives, not at every cook.
        bool clean = !force && (record != null) && !record.Failed
            && (record.RecipeHash == item.RecipeHash) && (productExists || record.Skipped);
        if (clean)
        {
            // Nothing cooks, so the record keeps what this plan learnt here.
            record!.Scan.CopyFrom(item.Scan);
            plan.UpToDate++;
            return;
        }

        // The build needs the object, which the plan does not keep.
        item.AssetObject = instance.ReadObject();
        if (item.AssetObject is not Asset)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Cook: '{item.Path}' did not read for its build");
            plan.Unreadable++;
            return;
        }

        plan.Dirty.Add(item);
    }
}
