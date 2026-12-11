using System;

namespace Diligent.Pipeline.Cook;

/// What one item's build came to.
public enum CookItemOutcome : byte
{
    Built,
    Failed,

    /// Its builder said what it needs is not here (ErrorCode.Unavailable).
    Skipped,
}

/// Where a cook reports each finished item.
public sealed class CookProgress
{
    /// Called with how many are done, how many there are, the source's path, and what its build
    /// came to. BORROWED: the caller owns the delegate.
    public Action<int, int, string, CookItemOutcome>? OnItem;
}
