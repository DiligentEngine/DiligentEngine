namespace Diligent.RHI.Null;

using Diligent.RHI;

public sealed class NullTextureView : ITextureView
{
    public TextureViewDesc Desc { get; private set; }

    /// By handle: a view outlives its texture's destroy without pointing at freed memory.
    public TextureHandle Texture { get; private set; }

    public void Initialize(TextureHandle texture, TextureViewDesc desc)
    {
        Texture = texture;
        Desc = desc;
    }
}
