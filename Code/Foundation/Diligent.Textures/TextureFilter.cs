namespace Diligent.Textures;

/// How an asset asks to be sampled between texels, and between mips.
///
/// Stored in cooked textures: appended, never reordered.
public enum TextureFilter : byte
{
    Nearest,
    Linear,
    MipmapNearest,
    MipmapLinear,
}
