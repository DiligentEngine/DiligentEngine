using Diligent.RHI;

namespace Diligent.RenderGraph;

/// One texture waiting in the transient pool.
public struct PooledTexture
{
    public TextureDesc Desc = new TextureDesc();
    public TextureHandle Texture = TextureHandle.Invalid;
    public TextureViewHandle View = TextureViewHandle.Invalid;

    /// The stable identity of THIS physical texture, carried across pool reuse.
    public ulong Generation = 0;
    public int UnusedFrames = 0;

    public PooledTexture()
    {
    }

    public PooledTexture(TextureDesc desc, TextureHandle texture, TextureViewHandle view,
        ulong generation)
    {
        Desc = desc;
        Texture = texture;
        View = view;
        Generation = generation;
    }
}
