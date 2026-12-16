namespace Diligent.VG.Renderer;

/// One draw of a batch rebuilt for the unified pipeline (UnifiedBatch): several of the batch's
/// commands joined, or one it cannot draw, which keeps its own pipeline.
internal struct UnifiedDraw
{
    /// Its StartIndex and IndexCount are into UnifiedBatch.Indices.
    public VGCommand Command;

    public UnifiedTextures Textures;

    /// Whether the unified pipeline draws it.
    public bool IsUnified;
}
