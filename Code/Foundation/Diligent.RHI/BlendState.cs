namespace Diligent.RHI;

/// Colour and alpha blending, which are configured independently.
public struct BlendState
{
    public BlendComponent Color = new BlendComponent();
    public BlendComponent Alpha = new BlendComponent();

    public BlendState()
    {
    }

    public BlendState(BlendComponent color, BlendComponent alpha)
    {
        Color = color;
        Alpha = alpha;
    }

    /// Ordinary alpha blending: srcAlpha times source, plus one minus srcAlpha times what is
    /// there.
    public static BlendState AlphaBlend => new BlendState(
        new BlendComponent(BlendFactor.SrcAlpha, BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add),
        new BlendComponent(BlendFactor.One, BlendFactor.OneMinusSrcAlpha, BlendOperation.Add));

    /// For source whose colour is already multiplied by its alpha, which composites correctly
    /// through intermediate targets where straight alpha does not.
    public static BlendState PremultipliedAlpha => new BlendState(
        new BlendComponent(BlendFactor.One, BlendFactor.OneMinusSrcAlpha, BlendOperation.Add),
        new BlendComponent(BlendFactor.One, BlendFactor.OneMinusSrcAlpha, BlendOperation.Add));

    /// Adds the source weighted by its alpha, the way additive particles and materials glow:
    /// clear texels add nothing, and fading the alpha fades the glow rather than only darkening
    /// its colour. The alpha channel accumulates as Additive's does.
    public static BlendState AlphaAdditive => new BlendState(
        new BlendComponent(BlendFactor.SrcAlpha, BlendFactor.One, BlendOperation.Add),
        new BlendComponent(BlendFactor.One, BlendFactor.One, BlendOperation.Add));

    /// Accumulate, as the bloom upsample chain does.
    public static BlendState Additive => new BlendState(
        new BlendComponent(BlendFactor.One, BlendFactor.One, BlendOperation.Add),
        new BlendComponent(BlendFactor.One, BlendFactor.One, BlendOperation.Add));

    /// Colour adds and alpha keeps the larger: what a distortion's offsets need, which sum in
    /// any order while the alpha keeps the nearest drawing surface's reverse Z depth.
    public static BlendState AdditiveMaxAlpha => new BlendState(
        new BlendComponent(BlendFactor.One, BlendFactor.One, BlendOperation.Add),
        new BlendComponent(BlendFactor.One, BlendFactor.One, BlendOperation.Max));

    public static BlendState Multiply => new BlendState(
        new BlendComponent(BlendFactor.Dst, BlendFactor.Zero, BlendOperation.Add),
        new BlendComponent(BlendFactor.DstAlpha, BlendFactor.Zero, BlendOperation.Add));
}
