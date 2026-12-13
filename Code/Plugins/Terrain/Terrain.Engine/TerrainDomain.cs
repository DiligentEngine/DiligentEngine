using Diligent.Engine.Domain;

namespace Terrain;

/// The terrain domain the plugin adds to the engine composition: the resource libraries it brings
/// (the terrain's and the splatmap's factories) and the catalog describing its authored types. Its
/// scene manager comes through the plugin's scene contribution. Built on first use, so no static
/// initialisation order matters.
///
/// THE CATALOG RIDES ON THE DOMAIN so that a plugin's types are described in whatever host
/// loaded it: a host cannot name a plugin's catalog, having been built before the plugin.
public static class TerrainDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("terrain", null,
        [TerrainResources.Module], TerrainReflection.RegisterAll);
}
