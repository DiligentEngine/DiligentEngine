using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook;

/// The driver's execution half, split from the planning half by concern rather than by thread.
public sealed partial class CookDriver
{
    /// Plan then build, for a caller that has no worker to hand: a command line, or a test.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads and writes assets through the serializable registry; see open question 6.")]
    public void Execute(CookPlan plan, CookStats outStats, CookProgress? progress = null)
    {
        PrepareProducts(plan);
        ExecuteBuilds(plan, outStats, progress);
    }

    /// The FIRST phase, which MUST run on the thread that owns the content databases.
    ///
    /// It sweeps orphans, pre-creates every product instance, and snapshots the source pointers the
    /// builds will read. All of that mutates the databases' group trees and identity indices, which
    /// are not safe to touch from a worker while the main thread is importing or deleting.
    public void PrepareProducts(CookPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        foreach (Guid orphan in plan.Orphans)
        {
            if (m_cookedDb.GetInstance(orphan) != null)
            {
                _ = m_cookedDb.DeleteInstance(orphan);
            }

            m_db.Remove(orphan);
            plan.OrphansSweptCount++;
        }

        foreach (CookItem item in plan.Dirty)
        {
            item.Product = EnsureProduct(item);
            item.SourceInstance = m_sourceDb.GetInstance(item.Source);
            item.CopiedForward = TryCopyForward(item);
        }
    }

    /// The SECOND phase, which is worker safe: builds only.
    ///
    /// No database queries happen here, every instance pointer having been snapshotted above. A
    /// worker reads the instances it was handed and writes its own product's files.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A build writes its product through the serializable registry; see open question 6.")]
    public void ExecuteBuilds(CookPlan plan, CookStats outStats, CookProgress? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(outStats);

        outStats.OrphansSwept = plan.OrphansSweptCount;

        CookItemOutcome[] results = new CookItemOutcome[plan.Dirty.Count];

        int done = 0;
        int begin = 0;
        while (begin < plan.Dirty.Count)
        {
            // The half open range of this dependency level.
            int end = begin;
            while ((end < plan.Dirty.Count)
                && (plan.Dirty[end].Level == plan.Dirty[begin].Level))
            {
                end++;
            }

            // A copied forward item was filled in on the main thread, so it skips the worker build
            // entirely and counts as succeeded.
            if ((m_jobs != null) && ((end - begin) > 1))
            {
                int first = begin;
                m_jobs.ParallelFor(end - begin, i =>
                {
                    CookItem item = plan.Dirty[first + i];
                    results[first + i] = item.CopiedForward ? CookItemOutcome.Built : CookOne(item);
                });
            }
            else
            {
                for (int i = begin; i < end; i++)
                {
                    results[i] = plan.Dirty[i].CopiedForward
                        ? CookItemOutcome.Built
                        : CookOne(plan.Dirty[i]);
                }
            }

            for (int i = begin; i < end; i++)
            {
                bool built = results[i] == CookItemOutcome.Built;
                if (results[i] == CookItemOutcome.Failed)
                {
                    outStats.Failed++;
                }
                else if (results[i] == CookItemOutcome.Skipped)
                {
                    outStats.Skipped++;
                }
                else if (plan.Dirty[i].CopiedForward)
                {
                    outStats.CopiedForward++;
                }
                else
                {
                    outStats.Cooked++;
                }

                if (built)
                {
                    outStats.CookedProducts.Add(plan.Dirty[i].Source);
                }

                done++;
                progress?.OnItem?.Invoke(done, plan.Dirty.Count, plan.Dirty[i].Path, results[i]);
            }

            begin = end;
        }

        if (m_cache != null)
        {
            if (!m_db.Save(m_cache).IsOk)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Cook: the pipeline database could not be saved");
            }
        }
    }

    private static void SortByLevel(List<CookItem> items)
    {
        // An insertion sort, which is STABLE: a plan is small and mostly ordered already, and
        // stability is what keeps two items at the same level in registration order.
        for (int i = 1; i < items.Count; i++)
        {
            int j = i;
            while ((j > 0) && (items[j - 1].Level > items[j].Level))
            {
                (items[j - 1], items[j]) = (items[j], items[j - 1]);
                j--;
            }
        }
    }

    /// Carries an invariant product over from the host database when its recipe matches.
    ///
    /// A VARIANT product, a texture, must cook per target and never comes through here. An invariant
    /// one that READS variant content gets a salted read dependency recipe, so its hashes differ and
    /// it correctly cooks again.
    private bool TryCopyForward(CookItem item)
    {
        if ((m_hostCookedDb == null) || (item.Product == null) || (item.Builder == null))
        {
            return false;
        }

        if (item.Builder.Variance != BuildVariance.PlatformInvariant)
        {
            return false;
        }

        CookRecord? hostRecord = m_hostRecords?.Find(item.Source);
        if ((hostRecord == null) || hostRecord.Failed || hostRecord.Skipped
            || (hostRecord.RecipeHash != item.RecipeHash))
        {
            return false;
        }

        if (!m_cookedDb.CopyContentForward(item.Product, m_hostCookedDb, item.Source).IsOk)
        {
            return false;
        }

        // Stamped NOW, on the main thread, so the next target's cook sees it clean.
        StampRecord(item, false, false);
        return true;
    }

    /// The product instance for an item: the mirrored path, the SAME identity, stamped with the
    /// builder's product type.
    ///
    /// Mutates the cooked database, so it belongs to the first phase.
    private Instance? EnsureProduct(CookItem item)
    {
        Type? productType = item.Builder?.ProductType;
        if (productType == null)
        {
            return null;
        }

        string typeName = productType.FullName ?? string.Empty;

        Instance? existing = m_cookedDb.GetInstance(item.Source);
        if (existing != null)
        {
            // An identity guard. A repeated identity across generations can leave this one on a
            // DIFFERENT product type, and writing this item's product into it would cross type the
            // envelope, so a reader would deserialize rubbish. Recreated with the right type
            // instead.
            if (existing.TypeName == typeName)
            {
                return existing;
            }

            _ = m_cookedDb.DeleteInstance(item.Source);
        }

        Instance? source = m_sourceDb.GetInstance(item.Source);
        if (source == null)
        {
            return null;
        }

        Group group = MirrorGroup(source.OwningGroup);

        // The same guard for a NAME collision: creating with an identity returns an existing same
        // named instance whatever ITS identity is, so a stale product from an earlier generation,
        // not yet swept, would silently keep its old one and break the rule that a product carries
        // its source's identity.
        Instance? stale = group.GetInstance(source.Name);
        if ((stale != null) && (stale.Id != item.Source))
        {
            _ = m_cookedDb.DeleteInstance(stale.Id);
        }

        return group.CreateInstanceWithId(item.Source, source.Name, typeName);
    }

    /// Cooks one item into its pre-created product and records what it did. Runs on a WORKER: no
    /// database mutation, only reads and this product's own file writes.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A build writes its product through the serializable registry; see open question 6.")]
    private CookItemOutcome CookOne(CookItem item)
    {
        Instance? source = item.SourceInstance;
        if ((source == null) || (item.AssetObject is not Asset asset) || (item.Product == null)
            || (item.Builder == null))
        {
            return CookItemOutcome.Failed;
        }

        AssetBuildContext context = new AssetBuildContext
        {
            Sources = m_sources,
            Source = source,
            Output = item.Product,

            // A cross reference resolves against cooked products, and a cross asset SOURCE read
            // against envelopes.
            Database = m_cookedDb,
            SourceDatabase = m_sourceDb,
            Serializers = m_cookedDb.Serializers,
            Target = m_target,
            Jobs = m_jobs,
        };

        Result built = item.Builder.Build(asset, context);
        bool ok = built.IsOk;

        // The builder said why.
        bool skipped = !ok && (built.Error == ErrorCode.Unavailable);

        StampRecord(item, !ok && !skipped, skipped);
        if (!ok && !skipped)
        {
            GlobalLogger.Log(LogLevel.Error, $"Cook: '{item.Path}' failed to cook");
        }

        // The source object goes NOW rather than when the plan does: keeping every item's
        // deserialised object alive until the whole cook finished runs a large scene out of memory.
        item.AssetObject = null;
        return ok ? CookItemOutcome.Built
            : (skipped ? CookItemOutcome.Skipped : CookItemOutcome.Failed);
    }

    /// Updates the record for an item. A FAILURE keeps the last good product but stays dirty, since
    /// a failed record never satisfies a clean check.
    private void StampRecord(CookItem item, bool failed, bool skipped)
    {
        lock (m_recordLock)
        {
            CookRecord record = m_db.Upsert(item.Source);
            record.RecipeHash = item.RecipeHash;
            record.Failed = failed;
            record.Skipped = skipped;

            if (m_pendingMemos.Remove(item.Source, out List<CookFileMemo>? pending))
            {
                record.Files.Clear();
                record.Files.AddRange(pending);
            }

            record.Reads.Clear();
            record.Reads.AddRange(item.Deps.Reads);
            record.References.Clear();
            record.References.AddRange(item.Deps.References);
            record.Scan.CopyFrom(item.Scan);
        }
    }

    /// The cooked database group mirroring the source instance's.
    private Group MirrorGroup(Group sourceGroup)
    {
        List<string> chain = [];
        for (Group? walk = sourceGroup; (walk != null) && (walk.Name.Length != 0);
            walk = walk.Parent)
        {
            chain.Add(walk.Name);
        }

        Group group = m_cookedDb.RootGroup;
        for (int i = chain.Count; i > 0; i--)
        {
            group = group.CreateGroup(chain[i - 1])!;
        }

        return group;
    }
}
