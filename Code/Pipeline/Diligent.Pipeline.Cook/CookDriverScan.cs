using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;

namespace Diligent.Pipeline.Cook;

/// What planning knows of one asset: its scan, its envelope's hash and its declared streams'
/// hashes, from its record while its envelope is unchanged, else read. No object is kept, so a
/// plan's memory does not grow with the project: a dirty item reads its object again.
public sealed class PlannedScan
{
    /// False: the asset did not read (an unknown type, another version).
    public bool Readable = true;

    /// It read, as something that is not an asset.
    public bool NotAsset;
    public string FileName = string.Empty;
    public AssetDependencies Deps = new AssetDependencies();
    public ulong EnvelopeHash;

    /// Deps.SourceStreams', in order.
    public List<ulong> StreamHashes { get; } = [];

    /// What to keep in the record.
    public CookScanMemo Memo { get; } = new CookScanMemo();
}

/// The scan half of the driver, which the Beef wrote as an `extension` with its own private field;
/// a C# partial class is the same thing.
public sealed partial class CookDriver
{
    /// Every asset's scan for this plan, worked out once (ScanOf).
    private readonly Dictionary<Guid, PlannedScan> m_scans = [];

    /// Appends a copy of every dependency in `from` to `to`.
    private static void CopyDeps(AssetDependencies from, AssetDependencies to)
    {
        foreach (SourcePath file in from.Files)
        {
            to.AddFile(file.Value);
        }

        foreach (string stream in from.SourceStreams)
        {
            to.AddSourceStream(stream);
        }

        to.Reads.AddRange(from.Reads);
        to.References.AddRange(from.References);
    }

    private void ClearScans() => m_scans.Clear();

    /// The asset's scan for this plan, worked out once per plan.
    ///
    /// The record's scan is taken again, without reading the asset, while the envelope is unchanged
    /// and the builder says its scan reads only the asset; otherwise the asset is read and scanned,
    /// and only an envelope that changed is hashed again. Each declared stream is kept the same
    /// way.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Reads an asset through the serializable registry; see open question 6.")]
    private PlannedScan ScanOf(Instance instance, IAssetBuilder builder)
    {
        if (m_scans.TryGetValue(instance.Id, out PlannedScan? known))
        {
            return known;
        }

        PlannedScan scan = new PlannedScan();
        m_scans[instance.Id] = scan;

        CookRecord? record = m_db.Find(instance.Id);
        CookScanMemo? previous = record?.Scan;

        // The envelope is unchanged when its size and last write are as kept, and it was last
        // written before the second its hash was taken.
        bool hasStat = instance.StatEnvelope(out FileStatInfo stat);
        bool unchanged = hasStat && (previous != null) && (previous.Envelope.Path.Length != 0)
            && previous.Envelope.Holds(stat.Size, stat.ModifiedTicks);
        if (unchanged && previous!.Kept && builder.ScanReadsOnlyTheAsset)
        {
            scan.FileName = previous.FileName;
            foreach (string file in previous.Files)
            {
                scan.Deps.AddFile(file);
            }

            foreach (string stream in previous.Streams)
            {
                scan.Deps.AddSourceStream(stream);
            }

            scan.Deps.Reads.AddRange(previous.Reads);
            scan.Deps.References.AddRange(previous.References);
            scan.EnvelopeHash = previous.Envelope.ContentHash;
            scan.Memo.Envelope.CopyFrom(previous.Envelope);
        }
        else
        {
            ISerializable? read = instance.ReadObject();
            if (read is not Asset asset)
            {
                scan.Readable = false;
                scan.NotAsset = read != null;
                return scan;
            }

            AssetBuildContext scanContext = new AssetBuildContext
            {
                Sources = m_sources,
                Database = m_sourceDb,
            };
            builder.ScanDependencies(asset, scanContext, scan.Deps);
            scan.FileName = asset.FileName.Value;
            if (unchanged)
            {
                scan.EnvelopeHash = previous!.Envelope.ContentHash;
                scan.Memo.Envelope.CopyFrom(previous.Envelope);
            }
            else
            {
                IStream? envelope = instance.OpenEnvelope();
                scan.EnvelopeHash = (envelope != null) ? RecipeHash.HashStream(envelope) : 0;
                (envelope as IDisposable)?.Dispose();
                if (hasStat)
                {
                    scan.Memo.Envelope.Path = instance.GetPath();
                    scan.Memo.Envelope.Size = stat.Size;
                    scan.Memo.Envelope.ModifiedTicks = stat.ModifiedTicks;
                    scan.Memo.Envelope.ContentHash = scan.EnvelopeHash;
                    scan.Memo.Envelope.HashedAt = CookFileMemo.SecondNow();
                }
            }
        }

        scan.Memo.Kept = (scan.Memo.Envelope.Path.Length != 0) && builder.ScanReadsOnlyTheAsset;
        scan.Memo.FileName = scan.FileName;
        foreach (SourcePath file in scan.Deps.Files)
        {
            scan.Memo.Files.Add(file.Value);
        }

        scan.Memo.Streams.AddRange(scan.Deps.SourceStreams);
        scan.Memo.Reads.AddRange(scan.Deps.Reads);
        scan.Memo.References.AddRange(scan.Deps.References);

        // The declared streams (sidecar files the envelope's hash does not cover), each kept by its
        // size and last write as the envelope is.
        foreach (string streamName in scan.Deps.SourceStreams)
        {
            bool streamHasStat = instance.StatData(streamName, out FileStatInfo streamStat);
            CookFileMemo? old = null;
            if (streamHasStat && (previous != null))
            {
                foreach (CookFileMemo memo in previous.StreamMemos)
                {
                    if ((memo.Path == streamName)
                        && memo.Holds(streamStat.Size, streamStat.ModifiedTicks))
                    {
                        old = memo;
                        break;
                    }
                }
            }

            if (old != null)
            {
                scan.StreamHashes.Add(old.ContentHash);
                CookFileMemo copy = new CookFileMemo();
                copy.CopyFrom(old);
                scan.Memo.StreamMemos.Add(copy);
                continue;
            }

            IStream? stream = instance.ReadData(streamName);
            ulong hash = (stream != null) ? RecipeHash.HashStream(stream) : 0;
            (stream as IDisposable)?.Dispose();
            scan.StreamHashes.Add(hash);
            if (streamHasStat)
            {
                scan.Memo.StreamMemos.Add(new CookFileMemo
                {
                    Path = streamName,
                    Size = streamStat.Size,
                    ModifiedTicks = streamStat.ModifiedTicks,
                    ContentHash = hash,
                    HashedAt = CookFileMemo.SecondNow(),
                });
            }
        }

        return scan;
    }
}
