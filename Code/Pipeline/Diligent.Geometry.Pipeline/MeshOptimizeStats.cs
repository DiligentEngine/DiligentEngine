namespace Diligent.Geometry.Pipeline;

/// What the optimisation pass did, which the cook log prints and the cook tests assert.
public struct MeshOptimizeStats
{
    /// The submeshes the reorder passes ran on.
    public uint TriangleSubmeshes;

    public uint VerticesBefore;

    /// Below the count before it when vertices no index referenced were compacted away.
    public uint VerticesAfter;

    /// The average cache miss ratio over every triangle range.
    public float AcmrBefore;

    public float AcmrAfter;
}
