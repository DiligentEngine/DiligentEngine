namespace Diligent.RHI;

public struct TextureViewDesc
{
    /// Undefined means the texture's own format, which is what a view usually wants. Naming a
    /// different one reinterprets, which is how an sRGB target is written as linear.
    public TextureFormat Format = TextureFormat.Undefined;

    public TextureViewDimension Dimension = TextureViewDimension.Texture2D;
    public uint BaseMipLevel = 0;
    public uint MipLevelCount = 1;
    public uint BaseArrayLayer = 0;
    public uint ArrayLayerCount = 1;
    public TextureAspect Aspect = TextureAspect.All;
    public string? Label = null;

    public TextureViewDesc()
    {
    }
}
