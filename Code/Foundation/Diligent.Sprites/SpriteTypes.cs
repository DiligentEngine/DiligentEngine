namespace Diligent.Sprites;

using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

/// Registration for the sprite sheet's serialized types: frames, clips and clip events.
[SerializableRegistry]
public static partial class SpriteTypes
{
}

/// The generated catalog of the sprite sheet's reflected types, which an inspector and an agent
/// editing an atlas read.
[ReflectCatalog]
public static partial class SpritesReflection
{
}
