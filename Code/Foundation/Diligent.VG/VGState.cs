using Diligent.Core;

namespace Diligent.VG;

/// One snapshot of a context's drawing state, as the state stack holds it.
[NoAlloc]
public struct VGState
{
    public Float4x4 Transform;

    public Rectangle ClipRect;

    public VGClipMode ClipMode;

    /// A rectangle clip is active (ClipRect, empty meaning nothing draws), alone (ClipMode
    /// Scissor) or inside path clips (ClipMode Stencil: the draw is scissored AND stencil tested).
    public bool Scissored;

    public float Opacity;

    public int StencilRef;

    /// Drawn under every text draw (VGContext.SetTextEffects).
    public TextEffects TextEffects;

    /// Text draws its effects and not its glyphs (VGContext.SetTextEffectsOnly).
    public bool TextEffectsOnly;

    /// The identity transform at full opacity, as the Beef's field initialisers said. C# runs no
    /// constructor for `default`, where the transform would be all zeroes and the opacity nothing,
    /// so a state is always asked for with `new`.
    public VGState()
    {
        Transform = Float4x4.Identity();
        ClipRect = default;
        ClipMode = VGClipMode.None;
        Scissored = false;
        Opacity = 1.0f;
        StencilRef = 0;
        TextEffects = new TextEffects();
        TextEffectsOnly = false;
    }
}
