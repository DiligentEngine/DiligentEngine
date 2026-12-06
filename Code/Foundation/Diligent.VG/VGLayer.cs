using Diligent.Core;

namespace Diligent.VG;

/// One offscreen layer (VGContext.PushLayer): drawn into a target of its own and composited into
/// its parent once, so a group fades as one.
[NoAlloc]
public struct VGLayer
{
    /// The enclosing layer, -1 for the target itself.
    public int Parent;

    /// Its content's device bounds, on whole pixels; empty when nothing was drawn.
    public Rectangle Bounds;

    /// Applied once, at the composite.
    public float Opacity;

    /// How the composite blends into the parent.
    public VGBlendMode BlendMode;

    /// A Gaussian blur's sigma in device pixels, 0 for none; the bounds carry three sigmas.
    public float Blur;

    /// The sigma of a blurred copy drawn for backdrop composites; the layer itself stays sharp.
    public float BackdropBlur;

    /// Colour filters applied at the composite: 0 is grey and 1 unchanged (CSS's saturate(),
    /// grayscale() its complement), and a factor on the colour (brightness()).
    public float Saturation;

    public float Brightness;

    /// No parent, fully opaque and unfiltered, as the Beef's field initialisers said. C# runs no
    /// constructor for `default`, where the parent would read as layer zero and the opacity,
    /// saturation and brightness would all be nothing.
    public VGLayer()
    {
        Parent = -1;
        Bounds = default;
        Opacity = 1.0f;
        BlendMode = VGBlendMode.Normal;
        Blur = 0.0f;
        BackdropBlur = 0.0f;
        Saturation = 1.0f;
        Brightness = 1.0f;
    }
}
