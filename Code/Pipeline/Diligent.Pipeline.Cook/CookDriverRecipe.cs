using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Pipeline.Cook;

/// The recipe hash and the dependency depth, which is what decides whether anything cooks at all.
public sealed partial class CookDriver
{
    /// Sorted by their BYTES, which is all determinism needs: the fold must see the same order every
    /// time, and which order that is does not matter.
    private static void SortGuids(List<Guid> guids) =>
        guids.Sort((a, b) =>
        {
            Span<byte> left = stackalloc byte[16];
            Span<byte> right = stackalloc byte[16];
            _ = a.TryWriteBytes(left);
            _ = b.TryWriteBytes(right);
            return left.SequenceCompareTo(right);
        });

    /// An identity's own BYTES rather than its fields: what the fold needs is that a different
    /// identity hashes differently, not which half of it went in first.
    private static ulong HashGuid(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = id.TryWriteBytes(bytes);
        return Hashing.HashBytes(bytes);
    }

    /// Every input folded into one number: the envelope, the source files, the declared streams, the
    /// builder's version, the target where it matters, and the recipes of what this reads.
    ///
    /// Guarded against a read dependency CYCLE by depth rather than by a visited set, because the
    /// memo already collapses a diamond and only a real cycle can reach the limit.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Reads a product type's data version by reflection; see open question 6.")]
    private ulong ComputeRecipe(Instance instance, IAssetBuilder builder, PlannedScan scan,
        int depth)
    {
        if (m_recipeMemo.TryGetValue(instance.Id, out ulong memo))
        {
            return memo;
        }

        if (depth > MaxDepth)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Cook: a read dependency cycle reaches '{instance.GetPath()}'");
            return 0;
        }

        ulong h = Hashing.HashBytes(default);

        // The source envelope, which carries the import settings, the identity and the directory of
        // embedded streams.
        h = RecipeHash.Fold(h, 'E', scan.EnvelopeHash);

        // What the owner folds in for it (a plugin's version, for its content).
        if (m_recipeSalt != null)
        {
            h = RecipeHash.Fold(h, 'P', m_recipeSalt(instance));
        }

        // The source files: the implicit one, then the declared extras in declaration order.
        CookRecord? previous = m_db.Find(instance.Id);
        List<CookFileMemo> memos = [];
        if (scan.FileName.Length != 0)
        {
            h = RecipeHash.Fold(h, 'F', HashSourceFile(scan.FileName, previous, memos));
        }

        foreach (SourcePath file in scan.Deps.Files)
        {
            h = RecipeHash.Fold(h, 'F', HashSourceFile(file.Value, previous, memos));
        }

        m_pendingMemos[instance.Id] = memos;

        // The declared embedded streams, which are sidecar files the envelope's own hash does not
        // cover.
        foreach (ulong streamHash in scan.StreamHashes)
        {
            h = RecipeHash.Fold(h, 'S', streamHash);
        }

        // The builder's own version, which is how a cook logic change forces a re-cook.
        h = RecipeHash.Fold(h, 'V', (ulong)builder.Version);

        // And the data version of what it writes (the product type and its bases): a product format
        // that changes recooks even when the builder's own number is not bumped with it.
        for (Type? product = builder.ProductType; product != null; product = product.BaseType)
        {
            SerializedAttribute? serialized = product.GetCustomAttribute<SerializedAttribute>();
            if (serialized != null)
            {
                h = RecipeHash.Fold(h, 'D', serialized.DataVersion);
            }
        }

        // What the build compiles against (the script surface), when the builder has one.
        ulong environment = builder.EnvironmentHash;
        if (environment != 0)
        {
            h = RecipeHash.Fold(h, 'X', environment);
        }

        // The platform salt, on a VARIANT builder ONLY, so the same source produces a distinct
        // product per target while an invariant one keeps a target independent recipe and can copy
        // forward untouched.
        if (builder.Variance == BuildVariance.PlatformVariant)
        {
            h = RecipeHash.Fold(h, 'T',
                Hashing.HashBytes(System.Text.Encoding.UTF8.GetBytes(m_target.Id)));
        }

        // The reads, SORTED so the fold is deterministic, each chained recursively.
        List<Guid> reads = [];
        reads.AddRange(scan.Deps.Reads);
        SortGuids(reads);
        foreach (Guid read in reads)
        {
            h = RecipeHash.Fold(h, 'R', RecipeOf(read, depth + 1));
            h = RecipeHash.Fold(h, 'G', HashGuid(read));
        }

        m_recipeMemo[instance.Id] = h;
        return h;
    }

    /// The recipe of a read dependency, or nought when it is not something this build cooks.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Reads a product type's data version by reflection; see open question 6.")]
    private ulong RecipeOf(Guid read, int depth)
    {
        Instance? dep = m_sourceDb.GetInstance(read);
        if (dep == null)
        {
            return 0;
        }

        IAssetBuilder? depBuilder = m_builders.FindByTypeName(dep.TypeName);
        if (depBuilder == null)
        {
            return 0;
        }

        PlannedScan depScan = ScanOf(dep, depBuilder);
        if (!depScan.Readable)
        {
            return 0;
        }

        return ComputeRecipe(dep, depBuilder, depScan, depth);
    }

    /// One source file's content hash, MEMOIZED against the previous record by size and modification
    /// time where the mount can answer for them.
    ///
    /// A missing file hashes as nought, which still changes the recipe when it appears.
    private ulong HashSourceFile(string path, CookRecord? previous, List<CookFileMemo> outMemos)
    {
        FileStatInfo info = default;
        bool hasStat = (m_sources is IStatFileSystem stat) && stat.Stat(path, out info);

        if (hasStat && (previous != null))
        {
            foreach (CookFileMemo old in previous.Files)
            {
                // The same size and time are proof only for a file last modified before the second
                // its hash was taken: one written in that second could have changed after the hash
                // and kept both, on a file system whose times are in whole seconds.
                if ((old.Path == path) && old.Holds(info.Size, info.ModifiedTicks))
                {
                    // Untouched since the last cook, so its hash stands and the file is never read.
                    CookFileMemo kept = new CookFileMemo();
                    kept.CopyFrom(old);
                    outMemos.Add(kept);
                    return kept.ContentHash;
                }
            }
        }

        ulong hash = 0;
        if (m_sources != null)
        {
            IStream? stream = m_sources.Open(path, FileMode.Read);
            if (stream != null)
            {
                hash = RecipeHash.HashStream(stream);
                (stream as IDisposable)?.Dispose();
            }
        }

        CookFileMemo memo = new CookFileMemo
        {
            Path = path,
            ContentHash = hash,
            HashedAt = CookFileMemo.SecondNow(),
        };
        if (hasStat)
        {
            memo.Size = info.Size;
            memo.ModifiedTicks = info.ModifiedTicks;
        }

        outMemos.Add(memo);
        return hash;
    }

    /// How deep an item's read chain runs, which is the level it cooks at: nought reads first.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Reads assets through the serializable registry; see open question 6.")]
    private int ReadDepth(Guid source, AssetDependencies deps, Dictionary<Guid, int> levels,
        int depth)
    {
        if (levels.TryGetValue(source, out int known))
        {
            return known;
        }

        if (depth > MaxDepth)
        {
            // A cycle, already warned about while hashing.
            return depth;
        }

        int level = 0;
        foreach (Guid read in deps.Reads)
        {
            Instance? dep = m_sourceDb.GetInstance(read);
            if (dep == null)
            {
                continue;
            }

            IAssetBuilder? depBuilder = m_builders.FindByTypeName(dep.TypeName);
            if (depBuilder == null)
            {
                continue;
            }

            PlannedScan depScan = ScanOf(dep, depBuilder);
            if (!depScan.Readable)
            {
                continue;
            }

            int depLevel = ReadDepth(read, depScan.Deps, levels, depth + 1);
            if ((depLevel + 1) > level)
            {
                level = depLevel + 1;
            }
        }

        levels[source] = level;
        return level;
    }
}
