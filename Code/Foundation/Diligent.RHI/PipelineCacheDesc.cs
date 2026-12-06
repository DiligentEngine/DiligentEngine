using System;

namespace Diligent.RHI;

public struct PipelineCacheDesc
{
    /// A blob from a previous run's GetData, or empty to start cold. A driver that does not
    /// recognise it ignores it rather than failing.
    public ReadOnlyMemory<byte> InitialData = default;

    public string? Label = null;

    public PipelineCacheDesc()
    {
    }
}
