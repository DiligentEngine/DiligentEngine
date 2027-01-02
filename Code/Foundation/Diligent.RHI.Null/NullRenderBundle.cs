namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullRenderBundle : IRenderBundle
{
    /// What it recorded, counted each time it is executed.
    public RecordedCounts Counts;
}
