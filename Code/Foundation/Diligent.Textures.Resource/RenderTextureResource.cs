using Diligent.Core.Serialization;
using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// The cooked render texture RECORD: a texture a camera renders into, with no pixels of its own.
/// Its product is an ordinary Texture, so whatever samples a texture (a sprite, a decal, a
/// material slot, a UI image) samples this one.
[Serialized]
public sealed partial class RenderTextureResource
{
    public const uint MaxSize = 4096;

    public uint Width = 256;
    public uint Height = 256;
    public TextureFormat Format = TextureFormat.RGBA8UnormSrgb;

    /// A size the device can make and a format a camera can render to.
    public bool IsValid =>
        (Width >= 1) && (Height >= 1) && (Width <= MaxSize) && (Height <= MaxSize)
        && ((Format == TextureFormat.RGBA8UnormSrgb) || (Format == TextureFormat.RGBA16Float));
}
