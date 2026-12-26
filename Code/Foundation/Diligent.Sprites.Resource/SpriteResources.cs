using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Sprites.Resource;

/// Registration for the sprite atlas's resource types, and its resource module.
[SerializableRegistry]
public static partial class SpriteResources
{
    private static ResourceModule? s_module;

    /// The atlas's type registration (the sheet's frame and clip types with it) and its factory.
    public static ResourceModule Module => s_module ??= new ResourceModule("sprites",
        () =>
        {
            SpriteTypes.RegisterAll();
            RegisterAll();
        },
        [ResourceFactoryDesc.ByDefault<SpriteAtlas, SpriteAtlasSource, SpriteAtlasFactory>()]);
}
