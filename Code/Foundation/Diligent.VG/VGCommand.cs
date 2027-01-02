namespace Diligent.VG;

using Diligent.Core;

/// One draw call: a run of indices sharing render state.
///
/// A batch is split into these wherever the state changes, so the renderer walks a list of state
/// changes rather than re-deciding per triangle.
[NoAlloc]
public struct VGCommand
{
    public int StartIndex;

    public int IndexCount;

    /// Into the batch's texture list. Negative means none.
    public int TextureIndex;

    /// In screen coordinates.
    public Rectangle ClipRect;

    public VGClipMode ClipMode;

    /// Stencil clipped AND confined to ClipRect (a rectangle clip inside a path clip); an empty
    /// ClipRect hides the draw. Scissor mode commands are always confined to ClipRect.
    public bool Scissored;

    public VGBlendMode BlendMode;

    /// Which stencil value this draw tests or writes.
    public int StencilRef;

    public VGDrawMode DrawMode;

    public VGFillPhase FillPhase;

    /// Read only by the stencil write and cover phases, which is where the winding is actually
    /// resolved.
    public FillRule FillRule;

    /// The ramp sampler's address mode for this draw.
    public VGGradientSpread GradientSpread;

    /// The layer whose offscreen target this command draws into (VGBatch.Layers), -1 for the
    /// target itself.
    public int Layer;

    /// A Layer mode composite: the layer whose target the quad samples.
    public int CompositeLayer;

    /// A Layer mode composite that samples the layer's blurred copy (VGLayer.BackdropBlur): a
    /// backdrop blur's shape (VGContext.DrawBackdropBlur).
    public bool Backdrop;

    /// A Layer mode composite that samples the layer's drop shadow (VGLayer.Shadow), drawn at
    /// the shadow's offset under the layer's own.
    public bool Shadow;

    /// No texture, no layer and a non zero fill rule, as the Beef's field initialisers said. C#
    /// runs no constructor for `default`, where TextureIndex, Layer and CompositeLayer would all
    /// read as index zero rather than as none.
    public VGCommand()
    {
        StartIndex = 0;
        IndexCount = 0;
        TextureIndex = -1;
        ClipRect = default;
        ClipMode = VGClipMode.None;
        Scissored = false;
        BlendMode = VGBlendMode.Normal;
        StencilRef = 0;
        DrawMode = VGDrawMode.Default;
        FillPhase = VGFillPhase.Direct;
        FillRule = FillRule.NonZero;
        GradientSpread = VGGradientSpread.Pad;
        Layer = -1;
        CompositeLayer = -1;
        Backdrop = false;
        Shadow = false;
    }
}
