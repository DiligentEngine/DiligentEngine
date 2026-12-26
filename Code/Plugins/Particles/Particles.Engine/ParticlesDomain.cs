using Diligent.Core.Reflection;
using Diligent.Engine.Domain;

namespace Particles;

/// The particles domain the plugin adds to the engine composition: the resource libraries it
/// brings (the effect's factory and the particle sequence track) and the catalog describing an effect's eighteen authored types.
/// Its scene manager comes through the plugin's scene contribution. Built on first use, so no
/// static initialisation order matters.
///
/// THE CATALOG RIDES ON THE DOMAIN so that a plugin's types are described in whatever host
/// loaded it: a host cannot name a plugin's catalog, having been built before the plugin.
public static class ParticlesDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("particles", null,
        [ParticleResources.Module, ParticleSequenceTracks.Module], RegisterReflection);

    private static void RegisterReflection(TypeCatalog catalog)
    {
        ParticlesReflection.RegisterAll(catalog);
        ParticlesEngineReflection.RegisterAll(catalog);
    }
}
