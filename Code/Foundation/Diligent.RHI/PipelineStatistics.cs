namespace Diligent.RHI;

/// The counters of one pipeline statistics query, whatever layout a backend resolves them in
/// (IDevice.DecodePipelineStatistics).
public struct PipelineStatistics
{
    /// Vertices the input assembler read, and the primitives it assembled.
    public ulong InputVertices;

    public ulong InputPrimitives;

    /// Vertex shader runs.
    public ulong VertexInvocations;

    /// Primitives that came out of clipping, toward the rasterizer.
    public ulong ClippingPrimitives;

    /// Fragment (pixel) shader runs.
    public ulong FragmentInvocations;

    /// Compute shader runs.
    public ulong ComputeInvocations;
}
