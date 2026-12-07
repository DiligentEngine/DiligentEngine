using Diligent.Fonts.Coverage;
using Diligent.Imaging;

namespace Diligent.Fonts.Resource;

/// One baked size of a loaded font: the rasterizer-free font, its atlas, and the atlas as an
/// image a renderer can upload.
///
/// The image is built once at load rather than on demand, because the two encodings reach it
/// differently: a distance field atlas already holds RGBA8, while a coverage atlas holds one byte
/// per texel and has to be expanded. Doing it here is what lets the draw path treat both the same.
public sealed class FontEntry
{
    public float PixelHeight { get; set; }

    public BakedFont? Font { get; set; }

    public IFontAtlas? Atlas { get; set; }

    public OwnedImageData? AtlasImage { get; set; }

    // The Beef freed all three from this object's destructor. None of them holds anything
    // unmanaged here: OwnedImageData is a managed array and both atlases are managed tables, so
    // there is nothing to release and the collector takes the lot with the product.
}
