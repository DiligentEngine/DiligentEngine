using System;
using System.Collections.Generic;

namespace Diligent.Pipeline.Cook;

/// What a cook did.
public sealed class CookStats
{
    public int Cooked;
    public int Failed;

    /// Not built, no fault of their own (ErrorCode.Unavailable: a plugin not loaded).
    public int Skipped;

    /// Invariant products carried over from the host database during a variant cook.
    public int CopiedForward;
    public int OrphansSwept;

    /// Everything rebuilt OR carried forward, which is what a hot reload consumes.
    public List<Guid> CookedProducts { get; } = [];
}
