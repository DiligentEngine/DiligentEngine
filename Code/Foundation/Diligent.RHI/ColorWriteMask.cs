using System;

namespace Diligent.RHI;

/// Which channels a colour target actually writes.
///
/// Backed by a byte rather than a word because that is what the hardware descriptor holds,
/// and it is stored per colour target in a pipeline.
[Flags]
public enum ColorWriteMask : byte
{
    None = 0,
    Red = 1,
    Green = 2,
    Blue = 4,
    Alpha = 8,
    All = Red | Green | Blue | Alpha,
}
