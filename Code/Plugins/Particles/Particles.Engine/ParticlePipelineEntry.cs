using Diligent.RHI;

namespace Particles;

/// One cached pipeline, with what it was built for.
///
/// The format and the blend mode pick the entry, so a mode drawn into two formats in one frame
/// (before tonemap and after it) keeps a pipeline for each; the shader version is compared on a
/// hit, since a hot reload invalidates a pipeline without showing on the pipeline itself.
public struct ParticlePipelineEntry
{
    public RenderPipelineHandle Pso = RenderPipelineHandle.Invalid;
    public TextureFormat Format = TextureFormat.Undefined;
    public ParticleBlendMode Mode = ParticleBlendMode.Alpha;

    /// Writes encoded colour, for a pass that blends encoded.
    public bool Encoded;
    public ulong ShaderVersion;

    public ParticlePipelineEntry()
    {
    }
}
