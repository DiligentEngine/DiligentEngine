using System;

namespace Diligent.RHI;

/// What a build should optimise for, and what it must leave possible afterwards.
///
/// The two Prefer flags pull against each other; naming both leaves the choice to the
/// driver, which is rarely what a caller wants.
[Flags]
public enum AccelStructBuildFlags : uint
{
    None = 0,
    /// The structure may be refitted later rather than rebuilt. Costs memory and some
    /// traversal speed.
    AllowUpdate = 1,
    AllowCompaction = 2,
    PreferFastTrace = 4,
    PreferFastBuild = 8,
}
