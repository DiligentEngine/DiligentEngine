namespace Diligent.RenderGraph;

/// How the graph itself is set up.
public struct RenderGraphConfig
{
    /// The multi buffering slots, which is what the transient pools and the profiler's query sets
    /// are sized for. Two or three in practice.
    public int FrameBufferCount = 2;

    public RenderGraphConfig()
    {
    }

    public RenderGraphConfig(int frameBufferCount)
    {
        FrameBufferCount = frameBufferCount;
    }
}
