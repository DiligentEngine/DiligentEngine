namespace Diligent.RenderGraph;

/// How long a graph resource lives.
public enum RGResourceLifetime : byte
{
    /// Created and destroyed by the graph, and its memory reused by anything whose lifetime does
    /// not overlap.
    Transient,

    /// Survives the frame, so its contents carry over: history buffers and accumulations.
    Persistent,

    /// Owned by the caller, which the graph only reads and writes: the swap chain's image.
    Imported,
}
