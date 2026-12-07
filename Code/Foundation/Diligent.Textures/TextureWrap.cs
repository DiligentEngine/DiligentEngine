namespace Diligent.Textures;

/// What sampling outside zero to one does.
///
/// Stored in cooked textures: appended, never reordered. An import setting offers and sets these
/// by name, which in C# is Enum.GetNames and Enum.Parse over the enum's own metadata, where Beef
/// needed a [Reflect(.StaticFields)] to make the names exist at runtime at all.
public enum TextureWrap : byte
{
    Repeat,
    ClampToEdge,
    ClampToBorder,
    MirroredRepeat,
}
