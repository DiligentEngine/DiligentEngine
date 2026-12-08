using Diligent.RHI;

namespace Diligent.Render;

/// One entry of the sprite renderer's pipeline cache, which is keyed by target format AND
/// blend mode: an in scene sprite draws into the scene while a post tone mapping one draws
/// into the final image, both within a single frame.
public struct SpritePipelineEntry
{
    public RenderPipelineHandle Pipeline = RenderPipelineHandle.Invalid;
    public TextureFormat Format = TextureFormat.Undefined;
    public bool Additive = false;

    /// What the shader's version was when this was built, so a hot reload rebuilds it.
    public ulong ShaderVersion = 0;

    public SpritePipelineEntry()
    {
    }
}
