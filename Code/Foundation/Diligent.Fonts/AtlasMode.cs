namespace Diligent.Fonts;

/// How an atlas stores its glyphs.
public enum AtlasMode : byte
{
    /// Eight bit coverage: the classic rasterised alpha, baked at one size and blurry away from
    /// it.
    Coverage,

    /// A signed distance field, which stays crisp at any scale because the field is interpolated
    /// rather than the pixels.
    DistanceField,
}
