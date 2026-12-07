using Diligent.Core.Serialization;
using Diligent.RHI;

namespace Diligent.Textures.Resource;

/// The cooked texture RECORD: everything about a texture except its pixels.
///
/// The pixels live in the instance's "data" stream rather than in here, because they are the heavy
/// part and a database browsing a thousand textures wants a thousand headers, not a thousand
/// images.
///
/// Nothing binds this directly. It is what the factory reads to build the live product.
[Serialized]
public sealed partial class TextureResource
{
    public uint Width;
    public uint Height;

    /// The depth of a volume, or the layer count of an array. A cubemap ignores it and uses six.
    public uint DepthOrArrayLayers = 1;

    public uint MipLevels = 1;

    public TextureFormat Format = TextureFormat.RGBA8Unorm;
    public TextureShape Shape = TextureShape.Texture2D;

    public TextureFilter MinFilter = TextureFilter.Linear;
    public TextureFilter MagFilter = TextureFilter.Linear;
    public TextureWrap WrapU = TextureWrap.Repeat;
    public TextureWrap WrapV = TextureWrap.Repeat;
    public TextureWrap WrapW = TextureWrap.Repeat;

    /// Whether the COOK should build a chain. The runtime reads MipLevels, which says what the
    /// payload actually holds.
    public bool GenerateMipmaps = true;

    public float Anisotropy = 1.0f;
}
