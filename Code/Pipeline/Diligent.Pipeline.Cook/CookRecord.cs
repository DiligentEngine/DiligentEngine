using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Pipeline.Cook;

/// One source asset's last cook.
[Serialized]
public sealed partial class CookRecord
{
    public Guid Source = Guid.Empty;
    public ulong RecipeHash;

    /// A FAILED record never satisfies a clean check, so a broken asset is retried on every cook
    /// rather than being remembered as done.
    public bool Failed;

    /// Not built, through no fault of its own: its builder said what it needs is not here (a script
    /// whose language's plugin is not loaded). Clean while its recipe holds, which carries what the
    /// builder waits for (IAssetBuilder.Build), so it builds once that is here; not a failure.
    public bool Skipped;

    public List<CookFileMemo> Files = [];
    public List<Guid> Reads = [];
    public List<Guid> References = [];

    /// What planning last learnt from the asset's envelope.
    public CookScanMemo Scan = new CookScanMemo();
}
