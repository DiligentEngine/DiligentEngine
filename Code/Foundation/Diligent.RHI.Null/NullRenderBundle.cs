using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullRenderBundle : IRenderBundle
{
    /// What it recorded, counted each time it is executed.
    public RecordedCounts Counts;
}
