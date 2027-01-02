namespace Diligent.VG;

using Diligent.Core;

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

    /// The colour filter, applied to the drawn (and blurred) layer before its composite.
    public VGColorMatrix Color;

    /// Drawn under the layer from its filtered target; the bounds carry the shadow's blur.
    public VGDropShadow Shadow;

    /// No parent, fully opaque and unfiltered, as the Beef's field initialisers said. C# runs no
    /// constructor for `default`, where the parent would read as layer zero, the opacity as nothing
    /// and the colour matrix as all zeros.
    public VGLayer()
    {
        Parent = -1;
        Bounds = default;
        Opacity = 1.0f;
        BlendMode = VGBlendMode.Normal;
        Blur = 0.0f;
        BackdropBlur = 0.0f;
        Color = VGColorMatrix.Identity;
    }
}
