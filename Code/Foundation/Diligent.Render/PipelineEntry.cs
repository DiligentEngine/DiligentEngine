using Diligent.RHI;

namespace Diligent.Render;

/// One entry of a pass's per format pipeline cache.
public struct PipelineEntry
{
    public RenderPipelineHandle Pipeline = RenderPipelineHandle.Invalid;
    public TextureFormat Format = TextureFormat.Undefined;

    /// What the shader's version was when this was built, so a hot reload rebuilds it.
    public ulong ShaderVersion = 0;

    public PipelineEntry()
    {
    }
}
