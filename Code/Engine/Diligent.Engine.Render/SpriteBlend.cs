namespace Diligent.Engine.Render;

/// How a sprite meets what is behind it.
public enum SpriteBlend : uint
{
    /// Drawn over, by its alpha.
    Alpha = 0,

    /// Added, weighted by its alpha: a glow.
    Additive = 1,

    /// Draws no colour: it moves the picture behind it, as its distortion settings say.
    Distortion = 2,
}
