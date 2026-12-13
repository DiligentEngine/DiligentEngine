using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Particles;

/// Registration for the cooked particle effect.
///
/// The MODULES are registered by the particles module itself, which owns their identities;
/// this adds the record that holds them. The leaf families a system references, textures,
/// meshes and materials, register themselves in their own modules.
public static class ParticleResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions
    /// the engine composition creates from, built on first use so no static
    /// initialisation order matters. The factories belong here, with the resources they
    /// produce, not with an engine subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("particles",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<ParticleEffectResource, ParticleEffectResource,
                ParticleEffectFactory>(),
        ]);

    /// Registers the cooked effect and every particle module. Into the global registry unless
    /// another is given.
    ///
    /// The MODULES always go into the global table as well. An effect's Serialize is handed a
    /// serializer and nothing else, so the polymorphic module read cannot reach an injected
    /// registry; a caller running its own table would otherwise cook an effect whose modules
    /// never come back, which is a silent loss rather than an error.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        ParticleModules.RegisterModules(target);
        if (target != GlobalSerializableRegistry.Current)
        {
            ParticleModules.RegisterModules(GlobalSerializableRegistry.Current);
        }

        // The resource describes itself rather than carrying [Serialized], so it is named
        // here for the same reason CollisionBehavior is.
        target.Register(ParticleEffectResource.TypeId, () => new ParticleEffectResource());
    }

    /// The manager does not take ownership, so the caller keeps the factory alive for as long
    /// as it keeps the manager.
    public static void AddFactories(ResourceManager manager, ParticleEffectFactory effects)
    {
        System.ArgumentNullException.ThrowIfNull(manager);

        manager.AddFactory(effects);
    }
}
