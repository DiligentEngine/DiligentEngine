namespace Diligent.RHI;

/// What a device can do with one texture format.
///
/// Asked through GetFormatSupport. This is how a caller finds out whether a format works
/// BEFORE creating something with it, which is why creation does not return a "not
/// supported" reason: the question has its own answer.
public enum FormatSupport : uint
{
    Unsupported = 0,
    Texture = 1,
    StorageTexture = 2,
    ColorAttachment = 4,
    DepthStencil = 8,
    Buffer = 16,
    StorageBuffer = 32,
    VertexBuffer = 64,
    /// Usable as a blendable colour target. Separate from ColorAttachment because integer
    /// formats can be attachments but cannot blend.
    BlendableColor = 128,
    /// Filterable by a Linear sampler. Separate for the same reason: a format can be
    /// sampled and still only support Nearest.
    LinearFilter = 256,
}
