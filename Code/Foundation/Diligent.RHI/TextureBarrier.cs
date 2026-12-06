namespace Diligent.RHI;

/// A transition of part of a texture between two uses.
public struct TextureBarrier
{
    public TextureHandle Texture = TextureHandle.Invalid;
    public ResourceState OldState = ResourceState.Undefined;
    public ResourceState NewState = ResourceState.Undefined;
    public uint BaseMipLevel = 0;

    /// Every remaining level, by default.
    public uint MipLevelCount = uint.MaxValue;

    public uint BaseArrayLayer = 0;
    public uint ArrayLayerCount = uint.MaxValue;

    public TextureBarrier()
    {
    }
}
