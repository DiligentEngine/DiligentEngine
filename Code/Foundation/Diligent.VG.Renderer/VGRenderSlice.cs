namespace Diligent.VG.Renderer;

/// Where one batch's data landed in the shared frame buffers.
///
/// Handed out by Prepare and consumed by Render. An INVALID slice draws nothing, which is what a
/// batch that did not fit or had nothing in it produces.
public struct VGRenderSlice
{
    public uint VertexByteOffset = 0;
    public uint IndexByteOffset = 0;

    /// The slice's analytic boxes, after its ordinary vertices in the same buffer.
    public uint BoxVertexByteOffset = 0;

    /// The unified pipeline's key for each of the slice's vertices, in the same buffer.
    public uint KeyByteOffset = 0;

    public uint UniformByteOffset = 0;
    public int DrawCommandStart = 0;
    public int DrawCommandCount = 0;

    /// The slice's first texture in the frame's list: its white one.
    public int TextureStart = 0;

    /// The commands the unified pipeline left out, under a clip that leaves nothing of the target.
    public int ClippedOut = 0;

    /// The slice's offscreen layers (VGBatch.Layers), drawn by RenderLayers.
    public int LayerStart = 0;
    public int LayerCount = 0;
    public bool IsValid = false;

    public VGRenderSlice()
    {
    }
}
