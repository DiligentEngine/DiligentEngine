using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Imaging.Pipeline;

/// An image file, with the colour space that says how to read it.
[Category("Textures")]
[DisplayName("Image")]
[Serialized]
public sealed partial class ImageAsset : Asset
{
    [DisplayName("Color Space")]
    public ImageColorSpace ColorSpace = ImageColorSpace.Srgb;
}
