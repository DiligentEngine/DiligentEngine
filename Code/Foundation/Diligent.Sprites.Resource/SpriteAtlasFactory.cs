using System;
using Diligent.Content;
using Diligent.Resource;
using Diligent.Textures.Resource;

namespace Diligent.Sprites.Resource;

/// Builds a cooked atlas, binding its sheet's texture through the manager.
///
/// SYNCHRONOUS ONLY: the bind is what records the atlas to texture edge, and an edge belongs to the
/// manager, written on the thread that owns it. The texture loads on its own.
public sealed class SpriteAtlasFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<SpriteAtlas>();

    public Type CookedType => typeof(SpriteAtlasSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not SpriteAtlasSource source)
        {
            return null;
        }

        Proxy<Texture> texture = (source.TextureId != Guid.Empty)
            ? manager.Bind<Texture>(source.TextureId)
            : default;
        return new SpriteAtlas(source, texture);
    }
}
