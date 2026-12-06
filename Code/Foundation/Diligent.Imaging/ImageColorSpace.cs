namespace Diligent.Imaging;

/// How the stored channel values are to be read.
///
/// This is not decoration: a GPU converts sRGB to linear when sampling, and getting it wrong on a
/// normal map or a mask corrupts the values rather than merely shifting the look.
///
/// The Beef carried `[Reflect(.StaticFields)]` so an import setting could be offered and set by
/// case name. `Enum.GetNames` and `Enum.Parse` answer that natively, so there is nothing to ask
/// for here.
public enum ImageColorSpace : uint
{
    /// sRGB encoded, for photographs and interface art.
    Srgb,

    /// Linear, for normal maps, masks and anything with a numeric meaning.
    Linear,
}
