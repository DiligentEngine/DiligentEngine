namespace Diligent.GUI;

/// What interpolating lengths of different units and different transform lists needs: the
/// length context (em, rem, vw, vh) and the size of the box the value is for.
public partial struct StyleInterpolationContext
{
}

/// What StyleInterpolation.bf keeps out of the public surface: the mixing of each kind of value.
internal static partial class StyleInterpolationDetail
{
    /// A 2D matrix as translation, rotation, skew and scale: M = T * R(angle) * K(skew) * S, K the
    /// x-shear (x' = x + skew y); the scale's y takes a reflection's sign.
    public partial struct Decomposed
    {
    }
}
