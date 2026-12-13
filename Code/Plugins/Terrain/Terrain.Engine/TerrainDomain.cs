using Diligent.Engine.Domain;

namespace Terrain;

/// The terrain domain the plugin adds to the engine composition: the resource libraries it brings
/// (the terrain's and the splatmap's factories). Its scene manager comes through the plugin's
/// scene contribution. Built on first use, so no static initialisation order matters.
public static class TerrainDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("terrain", null,
        [TerrainResources.Module]);
}
