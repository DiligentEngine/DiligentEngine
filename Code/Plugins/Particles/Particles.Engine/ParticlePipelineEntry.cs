using Diligent.RHI;

namespace Particles;

/// One cached pipeline, with what it was built for.
///
/// The format and the shader version are BOTH compared on a hit: a target format change and a
/// hot reload each invalidate a pipeline, and neither is visible from the pipeline itself.
public struct ParticlePipelineEntry
{
    public RenderPipelineHandle Pso = RenderPipelineHandle.Invalid;
    public TextureFormat Format = TextureFormat.Undefined;
    public ulong ShaderVersion;

    public ParticlePipelineEntry()
    {
    }
}
