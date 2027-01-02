namespace Diligent.Texture.Resource;

using System;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.RHI;

/// Registration for the texture resource types.
///
/// WHEN the serializable table is populated, and which factories a host wants, stay the
/// application's business, as everywhere else. Without the registration an instance writes its
/// primary fine and reads it back as null, which looks like a missing asset rather than a missing
/// call.
[SerializableRegistry]
public static partial class TextureResources
{
    /// Its types moved from a namespace of another name: what was saved under the former names
    /// is read as these types. Runs before the generated registration does.
    static TextureResources()
    {
        SerializableRenames.Register(
            "Diligent.Textures.Resource.TextureResource",
            "Diligent.Texture.Resource.TextureResource");
        SerializableRenames.Register(
            "Diligent.Textures.Resource.RenderTextureResource",
            "Diligent.Texture.Resource.RenderTextureResource");
    }

    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters. The factories belong here, with the resources they produce, not with an engine
    /// subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("texture",
        () => RegisterAll(),
        [TextureDescription()]);

    /// The manager does not take ownership, so the caller keeps the factory alive for as long as
    /// it keeps the manager.
    public static void AddFactories(ResourceManager manager, TextureFactory textures)
    {
        ArgumentNullException.ThrowIfNull(manager);
        manager.AddFactory(textures);
    }

    private static ResourceFactoryDesc TextureDescription() =>
        new ResourceFactoryDesc(typeof(Texture), typeof(TextureResource), typeof(IDevice),
            services => (services.Service(typeof(IDevice)) is IDevice device)
                ? new TextureFactory(device)
                : null)
        {
            // What the texture factory reads beside a TextureResource: a render texture's record.
            AlsoCooked = [typeof(RenderTextureResource)],
        };
}
