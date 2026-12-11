using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Pipeline.Cook;

/// What a builder's scan found in an asset, kept with the envelope it was read from (its size, last
/// write and hash): a later plan takes it again while the envelope is unchanged, without reading
/// the asset (IAssetBuilder.ScanReadsOnlyTheAsset). The envelope's hash and the declared streams'
/// hashes are kept for every asset, the scan only where its builder allows.
[Serialized]
public sealed partial class CookScanMemo
{
    /// Its path empty: nothing kept (a mount that cannot stat).
    public CookFileMemo Envelope = new CookFileMemo();

    /// The scan below may be taken again.
    public bool Kept;

    /// The asset's own source file.
    public string FileName = string.Empty;

    /// AssetDependencies.Files.
    public List<string> Files = [];

    /// AssetDependencies.SourceStreams.
    public List<string> Streams = [];
    public List<Guid> Reads = [];
    public List<Guid> References = [];

    /// Each declared stream's sidecar, its Path the stream's name.
    public List<CookFileMemo> StreamMemos = [];

    /// Becomes a copy of `other`, sharing nothing with it.
    public void CopyFrom(CookScanMemo other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Envelope.CopyFrom(other.Envelope);
        Kept = other.Kept;
        FileName = other.FileName;
        Files.Clear();
        Files.AddRange(other.Files);
        Streams.Clear();
        Streams.AddRange(other.Streams);
        Reads.Clear();
        Reads.AddRange(other.Reads);
        References.Clear();
        References.AddRange(other.References);
        StreamMemos.Clear();
        foreach (CookFileMemo memo in other.StreamMemos)
        {
            CookFileMemo copy = new CookFileMemo();
            copy.CopyFrom(memo);
            StreamMemos.Add(copy);
        }
    }
}
